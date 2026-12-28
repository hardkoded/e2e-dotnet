// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.Core;

/// <summary>
/// An in-memory engine for the core tests: a scene of nodes, a saved state of <c>{ "ok": true }</c>, and hooks for the calls a test fails. Upstream's
/// <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>), with the <c>scene</c>, <c>state</c>, <c>onNavigate</c>, and <c>onCapture</c> options and
/// the <c>restoredStates</c>, <c>inits</c>, <c>attemptsStarted</c> and <c>disposes</c> counts the core tests read, and the <c>device</c> and <c>links</c> options:
/// a device engine pins an app and relaunches it, and one with links opens them, as <c>session.openLink</c> does.
/// </summary>
internal sealed class CoreFakeEngine : IEngine<CoreFakeFixtures>, IPreparableEngine, IDisposableEngine
{
    /// <summary>The app's name; unset, its URL, as a web engine names it.</summary>
    public string? AppName { get; init; }

    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => AppName ?? app.Url ?? "test-app";

    private readonly List<EngineStorageData> _restored = [];
    private readonly List<(SemanticNode Node, LocatorAction Action)> _performed = [];
    private readonly bool _fills;
    private readonly bool _counter;
    private int _taps;
    private readonly Dictionary<string, string> _filled = [];
    private int _starts;
    private int _disposes;
    private int _inits;
    private int _finishes;

    private readonly List<string> _openedLinks = [];
    private readonly List<(
        string Method,
        TimeSpan? Timeout,
        bool AbortedAtCall,
        string? Url,
        string? AttemptId
    )> _operations = [];

    public CoreFakeEngine(
        IReadOnlyList<SemanticNode>? scene = null,
        bool state = false,
        bool device = false,
        bool links = false,
        bool video = false,
        IReadOnlyList<string>? videoLinks = null,
        bool fills = false,
        bool locate = false,
        string platform = "fake",
        string version = "1",
        bool logs = false,
        bool errors = false,
        bool trackUrl = false,
        bool counter = false
    )
    {
        Platform = platform;
        Version = version;
        _fills = fills;
        _counter = counter;
        _trackUrl = trackUrl;
        VideoLinks = videoLinks ?? [];
        Scene = scene ?? [new SemanticNode(new NodeRef("submit", ""), Role: "button", Name: "Submit")];
        Capabilities =
            EngineCapabilities.Observation
            | EngineCapabilities.Actions
            | EngineCapabilities.Screenshot
            | (locate ? EngineCapabilities.Location : 0)
            | (state ? EngineCapabilities.State : 0)
            | (device ? EngineCapabilities.PinnedApp : 0)
            | (links ? EngineCapabilities.OpenLink : 0)
            | (video ? EngineCapabilities.Video : 0)
            | (logs ? EngineCapabilities.Logs : 0)
            | (errors ? EngineCapabilities.Errors : 0);
    }

    private readonly bool _trackUrl;

    /// <summary>Runs when a session opens a relative or absolute URL, after its tracked route changes: a throw fails the open. Upstream's fake <c>onNavigate</c> when it also emits.</summary>
    public Func<int, string, Task>? OnOpenUrl { get; init; }

    /// <summary>Links <c>StopVideoAsync</c> reports before its file, as <c>video/mp4</c> segments starting with it. Upstream's <c>videoLinks</c>.</summary>
    public IReadOnlyList<string> VideoLinks { get; }

    /// <summary>Runs when an attempt starts, before it is handed out. Upstream's <c>onStartAttempt</c>.</summary>
    public Func<Task>? OnStartAttempt { get; init; }

    /// <summary>Runs when an attempt starts, with its index, before it is handed out. Upstream's <c>onStartAttempt(context, index)</c>.</summary>
    public Func<int, Task>? OnStartAttemptAt { get; init; }

    /// <summary>Runs when a session opens, with its index, after it is counted: a throw fails the open and closes the session, as upstream's <c>onOpen(options, index)</c> does.</summary>
    public Func<int, Task>? OnOpenAt { get; init; }

    /// <summary>Runs while a session's engine members are built (<see cref="IEngineFixtureHost.CreateFixtures"/>), with its index: a throw fails the open. Upstream's <c>extend</c> hook, which gets the handle.</summary>
    public Action<int>? OnFixturesAt { get; init; }

    /// <summary>What the engine did, in order: <c>init</c>, <c>startAttempt:N</c>, <c>endAttempt:N</c>, <c>dispose</c>. Upstream's <c>events</c>.</summary>
    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    private readonly List<string> _events = [];

    private void Event(string name)
    {
        lock (_events)
        {
            _events.Add(name);
        }
    }

    /// <summary>What the engine counted. Upstream's <c>stats()</c>: <c>inits</c> and <c>disposes</c> are the engine's prepare and finish, <c>attemptsStarted</c> and <c>attemptsEnded</c> are its sessions' start and dispose.</summary>
    public (int Inits, int AttemptsStarted, int AttemptsEnded, int Disposes) Stats() =>
        (Volatile.Read(ref _inits), Starts, Disposes, Volatile.Read(ref _finishes));

    private readonly List<(string? TargetName, string? HostId)> _initInfos = [];
    private readonly List<string?> _hostIds = [];

    /// <summary>The target and host id each session's start was given, in order. Upstream's <c>inits</c>.</summary>
    public IReadOnlyList<(string? TargetName, string? HostId)> InitInfos
    {
        get
        {
            lock (_initInfos)
            {
                return [.. _initInfos];
            }
        }
    }

    /// <summary>The host id of each prepare, start, and finish the engine saw, in order.</summary>
    public IReadOnlyList<string?> HostIds
    {
        get
        {
            lock (_hostIds)
            {
                return [.. _hostIds];
            }
        }
    }

    private void SawHost(string? hostId)
    {
        lock (_hostIds)
        {
            _hostIds.Add(hostId);
        }
    }

    public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        SawHost(info.HostId);
        OnPrepare?.Invoke(info);
        Event("init");
        Interlocked.Increment(ref _inits);
        return Task.FromResult(OnPrepareResult?.Invoke(info) ?? new EnginePrepareResult());
    }

    private int _workerDisposes;

    /// <summary>How many times a host shut the engine's worker down. Upstream's <c>disposes</c> of a worker scope.</summary>
    public int WorkerDisposes => Volatile.Read(ref _workerDisposes);

    public async Task DisposeAsync(EngineDisposeContext context, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _workerDisposes);
        if (OnDispose is { } onDispose)
        {
            await onDispose().ConfigureAwait(false);
        }
    }

    /// <summary>Runs when the worker shuts down, after it is counted; throw to fail it. Upstream's <c>onDispose</c>.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>Runs when a session closes, after it is counted, with its index; throw to fail it. Upstream's <c>onClose(index)</c>.</summary>
    public Func<int, Task>? OnClose { get; init; }

    /// <summary>Runs when a context's members are built, with the index of its session; throw to fail the context. Upstream's <c>extend</c> hook, which gets the handle.</summary>
    public Action<int>? OnExtend { get; init; }

    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
    {
        SawHost(info.HostId);
        Event("dispose");
        Interlocked.Increment(ref _finishes);
        return Task.CompletedTask;
    }

    /// <summary>The links the sessions opened through <c>OpenLinkAsync</c>, in order.</summary>
    public IReadOnlyList<string> OpenedLinks
    {
        get
        {
            lock (_openedLinks)
            {
                return [.. _openedLinks];
            }
        }
    }

    /// <summary>The engine calls that carry an operation, in order, with the timeout each was given. Upstream's <c>operations</c> (<c>timeoutMs</c>, <c>abortedAtCall</c>, <c>attemptId</c>); <c>Url</c> is the argument of <c>session.open</c>.</summary>
    public IReadOnlyList<(
        string Method,
        TimeSpan? Timeout,
        bool AbortedAtCall,
        string? Url,
        string? AttemptId
    )> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    /// <summary>Throws when a session opens this URL's path; the message is the engine's own.</summary>
    public Func<string, Exception?>? OnNavigate { get; init; }

    /// <summary>Runs when a session opens a URL, with the index of the session: upstream's <c>onNavigate(url, index)</c>, where a test reports what the app logs.</summary>
    public Action<string, int>? OnNavigateAt { get; init; }

    /// <summary>A navigation that returns its own task: one that never completes is a call a close has to cut.</summary>
    public Func<string, Task?>? OnNavigateTask { get; init; }

    /// <summary>
    /// Answers a session's <c>locate</c> in place of the scene, with the budget the call was handed and its operation: upstream's <c>locate</c> option of
    /// <c>createFakeEngine</c>. The engine then declares the location capability, and records each call as <c>locate</c> in <see cref="Operations"/>.
    /// </summary>
    public Func<LocatorExpression, OperationContext, Task<IReadOnlyList<SemanticNode>>>? OnLocate { get; init; }

    /// <summary>Runs before a session answers an observation. Upstream's <c>observe</c> option of <c>createFakeEngine</c>.</summary>
    public Func<Task>? OnObserve { get; init; }

    /// <summary>Throws when a session captures its state.</summary>
    public Func<Exception?>? OnCapture { get; init; }

    /// <summary>A capture that takes a while: upstream's <c>onCapture</c> returning a promise.</summary>
    public Func<Task>? OnCaptureTask { get; init; }

    /// <summary>The expiry a capture reports, as an engine's stored state carries one.</summary>
    public string? StateExpiresAt { get; init; }

    public IReadOnlyList<SemanticNode> Scene { get; }

    // With <c>fills</c>, a field shows what was filled into it, as upstream's scripted scene does.
    private IReadOnlyList<SemanticNode> Observed()
    {
        lock (_performed)
        {
            var shown = Scene.Select(node =>
                _filled.TryGetValue(node.Ref.Id, out var value)
                    ? new SemanticNode(
                        new NodeRef(node.Ref.Id, ""),
                        Role: node.Role,
                        Name: node.Name,
                        Text: node.Text,
                        Value: value
                    )
                    : node
            );
            var taps = Volatile.Read(ref _taps);
            return _counter
                ?
                [
                    .. shown,
                    new SemanticNode(new NodeRef("count", ""), Role: "status", Name: "Count", Text: taps.ToString()),
                ]
                : [.. shown];
        }
    }

    public int Starts => Volatile.Read(ref _starts);

    public int Disposes => Volatile.Read(ref _disposes);

    public IReadOnlyList<EngineStorageData> RestoredStates => _restored;

    public IReadOnlyList<(SemanticNode Node, LocatorAction Action)> Performed => _performed;

    public string Name => "fake";

    public string Platform { get; }

    public string? FixtureName => "gadget";

    /// <summary>The engine's version. Upstream's <c>version</c> option of <c>createFakeEngine</c>.</summary>
    public string Version { get; }

    public EngineCapabilities Capabilities { get; }

    /// <summary>Contributes the <c>gadget</c> fixture. Upstream's <c>fixtures: true</c>.</summary>
    public CoreFakeFixtures CreateFixtures(IEngineSession session, Context context)
    {
        if (OnExtend is { } onExtend && EngineSession.Unwrap(session) is Session own)
        {
            onExtend(own.Index);
        }

        return new("gadget on " + Platform);
    }

    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        var index = Interlocked.Increment(ref _starts) - 1;
        Event($"startAttempt:{index}");
        lock (_initInfos)
        {
            _initInfos.Add((options.TargetName, options.HostId));
        }

        SawHost(options.HostId);
        lock (_startOptions)
        {
            _startOptions.Add(options);
        }

        OnStart?.Invoke(options);

        if (StartupLogLine is { } line)
        {
            options.AppLog?.Invoke(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, line));
        }

        if (OnStartAttempt is { } onStart)
        {
            await onStart().ConfigureAwait(false);
        }

        if (OnStartAttemptAt is { } onStartAt)
        {
            await onStartAt(index).ConfigureAwait(false);
        }

        var session = new Session(this, options.ArtifactsDir) { Index = index };
        if (OnOpenAt is { } onOpen)
        {
            try
            {
                await onOpen(index).ConfigureAwait(false);
            }
            catch
            {
                await session.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        return session;
    }

    private readonly List<EngineStartOptions> _startOptions = [];

    /// <summary>Told to a session's app log while it starts, before any step: what an app prints as it boots.</summary>
    public string? StartupLogLine { get; init; }

    /// <summary>Runs when a session starts, with what its start was given: where a test tells a notice through <see cref="EngineStartOptions.OnEvent"/>. Upstream's <c>onStart(options)</c>.</summary>
    public Action<EngineStartOptions>? OnStart { get; init; }

    /// <summary>Reports one event to the session started <paramref name="index"/>th, through the <c>OnEvent</c> it opened with. Upstream's <c>fake.emit(index, event)</c>.</summary>
    public void Emit(int index, EngineEvent engineEvent)
    {
        lock (_startOptions)
        {
            _startOptions[index].OnEvent!(engineEvent);
        }
    }

    /// <summary>Runs when the engine prepares, with what its prepare was given: where a test tells a notice through <see cref="EnginePrepareInfo.Log"/>, as upstream's <c>onStart(options)</c> does with <c>options.onEvent</c>.</summary>
    public Action<EnginePrepareInfo>? OnPrepare { get; init; }

    /// <summary>What prepare returns: upstream tests override <c>provision</c> per call instead; the port's fake hook returns it here.</summary>
    public Func<EnginePrepareInfo, EnginePrepareResult>? OnPrepareResult { get; init; }

    /// <summary>Reports one line of what the app did, to the session started <paramref name="index"/>th. Upstream's <c>fake.emit(index, event)</c> for <c>console</c>, <c>pageError</c>, <c>network</c>, <c>system</c>.</summary>
    public void Emit(int index, AppLogEntry entry)
    {
        lock (_startOptions)
        {
            _startOptions[index].AppLog!(entry);
        }
    }

    /// <summary>Reports where the app went, to the session started <paramref name="index"/>th. Upstream's <c>fake.emit(index, { type: 'navigation', line })</c>.</summary>
    public void Navigate(int index, string line)
    {
        lock (_startOptions)
        {
            _startOptions[index].Navigation!(line);
        }
    }

    private void Record(string method, OperationContext context, TimeSpan? timeout = null, string? url = null)
    {
        lock (_operations)
        {
            _operations.Add(
                (method, timeout ?? context.Timeout, context.Signal.IsCancellationRequested, url, context.AttemptId)
            );
        }
    }

    /// <summary>The contributed <c>gadget</c> fixture of the session started last (upstream's <c>session.fixtures.gadget</c>, with <c>fixtures: true</c>).</summary>
    public CoreGadget? Gadget { get; private set; }

    private sealed class Session(CoreFakeEngine owner, string? artifactsDir) : IEngineSession, IEngineFixtureHost
    {
        public int Index { get; init; }

        void IEngineFixtureHost.CreateFixtures(EngineFixtureContext context)
        {
            owner.Gadget = new CoreGadget(context);
            owner.OnFixturesAt?.Invoke(Index);
        }

        public string Route => _route;

        private string _route = "/";

        private string? _location;

        public Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken)
        {
            owner.Record("session.open", context, url: url);
            return OpenAsync(url, cancellationToken);
        }

        public Task RestartAsync(OperationContext context, CancellationToken cancellationToken)
        {
            owner.Record("session.restart", context);
            return Task.CompletedTask;
        }

        public async Task OpenAsync(string url, CancellationToken cancellationToken)
        {
            owner.OnNavigateAt?.Invoke(url, Index);
            if (owner.OnNavigate?.Invoke(url) is { } failure)
            {
                throw failure;
            }

            if (owner.OnNavigateTask?.Invoke(url) is { } task)
            {
                await task.ConfigureAwait(false);
            }

            if (owner._trackUrl)
            {
                var absolute = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null;
                _route = absolute?.PathAndQuery ?? url;
                _location = absolute?.ToString() ?? url;
            }

            if (owner.OnOpenUrl is { } onOpenUrl)
            {
                await onOpenUrl(Index, url).ConfigureAwait(false);
            }
        }

        public Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken)
        {
            owner.Record("session.openLink", context);
            lock (owner._openedLinks)
            {
                owner._openedLinks.Add(url);
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            owner.Record("locate", context, timeout);
            return owner.OnLocate is { } onLocate
                ? onLocate(expression, context with { Signal = cancellationToken })
                : LocateAsync(expression, timeout, cancellationToken);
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

        public async Task<Observation> ObserveAsync(CancellationToken cancellationToken)
        {
            if (owner.OnObserve is { } observe)
            {
                await observe().ConfigureAwait(false);
            }

            return new Observation
            {
                Route = Route,
                Location = _location,
                Roots = [.. (owner.Observed()).Select(n => n)],
            };
        }

        public Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken)
        {
            owner.Record("observe", context);
            return ObserveAsync(cancellationToken);
        }

        public Task<Observation> ObserveAsync(
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            owner.Record("observe", context, timeout);
            return ObserveAsync(cancellationToken);
        }

        public Task<Observation> ObserveAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            owner.Record("observe", context, timeout);
            return ObserveAsync(cancellationToken);
        }

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            lock (owner._performed)
            {
                owner._performed.Add((node, action));
                if (owner._fills && action is LocatorAction.Fill fill)
                {
                    owner._filled[node.Ref.Id] = fill.Value;
                }

                if (owner._counter && action is LocatorAction.Tap)
                {
                    Interlocked.Increment(ref owner._taps);
                }
            }

            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken)
        {
            var absolute = Path.Combine(artifactsDir!, "screenshots", "fake.png");
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.WriteAllBytes(absolute, [0x89, 0x50, 0x4E, 0x47]);
            return Task.FromResult("screenshots/fake.png");
        }

        public async Task<EngineStorageData> CaptureStateAsync(CancellationToken cancellationToken)
        {
            if (owner.OnCaptureTask is { } capture)
            {
                await capture().ConfigureAwait(false);
            }

            return owner.OnCapture?.Invoke() is { } failure
                ? throw failure
                : new EngineStorageData(
                    Blob.FromBytes(Encoding.UTF8.GetBytes("""{"ok":true}""")),
                    owner.StateExpiresAt
                );
        }

        public Task RestoreStateAsync(EngineStorageData state, CancellationToken cancellationToken)
        {
            lock (owner._restored)
            {
                owner._restored.Add(state);
            }

            return Task.CompletedTask;
        }

        private string? _videoStartedAt;

        public Task StartVideoAsync(CancellationToken cancellationToken)
        {
            _videoStartedAt = DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        }

        // Writes one small video/fake.webm into the attempt directory and reports it, after the links.
        public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken)
        {
            if (artifactsDir is null || _videoStartedAt is not { } startedAt)
            {
                return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
            }

            Directory.CreateDirectory(Path.Combine(artifactsDir, "engine", "video"));
            File.WriteAllBytes(Path.Combine(artifactsDir, "engine", "video", "fake.webm"), [0x1A, 0x45, 0xDF, 0xA3]);
            _videoStartedAt = null;
            return Task.FromResult<IReadOnlyList<VideoSegment>>([
                .. owner.VideoLinks.Select(url =>
                    (VideoSegment)
                        new VideoLink
                        {
                            Url = url,
                            MediaType = "video/mp4",
                            StartedAt = startedAt,
                        }
                ),
                new VideoFile
                {
                    Data = Blob.OpenAsBlob(Path.Combine(artifactsDir, "engine", "video", "fake.webm"), "video/webm"),
                    StartedAt = startedAt,
                },
            ]);
        }

        public async ValueTask DisposeAsync()
        {
            owner.Event($"endAttempt:{Index}");
            Interlocked.Increment(ref owner._disposes);
            if (owner.OnClose is { } onClose)
            {
                await onClose(Index).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// The contributed fixture of upstream's fake engine (<c>fixtures: true</c>): <c>hang</c> is a recorded <c>resource</c> step of the session, which fails
/// once its <c>timeout</c> passes, as upstream's does through the step's own timeout.
/// </summary>
internal sealed class CoreGadget(EngineFixtureContext context)
{
    /// <summary>Upstream's <c>gadget.poke</c>: a <c>resource</c> step that answers <c>poked {what}</c>.</summary>
    public Task<string> PokeAsync(string what) =>
        context.RunOperationAsync(StepKind.Resource, "gadget.poke", what, () => Task.FromResult($"poked {what}"));

    public Task HangAsync(TimeSpan timeout) =>
        context.RunOperationAsync<bool>(StepKind.Resource, "gadget.hang", "", async () =>
        {
            await Task.Delay(timeout).ConfigureAwait(false);
            throw new TestException("STEP_TIMEOUT", $"gadget.hang timed out after {(int)timeout.TotalMilliseconds}ms");
        });
}

/// <summary>What the fake engine contributes to a session: upstream's <c>gadget</c> fixture.</summary>
internal sealed record CoreFakeFixtures(string Gadget);
