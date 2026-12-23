// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.OpenSession;

/// <summary>
/// An in-memory engine for the host tests: one button, one screenshot, a PNG blob, and hooks for the calls a test holds or
/// fails. Upstream's <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>), which counts <c>inits</c>, <c>attemptsStarted</c>,
/// <c>attemptsEnded</c> and <c>disposes</c>: the port's engine has one start and one dispose for each session, so <see cref="Starts"/> and
/// <see cref="Disposes"/> are the counts.
/// </summary>
internal sealed class HostFakeEngine : IEngine<Gadget>, IPreparableEngine, IDisposableEngine
{
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

    private int _starts;
    private int _disposes;
    private int _workerDisposes;
    private readonly List<string> _calls = [];
    private readonly List<RecordedOperation> _operations = [];

    /// <summary>Runs inside every action; a wait on the token cancels with the session.</summary>
    public Func<LocatorAction, CancellationToken, Task>? OnPerform { get; init; }

    /// <summary>Runs when a session is disposed (upstream's <c>onEndAttempt</c>): a throw is a cleanup failure.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>Runs when the host prepares the engine, as it opens (upstream's <c>onInit</c>, a worker's init): a throw fails the opening.</summary>
    public Func<EnginePrepareInfo, Task>? OnPrepare { get; init; }

    /// <summary>Runs when the host finishes the engine, as it closes (upstream's <c>finish</c> on the engine handle): a throw is a close failure.</summary>
    public Func<EngineFinishInfo, Task>? OnFinish { get; init; }

    /// <summary>
    /// Runs when a session starts, with the options its start was given, whose <c>ResolveSecret</c> resolves a secret of <see cref="Secrets"/>
    /// (upstream's <c>onStartAttempt</c>, whose context has <c>resolveSecret</c>): a throw fails the session's opening.
    /// </summary>
    public Func<EngineStartOptions, Task>? OnStartAttempt { get; init; }

    /// <summary>The secrets the engine's options hold (upstream's <c>createFakeEngine({ secrets })</c>).</summary>
    public IReadOnlyList<Secret> Secrets { get; init; } = [];

    /// <summary>The calls the contributed <c>gadget</c> fixture ran (upstream's <c>fixtureCalls</c>): <c>slow</c> and <c>poke:&lt;what&gt;</c>.</summary>
    public IReadOnlyList<string> FixtureCalls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>
    /// The operation each engine call carried (upstream's <c>operations</c>, recorded by <c>record(method, operation)</c>). The port records the
    /// calls that take an <see cref="OperationContext"/> on this engine's session: <c>open</c>.
    /// </summary>
    public IReadOnlyList<RecordedOperation> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    /// <summary>The contributed <c>gadget</c> fixture of the last session started (upstream's <c>session.fixtures.gadget</c>).</summary>
    public Gadget? Gadget { get; private set; }

    /// <summary>Whether the engine records video: <c>video/fake.webm</c> is written when the recording stops. Upstream's <c>createFakeEngine({ video: true })</c>.</summary>
    public bool Video { get; init; }

    public int Starts => Volatile.Read(ref _starts);

    public int Disposes => Volatile.Read(ref _disposes);

    /// <summary>How many times the host shut the engine's worker down (upstream's <c>disposes</c>).</summary>
    public int WorkerDisposes => Volatile.Read(ref _workerDisposes);

    /// <summary>What the last start was given.</summary>
    public EngineStartOptions? Started { get; private set; }

    /// <summary>What a session on this engine contributes (upstream's <c>fixtures: true</c>): the <c>gadget</c> its engine session built from the attempt's context.</summary>
    public Gadget CreateFixtures(IEngineSession session, Context context) =>
        ((Session)session).Gadget
        ?? throw new InvalidOperationException("the engine session was given no fixture context");

    public string Platform => "web";

    public string? FixtureName => "gadget";

    public string Version => "1";

    public EngineCapabilities Capabilities =>
        Video
            ? EngineCapabilities.Observation
                | EngineCapabilities.Actions
                | EngineCapabilities.Screenshot
                | EngineCapabilities.Video
            : EngineCapabilities.Observation | EngineCapabilities.Actions | EngineCapabilities.Screenshot;

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _starts);
        Started = options;
        if (OnStartAttempt is { } start)
        {
            await start(options).ConfigureAwait(false);
        }

        return new Session(this, options.ArtifactsDir);
    }

    public async Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        if (OnPrepare is { } prepare)
        {
            await prepare(info).ConfigureAwait(false);
        }

        return new EnginePrepareResult();
    }

    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken) =>
        OnFinish?.Invoke(info) ?? Task.CompletedTask;

    public Task DisposeAsync(EngineDisposeContext context, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _workerDisposes);
        return Task.CompletedTask;
    }

    private sealed class Session(HostFakeEngine owner, string? artifactsDir) : IEngineSession, IEngineFixtureHost
    {
        public Gadget? Gadget { get; private set; }

        void IEngineFixtureHost.CreateFixtures(EngineFixtureContext context) =>
            owner.Gadget = Gadget = new Gadget(context, call =>
            {
                lock (owner._calls)
                {
                    owner._calls.Add(call);
                }
            });

        public string Route => "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken)
        {
            lock (owner._operations)
            {
                owner._operations.Add(
                    new RecordedOperation(
                        "open",
                        context.RunId,
                        context.AttemptId,
                        context.Timeout,
                        cancellationToken.IsCancellationRequested
                    )
                );
            }

            return Task.CompletedTask;
        }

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
                    Roots = [new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit")],
                }
            );

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
            owner.OnPerform?.Invoke(action, cancellationToken) ?? Task.CompletedTask;

        public Task StartVideoAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(Path.Combine(artifactsDir!, "engine", "video"));
            File.WriteAllText(Path.Combine(artifactsDir!, "engine", "video", "fake.webm"), "fake-vid");
            IReadOnlyList<VideoSegment> segments =
            [
                new VideoFile
                {
                    Data = Blob.OpenAsBlob(Path.Combine(artifactsDir!, "engine", "video", "fake.webm"), "video/webm"),
                    StartedAt = "2026-09-28T10:00:00.000Z",
                },
            ];
            return Task.FromResult(segments);
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Blob?> ScreenshotBlobAsync(
            EngineScreenshotOptions? options,
            OperationContext context,
            CancellationToken cancellationToken
        ) => Task.FromResult<Blob?>(Blob.FromBytes([0x89, 0x50, 0x4E, 0x47], "image/png"));

        public async ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref owner._disposes);
            if (owner.OnDispose is { } fail)
            {
                await fail().ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Upstream's <c>RecordedOperation</c>: what one engine call was given (<c>timeoutMs</c> is <see cref="Timeout"/>, <c>abortedAtCall</c> is <see cref="AbortedAtCall"/>).</summary>
internal sealed record RecordedOperation(
    string Method,
    string RunId,
    string AttemptId,
    TimeSpan? Timeout,
    bool AbortedAtCall
);

/// <summary>
/// The contributed fixture of upstream's fake engine (<c>fixtures: true</c>): <c>poke</c>, <c>slow</c>, and <c>hang</c>, each a recorded
/// <c>resource</c> step of the session through the <see cref="EngineFixtureContext"/> the engine's session was given, as <c>Device</c> records its.
/// </summary>
internal sealed class Gadget(EngineFixtureContext context, Action<string> record)
{
    public Task<string> PokeAsync(string what) => context.RunOperationAsync(StepKind.Resource, "gadget.poke", "", () =>
        {
            record("poke:" + what);
            return Task.FromResult("poked " + what);
        });

    public Task<string> SlowAsync(TimeSpan? delay = null) =>
        context.RunOperationAsync(StepKind.Resource, "gadget.slow", "", async () =>
        {
            record("slow");
            await Task.Delay(delay ?? TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
            return "done";
        });

    public Task HangAsync() =>
        context.RunOperationAsync(
            StepKind.Resource,
            "gadget.hang",
            "",
            async () =>
            {
                await new TaskCompletionSource().Task.ConfigureAwait(false);
                return true;
            },
            timeout: EngineStepBudget.None
        );
}
