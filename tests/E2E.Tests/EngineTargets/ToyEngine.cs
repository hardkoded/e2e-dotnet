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
/// <c>toyEngine</c> (<c>tests/integration/engine-target.test.ts</c>), with its <c>prepare</c> and <c>finish</c> hooks: <see cref="Lifecycle"/> says
/// the order they and the attempt ran in, <c>init</c> being <see cref="StartAsync"/> and <c>dispose</c> the end of its session.
/// </summary>
internal sealed class ToyEngine(ToyPrepare prepare = ToyPrepare.Ok) : IPreparableEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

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

    /// <summary>What the host handed prepare, finish, and the attempt's start.</summary>
    public EnginePrepareInfo? Prepared { get; private set; }

    public EngineFinishInfo? Finished { get; private set; }

    public EngineStartOptions? Started { get; private set; }

    /// <summary>Runs inside <see cref="StartAsync"/> after it logged <c>init</c>: a wait, or a throw.</summary>
    public Func<EngineStartOptions, CancellationToken, Task>? OnStart { get; init; }

    /// <summary>Runs inside the end of an attempt's session after it logged <c>dispose</c>: a throw. Upstream's <c>onEndAttempt</c>.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>Runs inside prepare after it logged <c>prepare</c>: a wait that may ignore its token.</summary>
    public Func<CancellationToken, Task>? OnPrepare { get; init; }

    /// <summary>Runs inside finish after it logged <c>finish</c>: a throw.</summary>
    public Func<CancellationToken, Task>? OnFinish { get; init; }

    public string Platform => "ios";

    public string Name { get; init; } = "toy-device";

    public string Version => "1.0.0";

    public EngineCapabilities Capabilities { get; init; } = EngineCapabilities.Observation | EngineCapabilities.Actions;

    /// <summary>How many videos were started, on an engine that declares <see cref="EngineCapabilities.Video"/>.</summary>
    public int VideoStarts { get; private set; }

    /// <summary>The line prepare logs; null for none.</summary>
    public string? PrepareLog { get; init; } = "provisioning toy device";

    /// <summary>The most runtimes prepare allows the target to run at once; null when it sets none.</summary>
    public int? Limit { get; init; }

    /// <summary>Resource ids prepare reserves for the engine; empty when it reserves none.</summary>
    public IReadOnlyList<string>? ReservedResources { get; init; }

    public async Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        Record("prepare");
        Prepared = info;
        if (PrepareLog is { } line)
        {
            info.Log(line);
        }

        if (OnPrepare is { } wait)
        {
            await wait(cancellationToken).ConfigureAwait(false);
        }

        if (prepare == ToyPrepare.Fail)
        {
            throw new InvalidOperationException("toolchain missing");
        }

        // What prepare provisioned reaches the worker through the result's env; the run's own variables are never overwritten.
        return new EnginePrepareResult
        {
            Workers = 1,
            Env = new Dictionary<string, string> { ["TOY_POOL"] = "sim-a,sim-b", ["TOY_CACHE"] = "/overwritten" },
            ReservedResources = ReservedResources,
            Limit = Limit,
        };
    }

    public async Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
    {
        Record("finish");
        Finished = info;
        if (prepare == ToyPrepare.HangFinish)
        {
            // Ignores its token on purpose: the host must not wait on it.
            await new TaskCompletionSource().Task.ConfigureAwait(false);
        }

        if (OnFinish is { } fail)
        {
            await fail(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        Record("init");
        Started = options;
        if (OnStart is { } start)
        {
            await start(options, cancellationToken).ConfigureAwait(false);
        }

        return new Session(this);
    }

    private void Record(string step)
    {
        lock (_lifecycle)
        {
            _lifecycle.Add(step);
        }
    }

    private sealed class Session(ToyEngine engine) : IEngineSession
    {
        public string Route => "/";

        public Task StartVideoAsync(CancellationToken cancellationToken)
        {
            engine.VideoStarts++;
            return Task.CompletedTask;
        }

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. E2E.LocatorResolver.Resolve(
                    await ObserveAsync(cancellationToken),
                    expression,
                    expression.IncludeHidden
                ),
            ];

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(
                new Observation
                {
                    Route = "/",
                    Roots =
                    [
                        new SemanticNode(
                            new NodeRef("counter", ""),
                            Role: "status",
                            Name: "count",
                            Text: engine.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        ),
                        new SemanticNode(new NodeRef("increment", ""), Role: "button", Name: "Increment"),
                    ],
                }
            );

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            if (node.Ref.Id != "increment" || action is not LocatorAction.Tap)
            {
                throw new EngineException("NOT_ACTIONABLE", "the toy only taps its button");
            }

            engine.Count++;
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) =>
            throw new EngineException("UNSUPPORTED_CAPABILITY", "the toy has no keyboard");

        public async ValueTask DisposeAsync()
        {
            engine.Record("dispose");
            if (engine.OnDispose is { } end)
            {
                await end().ConfigureAwait(false);
            }
        }
    }
}
