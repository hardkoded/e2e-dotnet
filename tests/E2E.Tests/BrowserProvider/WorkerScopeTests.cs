// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.BrowserProvider;

/// <summary>
/// <c>describe('worker scope')</c> of upstream <c>browser-provider.test.ts</c>. A port worker is a <see cref="WebEngineAdapter"/> whose
/// <c>Init</c> ran, an attempt is a <c>StartAsync</c> and the dispose of its session, and the worker's own dispose is
/// <c>DisposeAsync</c>. Two differences from upstream, both in the port's engine. It keeps no browser connection between
/// attempts, so a dropped browser is seen when the attempt that rode it ends, where upstream sees it when the next one starts.
/// And its start runs on promises that already settled, so the lines two concurrent leases log arrive in the order the code
/// runs them, where upstream's interleave. Not ported: "releases the replacement on dispose even when ending the attempt
/// failed", because the port's <c>DisposeAsync</c> does not end an attempt (the session's dispose does), so it has no
/// <c>endAttempt</c> to fail.
/// </summary>
public sealed class WorkerScopeTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>Partial: the two slots lease at once, and the port's leases settle in the order the code runs them, so the lines they log are compared without their order.</summary>
    [Fact]
    public async Task Leases_one_browser_per_slot_at_prepare_hands_the_declared_fields_to_the_workers_and_each_worker_attaches_to_its_own_PARTIAL_the_order_of_the_concurrent_lines_is_not_checked()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var lines = new List<string>();
        var result = await runner.PrepareAsync(Runner.PrepareInfo(2, lines.Add), None);
        Assert.Equal(2, result.Workers);
        Assert.Equal(
            [(0, 2, (string?)null, "run-1", "web"), (1, 2, null, "run-1", "web")],
            cloud
                .Acquired.OrderBy(request => request.Slot)
                .Select(request => (request.Slot, request.Slots, request.AttemptId, request.RunId, request.TargetName))
        );
        Assert.Equal("t", cloud.Acquired[0].Env["BROWSER_TOKEN"]);
        Assert.Single(cloud.Acquired[0].Env);

        // The slots lease at once, so their lines come in no fixed order.
        Assert.Equal("leasing 2 browser(s) from toy-cloud", lines[0]);
        Assert.Equal(
            [
                "toy-cloud (1 of 2): starting",
                "toy-cloud (2 of 2): starting",
                "toy-cloud: leased lease-0",
                "toy-cloud: leased lease-1",
            ],
            lines.Skip(1).Order(StringComparer.Ordinal)
        );
        var variable = Runner.LeasesVariableIn(result.Env.Keys);
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    """{"slots":2,"leases":[{"id":"lease-0","cdpEndpoint":"wss://0.example"},{"id":"lease-1","cdpEndpoint":"wss://1.example"}]}"""
                ),
                JsonNode.Parse(result.Env[variable])
            )
        );

        // Nothing was attached in the runner: leasing is not connecting.
        Assert.Empty(dialer.Endpoints);

        // A worker reads its slot's lease from the environment and attaches to that endpoint.
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(1, new Dictionary<string, string?> { [variable] = result.Env[variable] }));
        await Runner.RunAttemptAsync(worker, "a1");
        await worker.DisposeAsync();
        Assert.Equal(["wss://1.example"], dialer.Endpoints);

        // The worker acquired nothing of its own, so it released nothing.
        Assert.Equal(2, cloud.Acquired.Count);
        Assert.Empty(cloud.Released);

        // The runner releases what it leased, handing back the provider's own objects.
        var finished = new List<string>();
        await runner.FinishAsync(Runner.FinishInfo(finished.Add), None);
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds.Order(StringComparer.Ordinal));
        Assert.Equal(100, Assert.IsType<ToyLease>(cloud.Released[0]).Secret.Length);
        Assert.Equal(["toy-cloud: released 2 browser(s)"], finished);
        await runner.FinishAsync(Runner.FinishInfo(), None);
        Assert.Equal(2, cloud.Released.Count);
    }

    [Fact]
    public async Task Leases_nothing_for_a_target_with_no_slots()
    {
        var cloud = new ToyCloud();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var result = await runner.PrepareAsync(Runner.PrepareInfo(0), None);
        Assert.Null(result.Workers);
        Assert.Empty(result.Env);
        Assert.Empty(cloud.Acquired);
        await runner.FinishAsync(Runner.FinishInfo(), None);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Holds_the_slots_that_leased_when_another_fails_so_finish_releases_them_and_fails_the_run_before_any_test()
    {
        var cloud = new ToyCloud(failSlot: 1);
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.PrepareAsync(Runner.PrepareInfo(2), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 1",
            error.Message,
            StringComparison.Ordinal
        );
        await runner.FinishAsync(Runner.FinishInfo(), None);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Names_the_rejected_release_alongside_the_acquisition_failure_when_the_rollback_fails()
    {
        var cloud = new ToyCloud(failSlot: 1, failRelease: true);
        var notices = new List<string>();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        const string detail = "browser provider \"toy-cloud\" could not release browser lease-0: stop failed";
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            runner.PrepareAsync(Runner.PrepareInfo(2, notices.Add), None)
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal(
            $"browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 1\n{detail}",
            error.Message
        );
        Assert.Equal(
            "browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 1",
            error.InnerException?.Message
        );
        Assert.Contains($"cleanup after failed prepare: {detail}", notices);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
    }

    [Fact]
    public async Task Names_every_rejected_release_when_the_rollback_fails()
    {
        var calls = 0;
        var cloud = new ToyCloud(failSlot: 2)
        {
            OnRelease = (_, _, _) =>
                Interlocked.Increment(ref calls) == 1
                    ? Task.FromException(new InvalidOperationException("access denied"))
                    : Task.FromException(new InvalidOperationException("service unavailable")),
        };
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.PrepareAsync(Runner.PrepareInfo(3), None));
        Assert.Contains(
            "no capacity for slot 2\nbrowser provider \"toy-cloud\" could not release browser lease-0: access denied; could not release browser lease-1: service unavailable",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Gives_a_rollback_release_that_ignores_its_signal_its_30_second_budget_then_names_it()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        CancellationToken signal = default;
        var cloud = new ToyCloud(failSlot: 1)
        {
            OnRelease = (_, _, token) =>
            {
                signal = token;
                return new TaskCompletionSource().Task;
            },
        };
        var notices = new List<string>();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud }) { Clock = clock };
        var preparing = runner.PrepareAsync(Runner.PrepareInfo(2, notices.Add), None);
        await Eventually(() => cloud.Released.Count == 1);
        clock.Advance(TimeSpan.FromMilliseconds(29_999));
        Assert.Equal("lease-0", cloud.Released[0].Id);
        Assert.False(signal.IsCancellationRequested);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(signal.IsCancellationRequested);
        const string detail = "browser provider \"toy-cloud\" did not release browser lease-0 within 30000ms";
        var error = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.EndsWith($"no capacity for slot 1\n{detail}", error.Message, StringComparison.Ordinal);
        Assert.Equal(
            "browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 1",
            error.InnerException?.Message
        );
        Assert.Contains($"cleanup after failed prepare: {detail}", notices);
    }

    [Fact]
    public async Task Keeps_a_rejected_rollback_release_when_a_sibling_release_stalls_past_the_deadline()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var cloud = new ToyCloud(failSlot: 2)
        {
            OnRelease = (lease, _, _) =>
                lease.Id == "lease-0"
                    ? Task.FromException(new InvalidOperationException("stop failed"))
                    : new TaskCompletionSource().Task,
        };
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud }) { Clock = clock };
        var preparing = runner.PrepareAsync(Runner.PrepareInfo(3), None);
        await Eventually(() => cloud.Released.Count == 2);
        clock.Advance(TimeSpan.FromSeconds(30));
        var error = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Contains(
            "no capacity for slot 2\nbrowser provider \"toy-cloud\" could not release browser lease-0: stop failed; did not release browser lease-1 within 30000ms",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Names_a_lease_object_handed_to_two_slots_as_pending_while_its_second_release_stalls()
    {
        var shared = new BrowserLease { Id = "lease-shared", CdpEndpoint = "wss://shared.example" };
        var releases = 0;
        var cloud = new ToyCloud
        {
            OnAcquire = (_, _) => Task.FromResult(shared),
            OnRelease = (_, _, _) =>
                Interlocked.Increment(ref releases) == 1 ? Task.CompletedTask : new TaskCompletionSource().Task,
        };
        var (runner, _) = await Runner.PreparedAsync(cloud, 2);
        using var abort = new CancellationTokenSource();
        var finishing = runner.FinishAsync(
            Runner.FinishInfo() with
            {
                CleanupTimeout = TimeSpan.FromMilliseconds(50),
            },
            abort.Token
        );
        // The first release settles before the abort.
        await Eventually(() => Volatile.Read(ref releases) == 2);
        await Task.Delay(10);
        await abort.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => finishing);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("browser provider \"toy-cloud\" did not release browser lease-shared within 50ms", error.Message);
    }

    [Fact]
    public async Task Stops_waiting_for_a_prepared_release_once_the_dispose_signal_aborts_and_skips_the_sweep_past_its_deadline()
    {
        var cloud = new ToyCloud(sweep: ToySweep.Open) { OnRelease = (_, _, _) => new TaskCompletionSource().Task };
        var (runner, _) = await Runner.PreparedAsync(cloud, 1);
        using var abort = new CancellationTokenSource();
        var finishing = runner.FinishAsync(
            Runner.FinishInfo() with
            {
                CleanupTimeout = TimeSpan.FromMilliseconds(50),
            },
            abort.Token
        );
        await abort.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => finishing);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("browser provider \"toy-cloud\" did not release browser lease-0 within 50ms", error.Message);
        Assert.Empty(cloud.Swept);
    }

    [Fact]
    public async Task Reports_ENGINE_FAILURE_when_a_configuration_error_settles_first_but_another_release_failed_otherwise()
    {
        var cloud = new ToyCloud
        {
            OnRelease = async (lease, _, _) =>
            {
                if (lease.Id == "lease-0")
                {
                    throw new ConfigurationException("INVALID_CONFIG", "TOY_API_KEY was revoked");
                }

                await Task.Delay(10);
                throw new InvalidOperationException("stop failed");
            },
        };
        var (runner, _) = await Runner.PreparedAsync(cloud, 2);
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            runner.FinishAsync(Runner.FinishInfo() with { CleanupTimeout = TimeSpan.FromSeconds(1) }, None)
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal(
            "browser provider \"toy-cloud\" could not release browser lease-0: TOY_API_KEY was revoked; could not release browser lease-1: stop failed",
            error.Message
        );
    }

    /// <summary>Waits for what a stalled call does on another thread, bounded so a test that never gets there fails.</summary>
    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Treats_an_acquire_that_throws_before_its_first_await_like_any_other_failed_slot()
    {
        var sync = new SyncProvider();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = sync });
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.PrepareAsync(Runner.PrepareInfo(2), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains("token missing", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_release_failure_once_every_lease_was_tried()
    {
        var cloud = new ToyCloud(failRelease: true);
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        await runner.PrepareAsync(Runner.PrepareInfo(2), None);
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.FinishAsync(Runner.FinishInfo(), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not release browser lease-0: stop failed; could not release browser lease-1: stop failed",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Rejects_leases_too_large_for_a_worker_environment_by_bytes()
    {
        // Multi-byte characters: the cap is on bytes, not string length.
        var oversized = new InlineProvider("huge", request =>
            Task.FromResult(
                new BrowserLease { Id = $"l-{request.Slot}", CdpEndpoint = "wss://d.example/" + new string('ż', 9_000) }
            )
        );
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = oversized });
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.PrepareAsync(Runner.PrepareInfo(1), None));
        Assert.Contains("the worker environment carries at most 16384", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Partial: an id is typed as a string, so upstream's <c>{ id: 7 }</c> cannot be written; a null id is the nearest case.</summary>
    [Fact]
    public async Task Refuses_a_lease_without_an_id_and_has_nothing_to_release_for_it_PARTIAL_an_id_is_typed_as_a_string()
    {
        BrowserLease?[] leases = [null, new BrowserLease(), new BrowserLease { CdpEndpoint = "wss://d.example" }];
        foreach (var lease in leases)
        {
            var odd = new InlineProvider("odd", _ => Task.FromResult(lease!));
            var runner = new WebEngineAdapter(new WebEngineOptions { Browser = odd });
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                runner.PrepareAsync(Runner.PrepareInfo(1), None)
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains(
                "browser provider \"odd\" returned a lease without an id and a cdpEndpoint",
                error.Message,
                StringComparison.Ordinal
            );
            await runner.FinishAsync(Runner.FinishInfo(), None);
            Assert.Empty(odd.Released);
        }
    }

    /// <summary>Partial: a lease is typed, so upstream's <c>reconnectEndpoint: 7</c> cannot be written; a blank one is the nearest case.</summary>
    [Fact]
    public async Task Refuses_a_lease_with_an_id_but_no_cdpEndpoint_or_with_a_reconnectEndpoint_that_is_not_one_and_releases_it_with_the_slots_that_leased_PARTIAL_a_typed_reconnectEndpoint_is_a_string()
    {
        BrowserLease[] badLeases =
        [
            new BrowserLease { Id = "bare" },
            new BrowserLease { Id = " ", CdpEndpoint = "wss://d.example" },
            new BrowserLease { Id = "x", CdpEndpoint = " " },
            new BrowserLease
            {
                Id = "x",
                CdpEndpoint = "wss://d.example",
                ReconnectEndpoint = " ",
            },
        ];
        foreach (var bad in badLeases)
        {
            var mixed = new InlineProvider("mixed", request =>
                Task.FromResult(
                    request.Slot == 0 ? new BrowserLease { Id = "lease-0", CdpEndpoint = "wss://0.example" } : bad
                )
            );
            var runner = new WebEngineAdapter(new WebEngineOptions { Browser = mixed });
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                runner.PrepareAsync(Runner.PrepareInfo(2), None)
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Equal("browser provider \"mixed\" returned a lease without an id and a cdpEndpoint", error.Message);

            // The provider started a browser for it, so it is billed until released: the failed prepare hands back the very object.
            Assert.Equal(2, mixed.Released.Count);
            Assert.Contains(mixed.Released, lease => ReferenceEquals(lease, bad));
        }
    }

    [Fact]
    public async Task Keeps_a_configuration_error_from_acquire_a_configuration_error_named_after_the_provider()
    {
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = new KeylessProvider() });
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            runner.PrepareAsync(Runner.PrepareInfo(1), None)
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("browser provider \"keyless\" could not lease a browser: TOY_API_KEY is not set", error.Message);
    }

    [Fact]
    public async Task Releases_the_one_lease_that_arrived_after_prepare_was_cancelled_under_a_signal_of_its_own()
    {
        var cloud = new ToyCloud();
        using var controller = new CancellationTokenSource();
        LeaseTestKit.GrantLate(cloud, controller);
        var signals = new List<CancellationToken>();
        cloud.OnRelease = (granted, context, token) =>
        {
            signals.Add(token);
            // Fails under a cancelled token, as a fetch handed one does.
            return token.IsCancellationRequested
                ? Task.FromException(new OperationCanceledException(token))
                : Task.CompletedTask;
        };
        var lines = new List<string>();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            runner.PrepareAsync(Runner.PrepareInfo(1, lines.Add), controller.Token)
        );
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal("browser lease from \"toy-cloud\" cancelled", error.Message);
        Assert.Equal(["lease-0"], cloud.ReleasedIds);
        Assert.Equal([false], signals.Select(signal => signal.IsCancellationRequested));
        Assert.Contains("toy-cloud: released 1 browser(s)", lines);
        Assert.DoesNotContain("toy-cloud: leased lease-0", lines);
    }

    [Fact]
    public async Task Asks_the_provider_for_nothing_when_prepare_was_cancelled_before_it_asked()
    {
        var cloud = new ToyCloud();
        using var controller = new CancellationTokenSource();
        await controller.CancelAsync();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud });
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            runner.PrepareAsync(Runner.PrepareInfo(2), controller.Token)
        );
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal("browser lease from \"toy-cloud\" cancelled", error.Message);
        Assert.Empty(cloud.Acquired);
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Releases_the_granted_slot_as_soon_as_prepare_is_cancelled_without_waiting_for_a_slot_that_never_answers()
    {
        var cloud = new ToyCloud();
        var grant = LeaseTestKit.StallSlot(cloud, 1);
        var signals = new List<CancellationToken>();
        cloud.OnRelease = (granted, context, token) =>
        {
            signals.Add(token);
            return token.IsCancellationRequested
                ? Task.FromException(new OperationCanceledException(token))
                : Task.CompletedTask;
        };
        var clock = new FakeTimeProvider();
        using var controller = new CancellationTokenSource();
        var lines = new List<string>();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud }) { Clock = clock };
        var preparing = runner.PrepareAsync(Runner.PrepareInfo(2, lines.Add), controller.Token);
        await LeaseTestKit.Eventually(() => lines.Contains("toy-cloud: leased lease-0"));
        await controller.CancelAsync();
        await LeaseTestKit.Eventually(() => cloud.ReleasedIds.SequenceEqual(["lease-0"]));

        // Slot 0 went back at the abort, under the rollback's signal, while slot 1 is still unanswered.
        Assert.Equal([false], signals.Select(signal => signal.IsCancellationRequested));
        clock.Advance(TimeSpan.FromMilliseconds(29_999));
        Assert.False(preparing.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        const string detail = "browser provider \"toy-cloud\" did not answer 1 browser request(s) within 30000ms";
        var error = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal($"browser lease from \"toy-cloud\" cancelled\n{detail}", error.Message);
        Assert.Contains($"cleanup after failed prepare: {detail}", lines);

        // The grant that lands past the budget still goes back, once, under a live signal of its own.
        grant();
        await LeaseTestKit.Eventually(() => cloud.ReleasedIds.SequenceEqual(["lease-0", "lease-1"]));
        Assert.Equal([true, false], signals.Select(signal => signal.IsCancellationRequested));
    }

    [Fact]
    public async Task Releases_a_slot_granted_after_another_failed_as_it_arrives_once_and_fails_without_spending_the_rest_of_the_budget()
    {
        var cloud = new ToyCloud(failSlot: 1);
        var grant = LeaseTestKit.StallSlot(cloud, 2);
        var clock = new CountingClock();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud }) { Clock = clock };
        var preparing = runner.PrepareAsync(Runner.PrepareInfo(3), None);
        await LeaseTestKit.Eventually(() => cloud.ReleasedIds.SequenceEqual(["lease-0"]));
        Assert.False(preparing.IsCompleted);
        clock.Advance(TimeSpan.FromMilliseconds(5_000));
        grant();
        var error = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 1", error.Message);
        Assert.Equal(["lease-0", "lease-1"], cloud.ReleasedIds);
        Assert.Equal(0, clock.Live);
    }

    [Fact]
    public async Task Aborts_the_request_of_a_slot_still_waiting_on_its_browser_as_soon_as_another_slot_fails_and_leaves_the_callers_signal_alone()
    {
        var cloud = new ToyCloud(failSlot: 0);
        CancellationToken waiting = default;
        var deleted = false;
        // A service call that started a machine and waits for its CDP endpoint: only the abort makes it delete the machine and give up.
        cloud.OnAcquire = (request, token) =>
        {
            if (request.Slot != 1)
            {
                return cloud.Grant(request);
            }

            waiting = token;
            var pending = new TaskCompletionSource<BrowserLease>(TaskCreationOptions.RunContinuationsAsynchronously);
            token.Register(() =>
            {
                deleted = true;
                pending.TrySetException(new OperationCanceledException(token));
            });
            return pending.Task;
        };
        var clock = new CountingClock();
        using var caller = new CancellationTokenSource();
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = cloud }) { Clock = clock };
        var preparing = runner.PrepareAsync(Runner.PrepareInfo(2), caller.Token);
        await LeaseTestKit.Eventually(() => waiting.IsCancellationRequested);
        Assert.True(deleted);
        Assert.False(caller.IsCancellationRequested);

        // Slot 1 answered the abort, so the failure is slot 0's own, with nothing left unanswered and none of the budget spent.
        var error = await Assert.ThrowsAsync<EngineException>(() => preparing);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("browser provider \"toy-cloud\" could not lease a browser: no capacity for slot 0", error.Message);
        Assert.Empty(cloud.Released);
        Assert.Equal(0, clock.Live);
    }

    [Fact]
    public async Task Reports_an_EngineError_from_acquire_as_ENGINE_FAILURE_with_the_providers_own_text_whatever_its_code()
    {
        var timedOut = new InlineProvider("slow", _ =>
            throw new EngineException(EngineErrorCodes.OperationTimeout, "session API timed out", retryable: false)
        );
        var runner = new WebEngineAdapter(new WebEngineOptions { Browser = timedOut });
        var error = await Assert.ThrowsAsync<EngineException>(() => runner.PrepareAsync(Runner.PrepareInfo(1), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal("browser provider \"slow\" could not lease a browser: session API timed out", error.Message);
    }

    [Fact]
    public async Task Fails_init_when_prepare_left_nothing_it_can_read_or_the_slot_is_outside_the_leases()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var variable = Runner.LeasesVariableIn(env.Keys);
        var bare = Assert.Throws<EngineException>(() => dialer.Engine(cloud).Init(Runner.InitInfo(0)));
        Assert.Equal("ENGINE_FAILURE", bare.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" prepared nothing for target \"web\"",
            bare.Message,
            StringComparison.Ordinal
        );
        foreach (
            var raw in new[]
            {
                "not json",
                "[]",
                """{"slots":1,"leases":[{"id":"x"}]}""",
                """{"slots":-1,"leases":[]}""",
            }
        )
        {
            var unreadable = Assert.Throws<EngineException>(() =>
                dialer.Engine(cloud).Init(Runner.InitInfo(0, new Dictionary<string, string?> { [variable] = raw }))
            );
            Assert.Contains("prepared nothing for target \"web\"", unreadable.Message, StringComparison.Ordinal);
        }

        var outside = Assert.Throws<EngineException>(() =>
            dialer
                .Engine(cloud)
                .Init(Runner.InitInfo(1, new Dictionary<string, string?> { [variable] = env[variable] }))
        );
        Assert.Contains(
            "worker slot 1 is outside the 1 browser(s) \"toy-cloud\" leased",
            outside.Message,
            StringComparison.Ordinal
        );
        Assert.Empty(dialer.Endpoints);
    }

    /// <summary>Partial: the port keeps no browser connection between attempts, so the browser drops while an attempt rides it and the replacement is leased at the next start; upstream drops it between attempts.</summary>
    [Fact]
    public async Task Leases_a_replacement_in_the_worker_once_its_browser_dropped_releases_only_what_the_worker_acquired_and_the_rest_on_dispose_PARTIAL_the_drop_is_seen_when_the_attempt_ends_not_at_the_next_start()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (runner, env) = await Runner.PreparedAsync(cloud, 2);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        await Runner.RunAttemptAsync(worker, "a1");

        // A connected browser is kept across attempts: no new lease.
        Assert.Equal(2, cloud.Acquired.Count);

        // The browser drops while the next attempt rides it.
        var second = await worker.StartAsync(Runner.Attempt("a2"), None);
        dialer.Browsers[1].Drop();
        await second.DisposeAsync();
        Assert.Equal(2, cloud.Acquired.Count);

        var third = await worker.StartAsync(Runner.Attempt("a3"), None);
        Assert.Equal(["wss://0.example", "wss://0.example", "wss://2.example"], dialer.Endpoints);

        // The replacement is asked for the same slot, from the worker, with no attempt id.
        Assert.Equal(
            (0, 2, "run-1", "web"),
            (cloud.Acquired[^1].Slot, cloud.Acquired[^1].Slots, cloud.Acquired[^1].RunId, cloud.Acquired[^1].TargetName)
        );
        Assert.Null(cloud.Acquired[^1].AttemptId);

        // The dead lease came from prepare: the runner's finish releases it, not the worker.
        Assert.Empty(cloud.Released);
        dialer.Browsers[2].Drop();
        await third.DisposeAsync();

        await using var fourth = await worker.StartAsync(Runner.Attempt("a4"), None);

        // A dead replacement is the worker's own to release.
        Assert.Equal(["lease-2"], cloud.ReleasedIds);
        await fourth.DisposeAsync();
        await worker.DisposeAsync();
        Assert.Equal(["lease-2", "lease-3"], cloud.ReleasedIds);

        await runner.FinishAsync(Runner.FinishInfo(), None);
        Assert.Equal(["lease-2", "lease-3", "lease-0", "lease-1"], cloud.ReleasedIds.Take(4));
    }

    /// <summary>Partial: the port keeps no browser connection between attempts, so the browser drops while an attempt rides it and the replacement is leased at the next start; upstream drops it between attempts.</summary>
    [Fact]
    public async Task Reports_the_progress_a_replacement_lease_logs_through_the_workers_line_to_the_reporter_PARTIAL_the_drop_is_seen_when_the_attempt_ends_not_at_the_next_start()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var lines = new List<string>();
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env, lines.Add));
        await Runner.RunAttemptAsync(worker, "a1");
        Assert.Empty(lines);
        var second = await worker.StartAsync(Runner.Attempt("a2"), None);
        dialer.Browsers[1].Drop();
        await second.DisposeAsync();
        await Runner.RunAttemptAsync(worker, "a3");
        Assert.Equal(["toy-cloud: starting"], lines);
        await worker.DisposeAsync();
    }

    /// <summary>Partial: the port keeps no browser connection between attempts, so the browser drops while an attempt rides it and the replacement is leased at the next start; upstream drops it between attempts.</summary>
    [Fact]
    public async Task Gives_back_a_replacement_that_arrives_after_the_worker_was_disposed_and_never_commits_it_PARTIAL_the_drop_is_seen_when_the_attempt_ends_not_at_the_next_start()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var first = await worker.StartAsync(Runner.Attempt("a1"), None);
        dialer.Browsers[0].Drop();
        await first.DisposeAsync();
        var granted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = false;
        cloud.OnAcquire = async (request, token) =>
        {
            requested = true;
            await granted.Task;
            return await cloud.Grant(request);
        };
        var starting = Assert.ThrowsAsync<EngineException>(() => worker.StartAsync(Runner.Attempt("a2"), None));
        await PollAsync(() => requested);
        await worker.DisposeAsync();
        Assert.Empty(cloud.Released);
        granted.SetResult();
        var error = await starting;
        Assert.Equal("CANCELLED", error.Code);
        await PollAsync(() => cloud.ReleasedIds.SequenceEqual(["lease-1"]));
        Assert.Equal(["wss://0.example"], dialer.Endpoints);
    }

    /// <summary>Partial: the port keeps no browser connection between attempts, so the browser drops while an attempt rides it and the replacement is leased at the next start; upstream drops it between attempts.</summary>
    [Fact]
    public async Task Fails_the_attempt_start_naming_the_provider_when_no_replacement_can_be_leased_PARTIAL_the_drop_is_seen_when_the_attempt_ends_not_at_the_next_start()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var first = await worker.StartAsync(Runner.Attempt("a1"), None);
        dialer.Browsers[0].Drop();
        await first.DisposeAsync();
        cloud.OnAcquire = (request, token) => throw new InvalidOperationException("quota exhausted");
        var error = await Assert.ThrowsAsync<EngineException>(() => worker.StartAsync(Runner.Attempt("a2"), None));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "browser provider \"toy-cloud\" could not lease a browser: quota exhausted",
            error.Message,
            StringComparison.Ordinal
        );
        await worker.DisposeAsync();
        Assert.Empty(cloud.Released);
    }

    [Fact]
    public async Task Keeps_a_configuration_error_from_a_replacement_lease_a_configuration_error_named_after_the_provider()
    {
        var cloud = new ToyCloud();
        var dialer = new Dialer();
        var (_, env) = await Runner.PreparedAsync(cloud, 1);
        var worker = dialer.Engine(cloud);
        worker.Init(Runner.InitInfo(0, env));
        var first = await worker.StartAsync(Runner.Attempt("a1"), None);
        dialer.Browsers[0].Drop();
        await first.DisposeAsync();
        cloud.OnAcquire = (request, token) =>
            throw new ConfigurationException("INVALID_CONFIG", "TOY_API_KEY is not set");
        var opening = Assert.ThrowsAsync<ConfigurationException>(() => worker.StartAsync(Runner.Attempt("a2"), None));
        var error = await opening;
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("browser provider \"toy-cloud\" could not lease a browser: TOY_API_KEY is not set", error.Message);
        await worker.DisposeAsync();
    }

    private static async Task PollAsync(Func<bool> condition)
    {
        for (var tries = 0; !condition() && tries < 200; tries++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>An acquire that throws before it returns a task.</summary>
    private sealed class SyncProvider : IBrowserProvider
    {
        public string Name => "sync";

        public Task<BrowserLease> AcquireAsync(BrowserRequest request, CancellationToken cancellationToken) =>
            request.Slot == 1
                ? throw new InvalidOperationException("token missing")
                : Task.FromResult(new BrowserLease { Id = $"l-{request.Slot}", CdpEndpoint = "wss://d.example" });

        public Task ReleaseAsync(
            BrowserLease lease,
            BrowserReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }
}
