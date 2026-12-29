// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineTargets;

/// <summary>How a <see cref="ToyEngine"/>'s <c>prepare</c> and <c>finish</c> behave. Upstream's <c>withPrepare</c> option of <c>toyEngine</c>.</summary>
internal enum ToyPrepare
{
    /// <summary>Prepare leaves <c>TOY_POOL</c> and finish returns.</summary>
    Ok,

    /// <summary>Prepare throws <c>toolchain missing</c>.</summary>
    Fail,

    /// <summary>Finish ignores its token and never returns.</summary>
    HangFinish,
}

/// <summary>
/// A two-node screen: a counter value and a button that increments it. Refs are stable, as a device's are not but this toy's are. Upstream's
/// <c>toyEngine</c> (<c>tests/integration/engine-target.test.ts</c>), with its <c>prepare</c> hooks: <see cref="Lifecycle"/> says the order
/// they and the attempt ran in, <c>init</c> being the open of a handle, <c>dispose</c> its end, and <c>finish</c> what <c>prepare</c> releases.
/// </summary>
internal sealed class ToyEngine(ToyPrepare prepare = ToyPrepare.Ok)
{
    private readonly List<string> _lifecycle = [];

    public IReadOnlyList<string> Lifecycle
    {
        get
        {
            lock (_lifecycle)
            {
                return [.. _lifecycle];
            }
        }
    }

    public int Count { get; private set; }

    /// <summary>What the host handed prepare, and the worker's start.</summary>
    public EnginePrepareOptions? Prepared { get; private set; }

    public EngineStartOptions<object>? Started { get; private set; }

    /// <summary>Runs inside the open of a handle after it logged <c>init</c>: a wait, or a throw.</summary>
    public Func<EngineOpenOptions, Task>? OnStart { get; init; }

    /// <summary>Runs inside the end of an attempt's handle after it logged <c>dispose</c>: a throw. Upstream's <c>onEndAttempt</c>.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>Runs inside prepare after it logged <c>prepare</c>: a wait that may ignore its token.</summary>
    public Func<CancellationToken, Task>? OnPrepare { get; init; }

    /// <summary>Runs inside finish after it logged <c>finish</c>: a throw.</summary>
    public Func<CancellationToken, Task>? OnFinish { get; init; }

    public string Name { get; init; } = "toy-device";

    public string Platform => "ios";

    /// <summary>Whether the handle records video.</summary>
    public bool Video { get; init; }

    /// <summary>How many videos were started, on a handle that records them.</summary>
    public int VideoStarts { get; private set; }

    /// <summary>The line prepare logs; null for none.</summary>
    public string? PrepareLog { get; init; } = "provisioning toy device";

    /// <summary>The most runtimes prepare allows the target to run at once; null when it sets none.</summary>
    public int? Limit { get; init; }

    /// <summary>Resource ids prepare reserves for the engine; empty when it reserves none.</summary>
    public IReadOnlyList<string>? ReservedResources { get; init; }

    /// <summary>One engine for the toy's life: core keys what it prepared and started on the engine.</summary>
    public Engine<object> Engine =>
        field ??= new Engine<object>
        {
            Name = Name,
            Version = "1.0.0",
            Platform = Platform,
            AppIdentity = (_, _) => "test-app",
            Prepare = PrepareAsync,
            Start = options =>
            {
                Started = options;
                return Task.FromResult(new EngineWorker { Open = OpenAsync, Dispose = _ => Task.CompletedTask });
            },
        };

    private async Task<EnginePrepareResult<object>> PrepareAsync(EnginePrepareOptions options)
    {
        Record("prepare");
        Prepared = options;
        if (PrepareLog is { } line)
        {
            options.OnEvent(new EngineEvent.Notice(line));
        }

        if (OnPrepare is { } wait)
        {
            await wait(options.Signal).ConfigureAwait(false);
        }

        if (prepare == ToyPrepare.Fail)
        {
            throw new InvalidOperationException("toolchain missing");
        }

        // What prepare provisioned reaches the worker as its entry.
        return new EnginePrepareResult<object>
        {
            Workers = ["sim-a,sim-b"],
            ReservedResources = ReservedResources,
            Limit = Limit,
            Dispose = FinishAsync,
        };
    }

    private async Task FinishAsync(EngineDisposeOptions options)
    {
        Record("finish");
        if (prepare == ToyPrepare.HangFinish)
        {
            // Ignores its token on purpose: the host must not wait on it.
            await new TaskCompletionSource().Task.ConfigureAwait(false);
        }

        if (OnFinish is { } fail)
        {
            await fail(options.Signal).ConfigureAwait(false);
        }
    }

    private async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions options)
    {
        Record("init");
        if (OnStart is { } start)
        {
            await start(options).ConfigureAwait(false);
        }

        return new EngineSessionHandle
        {
            Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
            Locate = (expression, _) =>
                Task.FromResult<IReadOnlyList<SemanticNode>>([
                    .. E2E.LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden),
                ]),
            Perform = (reference, action, _) =>
            {
                if (reference.Id != "increment" || action is not LocatorAction.Tap)
                {
                    throw new EngineException("NOT_ACTIONABLE", "the toy only taps its button");
                }

                Count++;
                return Task.CompletedTask;
            },
            Actions = new EngineActions
            {
                Kinds =
                [
                    .. EngineActionKinds.Locator.Where(kind =>
                        kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                    ),
                ],
            },
            Navigate = (_, _) => Task.CompletedTask,
            Artifacts = Video
                ? new EngineArtifacts
                {
                    StartVideo = _ =>
                    {
                        VideoStarts++;
                        return Task.CompletedTask;
                    },
                    StopVideo = _ => Task.FromResult<IReadOnlyList<VideoSegment>>([]),
                }
                : null,
            Dispose = async _ =>
            {
                Record("dispose");
                if (OnDispose is { } end)
                {
                    await end().ConfigureAwait(false);
                }
            },
        };
    }

    private Observation Observe() =>
        new()
        {
            Route = "/",
            Roots =
            [
                new SemanticNode(
                    new NodeRef("counter", ""),
                    Role: "status",
                    Name: "count",
                    Text: Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                ),
                new SemanticNode(new NodeRef("increment", ""), Role: "button", Name: "Increment"),
            ],
        };

    private void Record(string step)
    {
        lock (_lifecycle)
        {
            _lifecycle.Add(step);
        }
    }
}
