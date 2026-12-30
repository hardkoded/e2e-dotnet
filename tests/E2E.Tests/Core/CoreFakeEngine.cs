// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.Core;

/// <summary>
/// An in-memory engine for the core tests: a scene of nodes, a saved state of <c>{ "ok": true }</c>, and hooks for the calls a test fails. Upstream's
/// <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>), with the <c>scene</c>, <c>state</c>, <c>onStart</c>, <c>onPrepareDispose</c>,
/// <c>onNavigate</c>, <c>onCapture</c>, and <c>gadget</c> options, the <c>restoredStates</c> and <c>stats()</c> the core tests read, and the
/// <c>device</c> and <c>links</c> options: a device engine pins an app and relaunches it, and one with links opens them.
/// <see cref="Engine"/> is the engine a test hands to core, and each handle it opens declares what the fake was asked for.
/// </summary>
internal sealed class CoreFakeEngine
{
    /// <summary>The app's name; unset, its URL, as a web engine names it.</summary>
    public string? AppName { get; init; }

    /// <summary>The engine under test: one object for the fake's life, as core keys what it prepared and started on the engine.</summary>
    public Engine<object> Engine =>
        field ??= new Engine<object>
        {
            Name = Name,
            Version = Version,
            Platform = Platform,
            AppIdentity = (app, _) => AppName ?? app.Url ?? "test-app",
            Prepare = PrepareAsync,
            Start = StartAsync,
        };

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
        _locates = locate;
        _state = state;
        _device = device;
        _links = links;
        _video = video;
        _logs = logs;
        _errors = errors;
    }

    private readonly bool _locates;
    private readonly bool _state;
    private readonly bool _device;
    private readonly bool _links;
    private readonly bool _video;
    private readonly bool _logs;
    private readonly bool _errors;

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

    /// <summary>Runs while a handle's members are built (<see cref="EngineSessionHandle.Extend"/>), with its index: a throw fails the open. Upstream's <c>extend</c> hook, which gets the handle.</summary>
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

    private async Task<EngineWorker> StartAsync(EngineStartOptions<object> options)
    {
        if (OnEngineStart is { } onStart)
        {
            await onStart().ConfigureAwait(false);
        }

        return new EngineWorker { Open = OpenAsync, Dispose = DisposeWorkerAsync };
    }

    /// <summary>Runs when the engine starts a worker: a throw fails the launch. Upstream's <c>onStart</c>.</summary>
    public Func<Task>? OnEngineStart { get; init; }

    /// <summary>Runs when what prepare provisioned is released, after it is counted: a throw fails the release. Upstream's <c>onPrepareDispose</c>.</summary>
    public Func<Task>? OnPrepareDispose { get; init; }

    private Task<EnginePrepareResult<object>> PrepareAsync(EnginePrepareOptions options)
    {
        OnPrepare?.Invoke(options);
        Event("init");
        Interlocked.Increment(ref _inits);
        var result = OnPrepareResult?.Invoke(options) ?? new EnginePrepareResult<object>();
        return Task.FromResult(result with { Dispose = FinishAsync });
    }

    private async Task FinishAsync(EngineDisposeOptions options)
    {
        Event("dispose");
        Interlocked.Increment(ref _finishes);
        if (OnPrepareDispose is { } onPrepareDispose)
        {
            await onPrepareDispose().ConfigureAwait(false);
        }
    }

    private int _workerDisposes;

    /// <summary>How many times a host shut the engine's worker down. Upstream's <c>disposes</c> of a worker scope.</summary>
    public int WorkerDisposes => Volatile.Read(ref _workerDisposes);

    private async Task DisposeWorkerAsync(EngineDisposeOptions options)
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
    public Func<LocatorExpression, EngineCall, Task<IReadOnlyList<SemanticNode>>>? OnLocate { get; init; }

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

    /// <summary>The engine's version. Upstream's <c>version</c> option of <c>createFakeEngine</c>.</summary>
    public string Version { get; }

    private async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions options)
    {
        var index = Interlocked.Increment(ref _starts) - 1;
        Event($"startAttempt:{index}");
        lock (_openOptions)
        {
            _openOptions.Add(options);
        }

        OnStart?.Invoke(options);

        if (StartupLogLine is { } line)
        {
            options.OnEvent?.Invoke(new EngineEvent.Console(AppLogLevel.Info, line));
        }

        if (OnStartAttempt is { } onStart)
        {
            await onStart().ConfigureAwait(false);
        }

        if (OnStartAttemptAt is { } onStartAt)
        {
            await onStartAt(index).ConfigureAwait(false);
        }

        var session = new Session(this, index, options.AttemptId);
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

        return session.Handle();
    }

    private readonly List<EngineOpenOptions> _openOptions = [];

    /// <summary>Told to a session's app log while it starts, before any step: what an app prints as it boots.</summary>
    public string? StartupLogLine { get; init; }

    /// <summary>Runs when a session starts, with what its open was given: where a test tells a notice through <see cref="EngineOpenOptions.OnEvent"/>. Upstream's <c>onOpen(options)</c>.</summary>
    public Action<EngineOpenOptions>? OnStart { get; init; }

    /// <summary>Reports one event to the session started <paramref name="index"/>th, through the <c>OnEvent</c> it opened with. Upstream's <c>fake.emit(index, event)</c>.</summary>
    public void Emit(int index, EngineEvent engineEvent)
    {
        lock (_openOptions)
        {
            _openOptions[index].OnEvent!(engineEvent);
        }
    }

    /// <summary>Reports one line of what the app did, to the session started <paramref name="index"/>th. Upstream's <c>fake.emit(index, event)</c> for <c>console</c>, <c>pageError</c>, <c>network</c>, <c>system</c>.</summary>
    public void Emit(int index, AppLogEntry entry) =>
        Emit(
            index,
            entry.Source switch
            {
                AppLogSource.Console => new EngineEvent.Console(entry.Level, entry.Text),
                AppLogSource.Error => new EngineEvent.PageError(entry.Text, entry.Error),
                _ => throw new NotSupportedException($"the fake reports no {entry.Source} line"),
            }
        );

    /// <summary>Runs when the engine prepares, with what its prepare was given: where a test tells a notice through <see cref="EnginePrepareOptions.OnEvent"/>.</summary>
    public Action<EnginePrepareOptions>? OnPrepare { get; init; }

    /// <summary>What prepare returns beside its <c>Dispose</c>: upstream tests override <c>provision</c> per call instead.</summary>
    public Func<EnginePrepareOptions, EnginePrepareResult<object>>? OnPrepareResult { get; init; }

    private void Record(string method, EngineCall call, string? attemptId, string? url = null)
    {
        lock (_operations)
        {
            _operations.Add((method, call.Timeout, call.Signal.IsCancellationRequested, url, attemptId));
        }
    }

    /// <summary>The <c>gadget</c> fixture of an attempt, read off its context's members (upstream's <c>fixtures: true</c>), for a run's in-memory fixtures.</summary>
    public static IReadOnlyDictionary<string, object?> Fixtures(Context? context) =>
        new Dictionary<string, object?> { ["gadget"] = context?.Members<CoreFakeFixtures>().Gadget };

    private sealed class Session(CoreFakeEngine owner, int index, string? attemptId)
    {
        private readonly NodeTable _nodes = new();
        private string _route = "/";
        private string? _location;
        private string? _videoStartedAt;

        /// <summary>The handle core drives: each member it declares is one capability the fake was asked for.</summary>
        public EngineSessionHandle Handle() =>
            new()
            {
                Observe = async (_, call) =>
                {
                    owner.Record("observe", call, attemptId);
                    var snapshot = EngineHandleWrap.SnapshotOf(await ObserveAsync().ConfigureAwait(false));
                    _nodes.Remember(snapshot);
                    return snapshot;
                },
                Locate = LocateAsync,
                Perform = PerformAsync,
                Actions = new EngineActions
                {
                    Kinds =
                    [
                        .. EngineActionKinds.Locator.Where(kind =>
                            kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                        ),
                    ],
                },
                Logs = owner._logs ? true : null,
                Errors = owner._errors ? true : null,
                // A device engine opens no URL: it launches and restarts its app, and opens links when it was asked to.
                Navigate = owner._device
                    ? owner._links
                        ? OpenLinkAsync
                        : null
                    : OpenAsync,
                OpenApp = owner._device ? (_, call) => RestartAsync(call) : null,
                Restart = owner._device ? RestartAsync : null,
                Reset = owner._device ? _ => Task.CompletedTask : null,
                Storage = owner._state ? new EngineStorage { Get = CaptureStateAsync, Set = RestoreStateAsync } : null,
                Artifacts = new EngineArtifacts
                {
                    Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([0x89, 0x50, 0x4E, 0x47], "image/png")),
                    StartVideo = owner._video ? StartVideoAsync : null,
                    StopVideo = owner._video ? StopVideoAsync : null,
                },
                // Upstream's `gadget: true`: the context's members, built over the step factory of the attempt that reads them.
                Extend = (step, _) =>
                {
                    owner.OnExtend?.Invoke(index);
                    var gadget = new CoreGadget(step, owner.Platform);
                    owner.OnFixturesAt?.Invoke(index);
                    return new EngineExtension { Context = new CoreFakeFixtures(gadget) };
                },
                Dispose = _ => DisposeAsync(),
            };

        private async Task OpenAsync(EngineNavigateOptions options, EngineCall call)
        {
            Internal.Options.RejectUnknownOptions("screen.navigate", options.Options);
            var url = options.Url;
            owner.Record("session.open", call, attemptId, url);
            owner.OnNavigateAt?.Invoke(url, index);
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
                await onOpenUrl(index, url).ConfigureAwait(false);
            }
        }

        private Task RestartAsync(EngineCall call)
        {
            owner.Record("session.restart", call, attemptId);
            return Task.CompletedTask;
        }

        private Task OpenLinkAsync(EngineNavigateOptions options, EngineCall call)
        {
            owner.Record("session.openLink", call, attemptId);
            lock (owner._openedLinks)
            {
                owner._openedLinks.Add(options.Url);
            }

            return Task.CompletedTask;
        }

        private async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, EngineCall call)
        {
            owner.Record("locate", call, attemptId);
            var found = owner.OnLocate is { } onLocate
                ? await onLocate(expression, call).ConfigureAwait(false)
                :
                [
                    .. E2E.LocatorResolver.Resolve(
                        await ObserveAsync().ConfigureAwait(false),
                        expression,
                        expression.IncludeHidden
                    ),
                ];
            _nodes.RememberLocated(found);
            return found;
        }

        private async Task<Observation> ObserveAsync()
        {
            if (owner.OnObserve is { } observe)
            {
                await observe().ConfigureAwait(false);
            }

            return new Observation
            {
                Route = _route,
                Location = _location,
                Roots = owner.Observed(),
            };
        }

        private Task PerformAsync(NodeRef reference, LocatorAction action, EngineCall call)
        {
            var node = _nodes.Find(reference)
                ?? throw new EngineException("NODE_STALE", $"ref {reference.Id} names no node", retryable: true);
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

        private async Task<EngineStorageData> CaptureStateAsync(EngineCall call)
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

        private Task RestoreStateAsync(EngineStorageData state, EngineCall call)
        {
            lock (owner._restored)
            {
                owner._restored.Add(state);
            }

            return Task.CompletedTask;
        }

        private Task StartVideoAsync(EngineCall call)
        {
            _videoStartedAt = DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        }

        // Reports one small video/webm file, after the links.
        private Task<IReadOnlyList<VideoSegment>> StopVideoAsync(EngineCall call)
        {
            if (_videoStartedAt is not { } startedAt)
            {
                return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
            }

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
                new VideoFile { Data = Blob.FromBytes([0x1A, 0x45, 0xDF, 0xA3], "video/webm"), StartedAt = startedAt },
            ]);
        }

        public async Task DisposeAsync()
        {
            owner.Event($"endAttempt:{index}");
            Interlocked.Increment(ref owner._disposes);
            if (owner.OnClose is { } onClose)
            {
                await onClose(index).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>
/// The contributed fixture of upstream's fake engine (<c>gadget: true</c>): <c>hang</c> is a recorded step of the session, which fails once its
/// <c>timeout</c> passes, as upstream's does through the step's own timeout.
/// </summary>
internal sealed class CoreGadget(EngineStepFactory step, string platform)
{
    /// <summary>Upstream's <c>gadget.describe</c>.</summary>
    public string Describe() => "gadget on " + platform;

    /// <summary>Upstream's <c>gadget.poke</c>: a step that answers <c>poked {what}</c>.</summary>
    public Task<string> PokeAsync(string what) =>
        step.Step<string, string>(
            new EngineStepOptions { Name = "gadget.poke", Label = args => (string)args[0]! },
            (_, poked) => Task.FromResult($"poked {poked}")
        )(what);

    public Task HangAsync(TimeSpan timeout) =>
        step.Step<TimeSpan, bool>(
            new EngineStepOptions { Name = "gadget.hang", Timeout = _ => EngineStepBudget.None },
            async (_, after) =>
            {
                await Task.Delay(after).ConfigureAwait(false);
                throw new TestException(
                    "STEP_TIMEOUT",
                    $"gadget.hang timed out after {(int)after.TotalMilliseconds}ms"
                );
            }
        )(timeout);
}

/// <summary>What the fake engine contributes to a session: upstream's <c>gadget</c> fixture.</summary>
internal sealed record CoreFakeFixtures(CoreGadget Gadget);
