// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.EngineTargets;
using E2E.Tests.ReportJson;

namespace E2E.Tests.PreparedWorkers;

/// <summary>
/// Upstream: packages/e2e/tests/unit/prepared-workers.test.ts, <c>describe('EngineResources.provision')</c>. Partial: the port provisions
/// through <see cref="PreparedEngines.PrepareWorkersAsync{TWorkerData}"/> (upstream's <c>EngineResources.provision</c> is the port's
/// <c>PreparedEngines</c>), so the JSON-safety of resources, the limits 1.5 and NaN (an <c>int?</c> holds neither), the live-reservation, JSON-entry,
/// interrupted-provision and preflight <c>it</c>s, <c>overrides</c>, and the non-array or non-string <c>reservedResources</c> (a typed list holds
/// only strings) are not here.
/// </summary>
[Collection(StandaloneHostCollection.Name)]
public sealed class EngineResourcesProvisionTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly ReportDirectory _report = new();

    public void Dispose() => _report.Dispose();

    private E2ESessionOptions StandaloneOptions(ToyEngine engine) =>
        new()
        {
            ResultsDirectory = _report.Results,
            ProjectRoot = _report.Output,
            TargetName = "kiosk",
            EngineHandle = EngineHandleAdapter.ToHandle(engine),
            CacheEnabled = false,
            TestTitle = "standalone",
        };

    private static Engine<object?> Limited(
        int? limit,
        int entries,
        List<int>? demands = null,
        Action? disposed = null
    ) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "fake",
            Prepare = options =>
            {
                demands?.Add(options.MaxWorkers);
                return Task.FromResult(
                    new EnginePrepareResult<object?>
                    {
                        Workers =
                            entries < 0 ? null : [.. Enumerable.Range(0, entries).Select(i => (object?)$"device-{i}")],
                        Limit = limit,
                        Dispose = _ =>
                        {
                            disposed?.Invoke();
                            return Task.CompletedTask;
                        },
                    }
                );
            },
        };

    private static Engine<object?> Reserving(
        string name,
        Func<EnginePrepareOptions, IReadOnlyList<string>?> reserved,
        List<IReadOnlyList<string>>? calls = null,
        List<string>? disposed = null
    ) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = name,
            Version = "1.0.0",
            Platform = name,
            Prepare = options =>
            {
                calls?.Add(options.ReservedResources);
                return Task.FromResult(
                    new EnginePrepareResult<object?>
                    {
                        Workers = [new object()],
                        ReservedResources = reserved(options),
                        Dispose = _ =>
                        {
                            disposed?.Add(name);
                            return Task.CompletedTask;
                        },
                    }
                );
            },
        };

    private static EnginePrepareOptions Options(string target, IReadOnlyList<string>? held = null) =>
        new()
        {
            RunId = "run",
            TargetName = target,
            MaxWorkers = 1,
            OnNotice = _ => { },
            ReservedResources = held ?? [],
        };

    private static PreparedDisposeScope Scope() =>
        new() { Timeout = TimeSpan.FromMilliseconds(500), OnFailure = cause => throw cause };

    [Fact]
    public async Task Partial_passes_prior_IDs_for_the_same_engine_alongside_caller_reservations_and_overrides()
    {
        var engines = new PreparedEngines();
        var calls = new List<IReadOnlyList<string>>();
        var ids = new[] { "first" };
        var fake = Reserving("fake", _ => [.. ids], calls);
        var other = Reserving("other", _ => [.. ids], calls);

        await engines.PrepareWorkersAsync(fake, Options("web"));
        ids[0] = "other";
        await engines.PrepareWorkersAsync(other, Options("web"));
        ids[0] = "second";
        await engines.PrepareWorkersAsync(fake, Options("second", ["parent"]));

        Assert.Empty(calls[0]);
        Assert.Empty(calls[1]);
        Assert.Equal(["parent", "first"], calls[2]);
        Assert.Equal(["first", "second"], engines.ReservedResources("fake"));
        Assert.Equal(["other"], engines.ReservedResources("other"));
        await engines.DisposeAsync(Scope());
        Assert.Empty(engines.ReservedResources("fake"));
    }

    [Fact]
    public async Task Partial_rejects_an_empty_ID_in_reservedResources_and_still_closes_the_allocation()
    {
        var engines = new PreparedEngines();
        var disposed = new List<string>();

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            engines.PrepareWorkersAsync(Reserving("fake", _ => [""], disposed: disposed), Options("web"))
        );

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("reservedResources", failure.Message);
        Assert.Empty(engines.ReservedResources("fake"));
        await engines.DisposeAsync(Scope());
        Assert.Equal(["fake"], disposed);
    }

    [Fact]
    public async Task Rejects_overlapping_scheduled_targets_and_releases_both_allocations()
    {
        var engines = new PreparedEngines();
        var disposed = new List<string>();
        var fake = Reserving("fake", _ => ["desktop"], disposed: disposed);

        await engines.PrepareWorkersAsync(fake, Options("web"));
        var failure = await Assert.ThrowsAsync<E2EException>(() => engines.PrepareWorkersAsync(fake, Options("other")));

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains("already reserved", failure.Message);
        await engines.DisposeAsync(Scope());
        Assert.Equal(2, disposed.Count);
    }

    [Fact]
    public async Task Applies_the_limit_provision_returns_and_respects_a_smaller_allocation()
    {
        var engines = new PreparedEngines();
        var demands = new List<int>();
        var options = Options("web") with { MaxWorkers = 4 };

        var allocation = await Resources.ProvisionResourcesAsync(engines, Limited(2, 1, demands), options);

        Assert.Equal(1, allocation.Workers);
        Assert.Equal(2, allocation.Limit);
        Assert.Equal(["device-0"], allocation.Resources);
        Assert.Equal([4], demands);
        await engines.DisposeAsync(Scope());
    }

    [Fact]
    public async Task Caps_a_desktop_without_reservations()
    {
        var engines = new PreparedEngines();
        var options = Options("web") with { MaxWorkers = 5 };

        var allocation = await Resources.ProvisionResourcesAsync(engines, Limited(1, -1), options);

        Assert.Equal(new TargetAllocation(1, 1, null), allocation);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Partial_refuses_limit_and_still_closes_what_provision_returned(int limit)
    {
        var engines = new PreparedEngines();
        var closed = false;
        var options = Options("web") with { MaxWorkers = 4 };

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Resources.ProvisionResourcesAsync(engines, Limited(limit, -1, disposed: () => closed = true), options)
        );

        Assert.Equal("ENGINE_FAILURE", failure.Code);
        await engines.DisposeAsync(Scope());
        Assert.True(closed);
    }

    [Fact]
    public async Task Refuses_a_dedicated_launch_on_a_target_with_zero_capacity()
    {
        var toy = new ToyEngine { Limit = 0 };

        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Standalone.OpenAttemptAsync(StandaloneOptions(toy))
        );

        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
    }

    [Fact]
    public async Task Releases_a_cancelled_standalone_reservation_before_another_launch_takes_its_slot()
    {
        var entered = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var disposed = 0;
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "exclusive",
            Version = "1",
            Platform = "native",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ => Task.FromResult(new EngineSessionHandle { Dispose = _ => Task.CompletedTask }),
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
            Prepare = async _ =>
            {
                entered.TrySetResult();
                await release.Task;
                return new EnginePrepareResult<object>
                {
                    Limit = 1,
                    Dispose = _ =>
                    {
                        disposed++;
                        return Task.CompletedTask;
                    },
                };
            },
        };
        var options = new LaunchOptions { Cwd = _report.Output };
        using var request = new CancellationTokenSource();
        var opening = Launch.LaunchAsync(engine, options, request.Token);
        await entered.Task.WaitAsync(Patience);
        await request.CancelAsync();
        release.SetResult();

        var cancelled = await Assert.ThrowsAsync<EngineException>(() => opening.WaitAsync(Patience));
        Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);
        Assert.Equal(1, disposed);

        await using var client = await Launch.LaunchAsync(engine, options);
        var busy = await Assert.ThrowsAsync<EngineException>(() => Launch.LaunchAsync(engine, options));
        Assert.Equal("infrastructure", ErrorSerializer.Classify(busy).Category);
        Assert.True(busy.Retryable);
        Assert.Equal("native", client.Platform);
    }

    [Fact]
    public async Task Uses_the_first_demand_entries_of_more_and_says_so()
    {
        var engines = new PreparedEngines();
        var notices = new List<string>();
        var options = Options("web") with { MaxWorkers = 2 };

        var allocation = await Resources.ProvisionResourcesAsync(engines, Limited(null, 3), options, (line, level) =>
            notices.Add($"{level} {options.TargetName}: {line}")
        );

        Assert.Equal(2, allocation.Workers);
        Assert.Null(allocation.Limit);
        Assert.Equal(["device-0", "device-1"], allocation.Resources);
        Assert.Equal(
            ["Warning web: engine fake provisioned 3 resources for a demand of 2. Using the first 2"],
            notices
        );
        await engines.DisposeAsync(Scope());
    }
}
