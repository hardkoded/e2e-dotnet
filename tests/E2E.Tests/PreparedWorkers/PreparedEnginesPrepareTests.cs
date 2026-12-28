// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.BrowserProvider;

namespace E2E.Tests.PreparedWorkers;

/// <summary>
/// Upstream: packages/e2e/tests/unit/prepared-workers.test.ts, <c>describe('PreparedEngines.prepare')</c>. Partial: the port prepares through
/// <see cref="PreparedEngines.PrepareWorkersAsync{TWorkerData}"/>, since <c>PreparedEngines</c> still serves <c>IEngine</c> until the engines move onto handles (#3090, #3019). The JSON-safety
/// cases (<c>refuses %s as a non-retryable engine failure, and still disposes what it prepared</c>) cannot be written: a worker entry is a typed
/// value that stays in-process, so a function, a class instance, <c>BigInt</c> or a hole is not an entry the type admits.
/// </summary>
public sealed class PreparedEnginesPrepareTests
{
    private static Engine<object?> Preparing(IReadOnlyList<object?> workers) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "fake",
            Prepare = _ => Task.FromResult(new EnginePrepareResult<object?> { Workers = workers }),
        };

    private static EnginePrepareOptions Options(int maxWorkers, Action<string>? notice = null) =>
        new()
        {
            RunId = "run",
            TargetName = "web",
            ProjectRoot = "/tmp/project",
            MaxWorkers = maxWorkers,
            OnEvent = line => notice?.Invoke(line.Message),
        };

    [Fact]
    public async Task Partial_hands_worker_entries_over_as_they_are()
    {
        object?[] workers = [new Dictionary<string, object?> { ["device"] = "A", ["port"] = 4723 }, null, "B"];

        var prepared = await new PreparedEngines().PrepareWorkersAsync(Preparing(workers), Options(3));

        Assert.Equal(3, prepared.Workers!.Count);
        Assert.Same(workers[0], prepared.Workers[0]);
        var first = Assert.IsType<Dictionary<string, object?>>(prepared.Workers[0]);
        Assert.Equal("A", first["device"]);
        Assert.Equal(4723, first["port"]);
        Assert.Null(prepared.Workers[1]);
        Assert.Equal("B", prepared.Workers[2]);
    }

    [Fact]
    public async Task Keeps_an_interrupted_prepare_CANCELLED_and_names_the_lease_its_rollback_could_not_release_PARTIAL_WebEngine_is_not_prepared_through_PreparedEngines()
    {
        using var interrupt = new CancellationTokenSource();
        var firstLeased = new TaskCompletionSource();
        var farm = new ToyCloud(failRelease: true);
        farm.OnAcquire = async (request, _) =>
        {
            if (request.Slot == 0)
            {
                var lease = await farm.Grant(request);
                firstLeased.SetResult();
                return lease;
            }

            await firstLeased.Task;
            await interrupt.CancelAsync();
            throw new InvalidOperationException("gave up");
        };
        var engine = new WebEngineAdapter(new WebEngineOptions { Browser = farm });
        var info = new EnginePrepareInfo
        {
            RunId = "run",
            TargetName = "web",
            Slots = 2,
            Env = new Dictionary<string, string?>(),
            Log = _ => { },
        };

        // Partial: WebEngineAdapter does not implement IPreparableEngine, so PreparedEngines cannot prepare it; the engine's own prepare is
        // translated as PreparedEngines.AwaitAsync does, with the interrupt as the caller's token.
        var thrown = await Assert.ThrowsAsync<EngineException>(() => engine.PrepareAsync(info, interrupt.Token));
        var error = ErrorSerializer.TranslateProvisioningError(thrown, "", interrupt.Token);

        var (category, code, message, _) = ErrorSerializer.Classify(error);
        Assert.Equal("infrastructure", category);
        Assert.Equal("CANCELLED", code);
        Assert.Contains("could not release browser lease-0: stop failed", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uses_the_first_maxWorkers_entries_of_more_and_says_so()
    {
        var notices = new List<string>();
        object?[] workers = ["A", "B", "C"];

        var prepared = await new PreparedEngines().PrepareWorkersAsync(Preparing(workers), Options(2, notices.Add));

        Assert.Equal(workers[..2], prepared.Workers);
        Assert.Equal(["engine fake provisioned 3 resources for a demand of 2. Using the first 2"], notices);
    }

    [Fact]
    public async Task A_result_with_no_worker_entry_is_a_non_retryable_engine_failure()
    {
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            new PreparedEngines().PrepareWorkersAsync(Preparing(Array.Empty<object?>()), Options(1))
        );

        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains("prepare() returned no worker entry", error.Message);
    }

    [Fact]
    public async Task A_result_that_is_refused_still_disposes_what_it_prepared()
    {
        var disposed = new List<string>();
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "fake",
            Prepare = _ =>
                Task.FromResult(
                    new EnginePrepareResult<object?>
                    {
                        Workers = Array.Empty<object?>(),
                        Dispose = _ =>
                        {
                            disposed.Add("fake");
                            return Task.CompletedTask;
                        },
                    }
                ),
        };

        var engines = new PreparedEngines();
        await Assert.ThrowsAsync<EngineException>(() => engines.PrepareWorkersAsync(engine, Options(1)));
        await engines.DisposeAsync(
            new PreparedDisposeScope { Timeout = TimeSpan.FromSeconds(60), OnFailure = _ => { } }
        );

        Assert.Equal(["fake"], disposed);
    }
}
