// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// <c>describe('a lease the worker cannot use')</c> of upstream <c>browser-provider.test.ts</c>. The port's worker is a
/// <see cref="LeasedBrowsers"/>, the engine side of the lease seam, so the tests drive it directly as upstream drives
/// <c>WorkerLeases</c>.
/// </summary>
public sealed class ALeaseTheWorkerCannotUseTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Releases_a_lease_that_arrived_after_its_request_was_cancelled_under_a_signal_of_its_own_not_the_cancelled_one()
    {
        foreach (var scope in new[] { BrowserProviderScope.Worker, BrowserProviderScope.Attempt })
        {
            var cloud = new ToyCloud(scope);
            var (leases, lines) = await WorkerLeasesAsync(cloud);
            using var controller = new CancellationTokenSource();
            LeaseTestKit.GrantLate(cloud, controller);
            var signals = new List<CancellationToken>();
            // Fails under a cancelled token, as a fetch handed one does.
            cloud.OnRelease = (granted, context, token) =>
            {
                signals.Add(token);
                return token.IsCancellationRequested
                    ? Task.FromException(new OperationCanceledException(token))
                    : Task.CompletedTask;
            };
            var error = await Assert.ThrowsAsync<EngineException>(() => LeaseAsync(leases, controller.Token));
            Assert.Equal("CANCELLED", error.Code);
            Assert.Equal(
                $"browser lease from \"toy-cloud\" arrived after {(scope == BrowserProviderScope.Worker ? "the worker gave up" : "the attempt ended")}",
                error.Message
            );
            Assert.Equal([scope == BrowserProviderScope.Worker ? "lease-1" : "lease-0"], cloud.ReleasedIds);
            Assert.Equal([false], signals.Select(signal => signal.IsCancellationRequested));
            Assert.Contains("toy-cloud: released 1 browser(s)", lines);
        }
    }

    [Fact]
    public async Task Names_a_late_lease_it_could_not_release_in_the_cancellation_and_in_a_line_to_the_reporter()
    {
        foreach (var scope in new[] { BrowserProviderScope.Worker, BrowserProviderScope.Attempt })
        {
            var cloud = new ToyCloud(scope, failRelease: true);
            var (leases, lines) = await WorkerLeasesAsync(cloud);
            using var controller = new CancellationTokenSource();
            LeaseTestKit.GrantLate(cloud, controller);
            var id = scope == BrowserProviderScope.Worker ? "lease-1" : "lease-0";
            var detail = $"browser provider \"toy-cloud\" could not release browser {id}: stop failed";
            var error = await Assert.ThrowsAsync<EngineException>(() => LeaseAsync(leases, controller.Token));
            Assert.Equal("CANCELLED", error.Code);
            Assert.Contains($"\n{detail}", error.Message, StringComparison.Ordinal);
            Assert.Contains(detail, lines);
            Assert.DoesNotContain("toy-cloud: released 1 browser(s)", lines);
        }
    }

    [Fact]
    public async Task Names_a_late_lease_whose_release_outlasts_its_30_second_budget()
    {
        var cloud = new ToyCloud(BrowserProviderScope.Attempt);
        var (leases, lines) = await WorkerLeasesAsync(cloud);
        var clock = new FakeTimeProvider();
        leases.Clock = clock;
        using var controller = new CancellationTokenSource();
        LeaseTestKit.GrantLate(cloud, controller);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        cloud.OnRelease = (_, _, _) =>
        {
            started.TrySetResult();
            return new TaskCompletionSource().Task;
        };
        var leasing = LeaseAsync(leases, controller.Token);
        await LeaseTestKit.Eventually(() => started.Task.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(30));
        const string detail = "browser provider \"toy-cloud\" did not release browser lease-0 within 30000ms";
        var error = await Assert.ThrowsAsync<EngineException>(() => leasing);
        Assert.Equal("CANCELLED", error.Code);
        Assert.Contains($"\n{detail}", error.Message, StringComparison.Ordinal);
        Assert.Contains(detail, lines);
    }

    [Fact]
    public async Task Gives_back_a_lease_with_an_id_but_no_cdpEndpoint_and_fails_the_request()
    {
        foreach (var scope in new[] { BrowserProviderScope.Worker, BrowserProviderScope.Attempt })
        {
            var cloud = new ToyCloud(scope);
            var (leases, _) = await WorkerLeasesAsync(cloud);
            var bad = new BrowserLease { Id = "no-endpoint" };
            cloud.OnAcquire = (_, _) => Task.FromResult(bad);
            var error = await Assert.ThrowsAsync<EngineException>(() => LeaseAsync(leases, None));
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Equal(
                "browser provider \"toy-cloud\" returned a lease without an id and a cdpEndpoint",
                error.Message
            );
            Assert.Single(cloud.Released);
            Assert.Same(bad, cloud.Released[0]);
        }
    }

    [Fact]
    public async Task Keeps_a_configuration_error_from_acquire_a_configuration_error_named_after_the_provider()
    {
        var (leases, _) = await WorkerLeasesAsync(new KeylessProvider(BrowserProviderScope.Attempt));
        var error = await Assert.ThrowsAsync<ConfigurationException>(() => LeaseAsync(leases, None));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("browser provider \"keyless\" could not lease a browser: TOY_API_KEY is not set", error.Message);
    }

    /// <summary>Slot 0's leases as its worker holds them, attached to what prepare leased in worker scope, with every line they report.</summary>
    private static async Task<(LeasedBrowsers Leases, List<string> Lines)> WorkerLeasesAsync(IBrowserProvider cloud)
    {
        var runner = new LeasedBrowsers(cloud);
        var result = await runner.PrepareAsync(Runner.PrepareInfo(1), None);
        var lines = new List<string>();
        var leases = new LeasedBrowsers(cloud);
        leases.Init(Runner.InitInfo(0, Runner.Widen(result.Env), lines.Add));
        if (cloud.Scope != BrowserProviderScope.Attempt)
        {
            await leases.EndpointAsync(None);
            // The worker's connection asks again for a replacement only once its browser dropped.
            leases.ConnectionEnded(connected: false);
        }

        return (leases, lines);
    }

    /// <summary>The worker's next lease: a replacement in worker scope, a handle's own in attempt scope.</summary>
    private static Task<BrowserLease> LeaseAsync(LeasedBrowsers leases, CancellationToken token) =>
        leases.Scope == BrowserProviderScope.Worker
            ? leases.EndpointAsync(token)
            : leases.StartAttemptAsync("attempt-1", token);
}
