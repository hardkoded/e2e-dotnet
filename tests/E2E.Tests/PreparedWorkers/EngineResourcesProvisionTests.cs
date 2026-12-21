// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.PreparedWorkers;

/// <summary>
/// Upstream: packages/e2e/tests/unit/prepared-workers.test.ts, <c>describe('EngineResources.provision')</c>. Partial: the port provisions
/// through <see cref="PreparedEngines.PrepareWorkersAsync{TWorkerData}"/> (upstream's <c>EngineResources.provision</c> is the port's
/// <c>PreparedEngines</c>), so the cases that need upstream's runner <c>provisionResources</c> (the allocation a <c>limit</c> caps, zero
/// capacity, the JSON-safety of resources), <c>overrides</c>, and the non-array or non-string <c>reservedResources</c> (a typed list holds
/// only strings) are not here.
/// </summary>
public sealed class EngineResourcesProvisionTests
{
    private static Engine<object?> Reserving(
        string name,
        Func<EnginePrepareOptions, IReadOnlyList<string>?> reserved,
        List<IReadOnlyList<string>>? calls = null,
        List<string>? disposed = null
    ) =>
        new()
        {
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
}
