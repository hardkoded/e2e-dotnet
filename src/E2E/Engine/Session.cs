// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>Upstream's <c>createEngineSession</c> options (<c>engine/session.ts</c>).</summary>
public sealed record EngineSessionOptions
{
    /// <summary>The handle the engine opened, or null for a target that declares none. Upstream's <c>engine</c>.</summary>
    public EngineSessionHandle? Engine { get; init; }

    /// <summary>The engine's name, for error messages. .NET-only: upstream reads it from the <c>EngineHandle</c> it takes, and the port's handle is the opened one.</summary>
    public string EngineName { get; init; } = "";

    /// <summary>The target's name, for error messages.</summary>
    public required string TargetName { get; init; }

    /// <summary>Whether the attempt keeps a trace; without one, no screen is taken for it.</summary>
    public bool Traced { get; init; }

    /// <summary>Absolute directory of the attempt's artifacts: the videos an engine hands over as data are written under it.</summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>Redacts a caller's label before it names a file, so no secret lands in it; the session's ledger exists only once the session does. Upstream's <c>redact</c>.</summary>
    public Func<string, string>? Redact { get; init; }

    /// <summary>
    /// The failures the engine reported as <c>error</c> events, which the session's steps and settle throw. .NET-only: upstream builds it inside
    /// <c>createHandleSession</c>, where <c>route</c> reports to it; the port opens the handle before it builds the session, so the route and the
    /// session share this one.
    /// </summary>
    public PendingErrors? Pending { get; init; }

    /// <summary>
    /// .NET-only: hears the facts the handle's <see cref="EngineSessionHandle.Info"/> reports, so the harness can keep them with the
    /// attempt's environment as upstream's <c>createHandleSession</c> keeps them in one place. Null drops them.
    /// </summary>
    internal Action<IReadOnlyDictionary<string, string>>? OnEnvironment { get; init; }
}

/// <summary>
/// Upstream's <c>createEngineSession</c> (<c>engine/session.ts</c>): the engine-to-session adapter. One adapter per attempt satisfies
/// <see cref="ITargetSession"/> over the engine contract, and is the single seam every engine call crosses. A capability the engine does not
/// declare fails loud with <c>UNSUPPORTED_CAPABILITY</c> at the moment of use, a <c>press</c> key outside the grammar fails with
/// <c>INVALID_ARGUMENT</c> before any engine sees it, and anything an engine throws that is not an <c>EngineException</c> is normalized to a
/// non-retryable <c>ENGINE_FAILURE</c>. .NET-only holder name: C# has no free functions, and <c>EngineSessions</c> is the worker class of <c>run/engine-sessions.ts</c>.
/// </summary>
public static class EngineSessionFactory
{
    /// <summary>Located nodes are pruned oldest-first past this bound, so the map cannot grow unboundedly.</summary>
    public const int MaxLocatedRefs = 2048;

    /// <summary>
    /// The action kinds an engine must declare for each kind-derived grammar verb. <c>check</c> sets a state rather than flipping one, so it needs
    /// both directions; <c>type</c> unlocks the plain and the secret fill alike.
    /// </summary>
    private static readonly (string Verb, string[] Kinds)[] KindsByVerb =
    [
        ("tap", ["tap"]),
        ("doubleTap", ["doubleTap"]),
        ("longPress", ["longPress"]),
        ("secondaryTap", ["secondaryTap"]),
        ("hover", ["hover"]),
        ("type", ["fill"]),
        ("typeSecret", ["fill"]),
        ("press", ["press"]),
        ("select", ["selectOption"]),
        ("check", ["check", "uncheck"]),
        ("scroll", ["swipe"]),
        ("scrollTo", ["scrollIntoView"]),
        ("scrollUntil", ["swipe"]),
        ("drag", ["dragTo"]),
        ("upload", ["setInputFiles"]),
    ];

    /// <summary>Builds one session over an engine. Revisions are minted per adapter, so refs can never leak across attempts.</summary>
    public static ITargetSession CreateEngineSession(EngineSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new EngineSession(options, TimeProvider.System);
    }

    /// <summary>
    /// <see cref="CreateEngineSession(EngineSessionOptions)"/> on <paramref name="clock"/>. .NET-only: upstream's tests move the budget's clock with
    /// <c>vi.spyOn(Date, 'now')</c>, which a <see cref="TimeProvider"/> stands in for.
    /// </summary>
    internal static ITargetSession CreateEngineSession(EngineSessionOptions options, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        return new EngineSession(options, clock);
    }

    /// <summary>
    /// Whether closing <paramref name="session"/> ends <paramref name="engine"/>'s attempt, so the worker's own end must not end it a second time.
    /// .NET-only: upstream disposes a handle once.
    /// </summary>
    internal static bool ClosingEnds(ITargetSession? session, EngineHandle engine) =>
        session is EngineSession { Source: { } own }
        && EngineHandleBridge.SourceOf(own) is { } source
        && ReferenceEquals(source, engine);

    /// <summary>Counts the secure nodes of a tree, as the redaction counts of an observation do.</summary>
    internal static int CountSecure(SemanticNode node)
    {
        var count = node.States?.Secure == true ? 1 : 0;
        foreach (var child in node.Children ?? [])
        {
            count += CountSecure(child);
        }

        return count;
    }

    /// <summary>Stamps the adapter's revision onto every ref of a tree, since the engine mints stable ids and the adapter owns revisions.</summary>
    internal static SemanticNode StampRevision(SemanticNode node, string revision) =>
        node with
        {
            Ref = node.Ref with { Revision = revision },
            Children = node.Children?.Select(child => StampRevision(child, revision)).ToArray(),
        };

    /// <summary>The grammar verbs a handle can honor. Upstream's <c>declaredVerbs</c>.</summary>
    internal static IReadOnlySet<string> DeclaredVerbs(EngineSessionHandle? engine)
    {
        var verbs = new HashSet<string>(StringComparer.Ordinal);
        var kinds = new HashSet<string>(engine?.Actions?.Kinds ?? [], StringComparer.Ordinal);
        foreach (var (verb, required) in KindsByVerb)
        {
            if (required.All(kinds.Contains))
            {
                verbs.Add(verb);
            }
        }

        var pointer = engine?.PointerActions?.Kinds ?? [];
        if (pointer.Contains("tap"))
        {
            verbs.Add("tapAt");
        }

        if (pointer.Contains("hover"))
        {
            verbs.Add("hoverAt");
        }

        if (pointer.Contains("dragTo"))
        {
            verbs.Add("dragAt");
        }

        if (pointer.Contains("swipeTo"))
        {
            verbs.Add("swipeAt");
        }

        if (engine?.Back is not null)
        {
            verbs.Add("back");
        }

        if (engine?.Resize is not null)
        {
            verbs.Add("resize");
        }

        if (engine?.Screens is not null)
        {
            verbs.Add("switchTab");
            verbs.Add("closeTab");
        }

        if (engine?.Keyboard is { } keyboard)
        {
            verbs.Add("typeText");
            verbs.Add("pressKey");
            if (keyboard.Dismiss is not null)
            {
                verbs.Add("dismissKeyboard");
            }
        }

        if (engine?.Navigate is not null)
        {
            verbs.Add("navigate");
        }

        return verbs;
    }

    /// <summary>The pointer kind name of a point action, as the engine declares it.</summary>
    internal static string PointerKind(PointerAction action) =>
        action switch
        {
            PointerAction.Tap => "tap",
            PointerAction.DoubleTap => "doubleTap",
            PointerAction.LongPress => "longPress",
            PointerAction.SwipeTo => "swipeTo",
            PointerAction.SecondaryTap => "secondaryTap",
            PointerAction.Hover => "hover",
            PointerAction.DragTo => "dragTo",
            PointerAction.Swipe => "swipe",
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };

    /// <summary>The cleanup budget of a call: the operation's timeout, or the unbounded budget when the call carries none.</summary>
    internal static TimeSpan Budget(OperationContext operation) => operation.Timeout ?? E2E.Internal.Time.Unbounded;

    /// <summary>Upstream's <c>requireKey</c>: a <c>press</c> key outside the grammar fails before any engine sees it.</summary>
    internal static void RequireKey(string key)
    {
        if (KeyGrammar.ParseKey(key) is null)
        {
            throw new TestException("INVALID_ARGUMENT", $"key \"{key}\" is outside the key grammar");
        }
    }

    /// <summary>How long one read of the handle's facts (<c>EngineSessionHandle.Info</c>) may take; the facts are optional, so a slow engine gives none. Upstream's <c>INFO_BUDGET_MS</c>.</summary>
    internal static readonly TimeSpan InfoBudget = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Opens a session over <paramref name="options"/>' handle and reads the handle's facts into its environment, as upstream's <c>open</c> does
    /// once the handle is in. .NET-only: the port opens the handle before it builds the session, so the facts read is a step of this helper.
    /// </summary>
    internal static async Task<ITargetSession> OpenEngineSessionAsync(
        EngineSessionOptions options,
        TimeProvider clock,
        CancellationToken cancellationToken
    )
    {
        var session = (EngineSession)CreateEngineSession(options, clock);
        await session.ReadFactsAsync(cancellationToken).ConfigureAwait(false);
        return session;
    }

    /// <summary>How long a handle that opened after its session closed gets to dispose. Upstream's <c>LATE_HANDLE_DISPOSE_MS</c>.</summary>
    public static readonly TimeSpan LateHandleDisposeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Opens one handle on <paramref name="worker"/> and holds it to the contract before anything keeps it. A throw that is not an
    /// <see cref="E2EException"/> is a non-retryable <c>ENGINE_FAILURE</c>; a handle without <c>Dispose</c>, or one that declares half a capability
    /// (<see cref="EngineResults.HandleShapeProblem"/>), is <c>ENGINE_FAILURE</c> too, and a handle with a dispose is disposed first. Upstream's
    /// <c>HandleSession.open</c>.
    /// </summary>
    public static async Task<EngineSessionHandle> OpenHandleAsync(
        EngineWorker worker,
        string engineName,
        EngineOpenOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(worker);
        ArgumentNullException.ThrowIfNull(options);
        EngineSessionHandle? opened;
        try
        {
            opened = await worker.Open(options).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not E2EException)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"opening a handle on engine {engineName} failed: {cause.Message}",
                cause
            );
        }

        if (opened?.Dispose is null)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"engine {engineName} opened a handle without dispose()"
            );
        }

        string? problem;
        try
        {
            problem = EngineResults.HandleShapeProblem(opened);
        }
        catch (Exception cause)
        {
            problem = $"could not be read: {cause.Message}";
        }

        if (problem is not null)
        {
            await DisposeLateAsync(opened).ConfigureAwait(false);
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"engine {engineName} opened a handle that {problem}"
            );
        }

        return opened;
    }

    /// <summary>
    /// Disposes a handle no one else will, within <see cref="LateHandleDisposeTimeout"/>, ignoring its failure. Upstream's <c>disposeLate</c>.
    /// </summary>
    private static async Task DisposeLateAsync(EngineSessionHandle handle)
    {
        using var cts = new CancellationTokenSource(LateHandleDisposeTimeout);
        try
        {
            await handle
                .Dispose!(new EngineDisposeOptions { Signal = cts.Token, Timeout = LateHandleDisposeTimeout })
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // The open already failed; a dispose that fails too adds nothing to report.
            System.Diagnostics.Debug.WriteLine($"late dispose of a refused handle failed: {cause.Message}");
        }
    }

    private sealed class EngineSession : ITargetSession
    {
        private readonly EngineSessionHandle? _engine;
        private readonly string _engineName;

        /// <summary>The failures the engine reported as <c>error</c> events that nothing threw yet: a step throws each, and the settle what no step took.</summary>
        private readonly PendingErrors _pending;

        // The handle the session was built over.
        internal EngineSessionHandle? Source { get; }
        private readonly string _targetName;
        private readonly string? _artifactsDir;
        private int _videos;

        /// <summary>What the engine's stop handed over when writing it failed, kept for the next stop; .NET-only, since a write that fails after the engine cleared its recorder would lose the video.</summary>
        private IReadOnlyList<VideoSegment>? _unwrittenVideos;

        private int _screenshots;
        private readonly Func<string, string>? _redact;
        private readonly TimeProvider _clock;

        // What the session remembers of one screen. Each screen an operation names has its own, and so do the calls that name none: a ref never crosses screens.
        private readonly Dictionary<string, ScreenMemory> _memories = new(StringComparer.Ordinal);

        // Overlapping lookups reach the located refs from several threads: minting a revision and recording its nodes is one step, as the legacy session's was.
        private readonly object _locatedGate = new();
        private int _revision;
        private int _locateRevision;
        private bool _ended;

        /// <summary>The key of what a session remembers for the calls that name no screen; no screen id is empty.</summary>
        private const string ActiveScreen = "";

        private ScreenMemory Memory(OperationContext operation)
        {
            lock (_locatedGate)
            {
                var key = operation.Screen ?? ActiveScreen;
                if (!_memories.TryGetValue(key, out var held))
                {
                    held = new ScreenMemory();
                    _memories[key] = held;
                }

                return held;
            }
        }

        private readonly Action<IReadOnlyDictionary<string, string>>? _onEnvironment;

        internal EngineSession(EngineSessionOptions options, TimeProvider clock)
        {
            _engine = options.Engine;
            _engineName = options.EngineName;
            _pending = options.Pending ?? new PendingErrors();
            Source = options.Engine;
            _targetName = options.TargetName;
            _artifactsDir = options.ArtifactsDir;
            _redact = options.Redact;
            _clock = clock;
            _onEnvironment = options.OnEnvironment;
            Verbs = DeclaredVerbs(_engine);
            Actions = new HashSet<string>(_engine?.Actions?.Kinds ?? [], StringComparer.Ordinal);
            PointerActions = new HashSet<string>(_engine?.PointerActions?.Kinds ?? [], StringComparer.Ordinal);
            TapModifiers = _engine?.Actions?.Modifiers == true;
            App = new SessionApp(this);
            Windows = new SessionWindows(this);
            Artifacts = new SessionArtifacts(this);
            Keyboard = new SessionKeyboard(this);
            AppLog = new AppLogRoute(clock);
            Screens = new ScreenRoute(options.Traced, clock);
            Environment = new EnvironmentFacts();
            CaptureState = _engine?.Storage is not null
                ? (operation) =>
                    Call<EngineStorageData>(
                        operation,
                        "state capture",
                        Live?.Storage?.Get is { } get
                            ? async () =>
                                await InMemoryAsync(
                                        EngineResults.CheckStorage(
                                            await get(Of(operation)).ConfigureAwait(false),
                                            _engineName
                                        ),
                                        operation.Signal
                                    )
                                    .ConfigureAwait(false)
                            : null
                    )
                : null;
            RestoreState = _engine?.Storage is not null
                ? (captured, operation) =>
                    Call(
                        operation,
                        "state restore",
                        Live?.Storage?.Set is { } set ? () => set(captured, Of(operation)) : null
                    )
                : null;
        }

        public IReadOnlySet<string> Verbs { get; }

        public IReadOnlySet<string> Actions { get; }

        public IReadOnlySet<string> PointerActions { get; }

        public bool TapModifiers { get; }

        /// <summary>Whether the handle can launch or foreground an app (upstream's <c>session.app.hasOpen</c>).</summary>
        internal bool HasOpen => _engine?.OpenApp is not null;

        public bool ReportsLogs => _engine?.Logs == true;

        public bool ReportsErrors => _engine?.Errors == true;

        public bool DomClasses => _engine?.DomClasses == true;

        public bool MeasuresViewport => _engine?.MeasureViewportIntersection is not null;

        /// <summary>
        /// Saved state read into memory: an engine's file may not outlive the handle, and each read is a Blob of its own, which its facts
        /// are kept on. Upstream's <c>inMemory</c>.
        /// </summary>
        private static async Task<EngineStorageData> InMemoryAsync(
            EngineStorageData state,
            CancellationToken cancellationToken
        ) =>
            state with
            {
                Data = Blob.FromBytes(
                    await state.Data.ToArrayAsync(cancellationToken).ConfigureAwait(false),
                    state.Data.Type
                ),
            };

        /// <summary>
        /// The call an engine hears for one operation: upstream builds an <c>EngineCall</c> per call (<c>engineCall</c>, <c>engine/timing.ts</c>), with the
        /// operation's signal, budget, origin, and screen.
        /// </summary>
        private static EngineCall Of(OperationContext operation) =>
            new(operation.Signal, operation.Timeout ?? E2E.Internal.Time.Unbounded, operation.Origin)
            {
                ScreenId = operation.Screen,
                TimeoutSignal = operation.TimeoutSignal,
            };

        public ISessionKeyboard Keyboard { get; }

        public ISessionApp App { get; }

        public ISessionWindows Windows { get; }

        public ISessionArtifacts Artifacts { get; }

        public AppLogRoute AppLog { get; }

        public ScreenRoute Screens { get; }

        public EnvironmentFacts Environment { get; }

        /// <summary>
        /// The handle an operation may reach. From the first close on nothing new reaches it, even while its dispose is still running. Upstream's
        /// <c>requireHandle</c>. A session built without an engine has no handle to refuse, and its operations are unsupported instead.
        /// </summary>
        private EngineSessionHandle? Live =>
            _ended
                ? throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    $"the session on target \"{_targetName}\" has no open handle",
                    retryable: false
                )
                : _engine;

        public Func<OperationContext, Task<EngineStorageData>>? CaptureState { get; }

        public Func<EngineStorageData, OperationContext, Task>? RestoreState { get; }

        /// <summary>Throws the engine's unsupported-capability error for a member the engine does not declare.</summary>
        internal ConfigurationException Unsupported(string what)
        {
            var remedy = _engine is null
                ? "the target declares no engine; add one, such as the web engine or a mobile engine"
                : $"the handle engine {_engineName} opened does not implement it";
            return new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"target \"{_targetName}\" has no engine capability for {what}: {remedy}"
            );
        }

        /// <summary>
        /// One declared member as a guarded call: capability-checked at the moment of use, and error-normalized. A step (every call but a
        /// <paramref name="steps"/>: false one, or a <see cref="OperationContext.Diagnostic"/> one) throws a pending <c>error</c> event first, and in
        /// place of its own failure (<see cref="PendingErrors.ThrowOver"/>). Upstream's <c>guard</c> (<c>engine/session.ts</c>).
        /// </summary>
        internal async Task Call(
            OperationContext operation,
            string what,
            Func<Task>? invoke,
            bool steps = true,
            bool bound = false
        )
        {
            if (invoke is null)
            {
                throw Unsupported(what);
            }

            var step = steps && !operation.Diagnostic;
            if (step)
            {
                _pending.ThrowFirst();
            }

            try
            {
                await (bound ? BoundedAsync(operation, what, invoke) : invoke()).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (step)
                {
                    _pending.ThrowOver(cause, operation.Signal);
                }

                if (cause is OperationCanceledException or E2EException)
                {
                    throw;
                }

                throw Normalize(cause, what);
            }
        }

        /// <summary>
        /// Runs a hook that may ignore its signal, bounded by the operation's timeout, as upstream's bound guard races the hook against its
        /// call's signal (<c>raceAbort</c> of <c>engine/session.ts</c>). The abandoned hook keeps running and its late failure is absorbed.
        /// </summary>
        private static async Task BoundedAsync(OperationContext operation, string what, Func<Task> invoke) =>
            await BoundedAsync(operation, what, async () =>
                {
                    await invoke().ConfigureAwait(false);
                    return true;
                })
                .ConfigureAwait(false);

        /// <inheritdoc cref="BoundedAsync(OperationContext, string, Func{Task})"/>
        private static async Task<T> BoundedAsync<T>(OperationContext operation, string what, Func<Task<T>> invoke)
        {
            if (operation.Timeout is not { } budget || budget >= E2E.Internal.Time.Unbounded)
            {
                return await Timing.RaceAbortAsync(invoke, operation.Signal, what).ConfigureAwait(false);
            }

            using var timeout = new CancellationTokenSource();
            using var signal = CancellationTokenSource.CreateLinkedTokenSource(operation.Signal, timeout.Token);
            if (budget <= TimeSpan.Zero)
            {
                await timeout.CancelAsync().ConfigureAwait(false);
            }
            else
            {
                timeout.CancelAfter(budget);
            }

            return await Timing.RaceAbortAsync(invoke, signal.Token, what, timeout.Token).ConfigureAwait(false);
        }

        /// <summary>The value-returning form of <see cref="Call(OperationContext, string, Func{Task}, bool, bool)"/>.</summary>
        internal async Task<T> Call<T>(
            OperationContext operation,
            string what,
            Func<Task<T>>? invoke,
            bool steps = true,
            bool bound = false
        )
        {
            if (invoke is null)
            {
                throw Unsupported(what);
            }

            var step = steps && !operation.Diagnostic;
            if (step)
            {
                _pending.ThrowFirst();
            }

            try
            {
                return await (bound ? BoundedAsync(operation, what, invoke) : invoke()).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (step)
                {
                    _pending.ThrowOver(cause, operation.Signal);
                }

                if (cause is OperationCanceledException or E2EException)
                {
                    throw;
                }

                throw Normalize(cause, what);
            }
        }

        /// <summary>
        /// Writes the videos an engine handed over as data into the attempt's <c>video</c> directory, numbered across the attempt, and
        /// returns every segment by its path or link (upstream's <c>stopVideo</c> of <c>createHandleSession</c>). A write that fails removes the
        /// files this stop wrote.
        /// </summary>
        private async Task<IReadOnlyList<SessionVideoSegment>> WriteVideosAsync(
            IReadOnlyList<VideoSegment> segments,
            OperationContext operation
        )
        {
            var written = new List<SessionVideoSegment>();
            try
            {
                foreach (var segment in segments)
                {
                    if (segment is VideoLink link)
                    {
                        written.Add(
                            new SessionVideoSegmentLink
                            {
                                Url = link.Url,
                                MediaType = link.MediaType,
                                StartedAt = link.StartedAt,
                            }
                        );
                        continue;
                    }

                    var file = (VideoFile)segment;
                    if (file.Data is null)
                    {
                        throw new EngineException(
                            EngineErrorCodes.EngineFailure,
                            $"engine {_engineName} answered stopVideo with a segment whose data is not a Blob",
                            retryable: false
                        );
                    }

                    var directory = _artifactsDir
                        ?? throw new EngineException(
                            EngineErrorCodes.EngineFailure,
                            "the session has no artifact directory to write the video into",
                            retryable: false
                        );
                    var number = Interlocked.Increment(ref _videos);
                    var relative =
                        "video/"
                        + number.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)
                        + (BlobFile.BaseMediaType(file.Data) == "video/mp4" ? ".mp4" : ".webm");
                    Directory.CreateDirectory(Path.Combine(directory, "video"));
                    await BlobFile
                        .WriteBlobAsync(
                            Path.Combine(directory, relative),
                            file.Data,
                            cancellationToken: operation.Signal
                        )
                        .ConfigureAwait(false);
                    written.Add(new SessionVideoSegmentFile { Path = relative, StartedAt = file.StartedAt });
                }
            }
            catch
            {
                foreach (var entry in written.OfType<SessionVideoSegmentFile>())
                {
                    try
                    {
                        File.Delete(Path.Combine(_artifactsDir!, entry.Path));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Removing is best effort; the write failure is what the caller needs.
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                }

                throw;
            }

            return written;
        }

        /// <summary>
        /// Numbers, names, and writes a screenshot the engine handed over as a <see cref="Blob"/>: <c>screenshots/NNN-label.png</c>, the label redacted
        /// and cut to the filename alphabet. A capture that is not a non-empty PNG is <c>ENGINE_FAILURE</c>. Upstream's <c>screenshot</c> in <c>createHandleSession</c>.
        /// </summary>
        private async Task<string> WriteScreenshotAsync(Blob? png, string? label, OperationContext operation)
        {
            if (png is null || png.Size == 0)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"engine {_engineName} answered a screenshot with something other than a non-empty PNG Blob",
                    retryable: false
                );
            }

            var directory = _artifactsDir
                ?? throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "the session has no artifact directory to write the screenshot into",
                    retryable: false
                );
            var number = Interlocked.Increment(ref _screenshots);
            var named = label is null || _redact is null ? label : _redact(label);
            var relative =
                "screenshots/"
                + number.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)
                + "-"
                + FileLabel(named, "screenshot")
                + ".png";
            // Read the capture whole before the destination opens: a file-backed blob may sit at the very path this writes.
            byte[] bytes;
            using (var source = png.OpenRead())
            using (var copy = new MemoryStream())
            {
                await source.CopyToAsync(copy, 81920, operation.Signal).ConfigureAwait(false);
                bytes = copy.ToArray();
            }

            Directory.CreateDirectory(Path.Combine(directory, "screenshots"));
            await BlobFile
                .WriteBlobAsync(
                    Path.Combine(directory, relative),
                    Blob.FromBytes(bytes, png.Type),
                    cancellationToken: operation.Signal
                )
                .ConfigureAwait(false);
            return relative;
        }

        /// <summary>A label as a file name: the filename alphabet only, at most 64 characters, no leading dot. Upstream's <c>fileLabel</c>.</summary>
        private static string FileLabel(string? label, string fallback)
        {
            var safe = new string([
                .. (label ?? fallback)
                    .Select(c =>
                        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-'
                            ? c
                            : '_'
                    )
                    .Take(64),
            ]).TrimStart('.');
            return safe.Length == 0 ? fallback : safe;
        }

        public async Task<SessionObservation> ObserveAsync(OperationContext operation, ObserveOptions? options = null)
        {
            var m = Memory(operation);
            var observe = Live?.Observe ?? throw Unsupported("observation");
            var snapshot = await Call(operation, "observation", () => observe(options, Of(operation)))
                .ConfigureAwait(false);
            if (operation.Signal.IsCancellationRequested)
            {
                throw Timing.CallAborted(operation.Signal, operation.TimeoutSignal, "observation");
            }

            var minted = $"b{_revision + 1}";
            var root = new NodeRef(snapshot.Root.Ref.Id, minted);
            var redaction = new ObservationRedaction(CountSecure(snapshot.Root), snapshot.MaskedRegionCount ?? 0);
            if (snapshot.TreeUnavailable)
            {
                if (options?.PixelFallback != true || snapshot.Pixels is null)
                {
                    throw new TestException(
                        "UNSUPPORTED_CAPABILITY",
                        "unavailable semantics require permitted fallback pixels"
                    );
                }

                if (
                    snapshot.Root.Role is not null
                    || snapshot.Root.Name is not null
                    || snapshot.Root.Children is { Count: > 0 }
                    || snapshot.Root.States is not null
                )
                {
                    throw new EngineException(
                        "INVALID_STATE",
                        "an unavailable semantic tree must contain only the stable root reference",
                        retryable: false
                    );
                }

                lock (_locatedGate)
                {
                    m.Located.Clear();
                    m.Sequence.Clear();
                    m.Order.Clear();
                }

                _revision++;
                m.Root = root;
                return new SessionObservation
                {
                    Kind = "pixels",
                    Root = root,
                    Revision = minted,
                    CapturedAt = _clock.GetUtcNow().ToString("O"),
                    Location = snapshot.Location,
                    Tabs = EngineTabs.IsValid(snapshot.Tabs) ? snapshot.Tabs : null,
                    Viewport = snapshot.Viewport,
                    Redaction = redaction,
                    Pixels = snapshot.Pixels,
                };
            }

            _revision++;
            m.Root = root;

            // Pixels stay only when their masked regions cover every secure node. Pixels or a count the engine answered a pixels request with,
            // short of that proof, are marked instead, so no reader of the observation checks it again. An unavailable tree above has no secure
            // node to count, so its fallback pixels rest on the engine's own proof.
            var captured =
                options?.Pixels == true && (snapshot.Pixels is not null || snapshot.MaskedRegionCount is not null);
            var proven = snapshot.Pixels is not null && Secrecy.PixelsProvenMasked(redaction);
            var observation = new SessionObservation
            {
                Kind = "semantic",
                Root = root,
                Revision = minted,
                CapturedAt = _clock.GetUtcNow().ToString("O"),
                Location = snapshot.Location,
                Tabs = EngineTabs.IsValid(snapshot.Tabs) ? snapshot.Tabs : null,
                Viewport = snapshot.Viewport,
                Redaction = redaction,
                Tree = StampRevision(snapshot.Root, minted),
                Truncated = snapshot.Truncated,
                KeyboardVisible = snapshot.KeyboardVisible,
                Pixels = !proven ? null : snapshot.Pixels,
                PixelsWithheld = captured && !proven ? PixelsWithheld.MaskingUnproven : null,
            };
            Screens.Push(snapshot);
            return observation;
        }

        public async Task<IReadOnlyList<SemanticNode>> LocateNodesAsync(
            LocatorExpression expression,
            OperationContext operation
        )
        {
            var m = Memory(operation);
            var locate = Live?.Locate ?? throw Unsupported("locators (screen)");
            var nodes = (
                await Call(operation, "locators (screen)", () => locate(expression, Of(operation)))
                    .ConfigureAwait(false)
            )
                .Where(node => !(expression.Visible && node.States?.Hidden == true))
                .ToList();
            var stamped = new List<SemanticNode>(nodes.Count);
            lock (_locatedGate)
            {
                _locateRevision++;
                var locateRev = $"l{_locateRevision}";
                foreach (var node in nodes)
                {
                    // Only observations need a tree. A locator can match a parent and its descendants together.
                    var match = node with { Ref = node.Ref with { Revision = locateRev }, Children = null };
                    m.Located[match.Ref.Id] = locateRev;
                    m.Sequence[match.Ref.Id] = ++m.Counter;
                    m.Order.Enqueue((match.Ref.Id, m.Counter));
                    stamped.Add(match);
                }

                // Pruned oldest-first, but never below what this one resolution returned: a locator matching more than the bound still reads every match.
                var keep = Math.Max(MaxLocatedRefs, stamped.Count);
                // Entries of a ref located again behind a live head are dropped once they outnumber the live ones, so the queue stays bounded.
                if (m.Order.Count > 2 * keep)
                {
                    var live = m
                        .Order.Where(entry =>
                            m.Sequence.TryGetValue(entry.Id, out var latest) && latest == entry.Sequence
                        )
                        .ToArray();
                    m.Order.Clear();
                    foreach (var entry in live)
                    {
                        m.Order.Enqueue(entry);
                    }
                }

                while (m.Order.Count > 0)
                {
                    var (id, sequence) = m.Order.Peek();
                    var superseded = m.Sequence.TryGetValue(id, out var latest) && latest != sequence;
                    if (!superseded && m.Located.Count <= keep)
                    {
                        break;
                    }

                    m.Order.Dequeue();
                    if (!superseded)
                    {
                        m.Located.Remove(id);
                        m.Sequence.Remove(id);
                    }
                }
            }

            return stamped;
        }

        public async Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef reference, OperationContext operation)
        {
            var measure = Live?.MeasureViewportIntersection ?? throw Unsupported("viewport geometry (toBeInViewport)");
            RejectSupersededLocate(reference, operation);
            return CheckIntersection(
                await Call(operation, "viewport geometry (toBeInViewport)", () => measure(reference, Of(operation)))
                    .ConfigureAwait(false),
                _engineName
            );
        }

        /// <summary>
        /// The engine's measure, held to the contract (upstream's <c>checkIntersection</c>): a matcher must never pass on a ratio outside 0 to 1, a
        /// missing verdict, or a ratio that contradicts the verdict (<c>{ intersects: false, ratio: 1 }</c>).
        /// </summary>
        private static ViewportIntersection CheckIntersection(ViewportIntersection? value, string engineName)
        {
            var valid =
                value is not null
                && (
                    value.Ratio is not { } ratio
                    || (ratio >= 0 && ratio <= 1 && !double.IsNaN(ratio) && (ratio > 0) == value.Intersects)
                );
            return valid
                ? value!
                : throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"engine {engineName} returned an invalid viewport intersection: intersects must be a boolean, and ratio a number from 0 to 1 that is above 0 exactly when intersects is true",
                    retryable: false
                );
        }

        public async Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext operation)
        {
            var kind = EngineActionKinds.Of(action);
            if (!Actions.Contains(kind))
            {
                throw Unsupported($"the \"{kind}\" action");
            }

            if (
                action
                    is LocatorAction.Tap { Modifiers.Count: > 0 }
                        or LocatorAction.DoubleTap { Modifiers.Count: > 0 }
                        or LocatorAction.MultiTap { Modifiers.Count: > 0 }
                        or LocatorAction.SecondaryTap { Modifiers.Count: > 0 }
                && !TapModifiers
            )
            {
                throw Unsupported($"modifiers on the \"{kind}\" action");
            }

            if (action is LocatorAction.Press press)
            {
                RequireKey(press.Key);
            }

            RejectSupersededLocate(reference, operation);
            if (action is LocatorAction.DragTo drag)
            {
                RejectSupersededLocate(drag.Target, operation);
            }

            var perform = Live?.Perform ?? throw Unsupported("actions");
            await Call(operation, "actions", () => perform(reference, action, Of(operation))).ConfigureAwait(false);
        }

        public async Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext operation)
        {
            if (!Actions.Contains("swipe"))
            {
                throw Unsupported("swipe gestures");
            }

            var m = Memory(operation);
            if (m.Root is { } known)
            {
                await PerformAsync(known, swipe, operation).ConfigureAwait(false);
                return;
            }

            var startedAt = _clock.GetTimestamp();
            var observed = (await ObserveAsync(operation).ConfigureAwait(false)).Root;
            await PerformAsync(observed, swipe, LeftSince(operation, startedAt)).ConfigureAwait(false);
        }

        public async Task<NodeRef> RootRefAsync(OperationContext operation) =>
            Memory(operation).Root ?? (await ObserveAsync(operation).ConfigureAwait(false)).Root;

        /// <summary>
        /// <paramref name="operation"/> with what is left of its budget since <paramref name="startedAt"/>, for the second call of a step that first
        /// observes for the root ref: the timeout bounds the whole step, so the observe's time comes out of the action's. An observe that spent all
        /// of it leaves nothing to send the action with. Upstream's <c>leftSince</c>.
        /// </summary>
        private OperationContext LeftSince(OperationContext operation, long startedAt)
        {
            if (operation.Timeout is not { } timeout)
            {
                return operation;
            }

            var left = timeout - _clock.GetElapsedTime(startedAt);
            if (left <= TimeSpan.Zero)
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the first observation spent the whole budget; nothing was sent",
                    retryable: false
                );
            }

            return operation with
            {
                Timeout = left,
            };
        }

        public async Task PerformAtAsync(Point point, PointerAction action, OperationContext operation)
        {
            var kind = PointerKind(action);
            if (!PointerActions.Contains(kind))
            {
                throw Unsupported($"the \"{kind}\" action at a point");
            }

            var performAt = Live?.PerformAt ?? throw Unsupported("point actions");
            await Call(operation, "point actions", () => performAt(point, action, Of(operation))).ConfigureAwait(false);
        }

        public EngineExtension? Extend(EngineStepFactory step, Screen screen)
        {
            if (Live?.Extend is not { } extend)
            {
                return null;
            }

            var extension = EngineResults.CheckExtension(extend(PendingFirst(step), screen), _engineName);
            return EngineResults.WithScreenSteps(extension, PendingFirst);
        }

        /// <summary>
        /// Builds steps that throw a pending <c>error</c> event first (<see cref="PendingErrors.StepAsync{TResult}(EngineCall, Func{EngineCall, Task{TResult}}, bool)"/>).
        /// A step that verifies (an assertion, by default) also fails with one reported while it runs, its wait ended at once. Upstream's
        /// <c>pendingFirst</c> (<c>engine/session.ts</c>).
        /// </summary>
        private EngineStepFactory PendingFirst(EngineStepFactory step) => new PendingFirstFactory(step, _pending);

        private sealed class PendingFirstFactory(EngineStepFactory inner, PendingErrors pending) : EngineStepFactory
        {
            public override Func<Task<TResult>> Step<TResult>(
                EngineStepOptions options,
                Func<EngineCall, Task<TResult>> run
            )
            {
                var verifies = Verifies(options);
                return inner.Step(options, call => pending.StepAsync(call, each => run(each), verifies));
            }

            public override Func<T1, Task<TResult>> Step<T1, TResult>(
                EngineStepOptions options,
                Func<EngineCall, T1, Task<TResult>> run
            )
            {
                var verifies = Verifies(options);
                return inner.Step<T1, TResult>(options, (call, first) =>
                    pending.StepAsync(call, each => run(each, first), verifies)
                );
            }

            public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
                EngineStepOptions options,
                Func<EngineCall, T1, T2, Task<TResult>> run
            )
            {
                var verifies = Verifies(options);
                return inner.Step<T1, T2, TResult>(options, (call, first, second) =>
                    pending.StepAsync(call, each => run(each, first, second), verifies)
                );
            }

            private static bool Verifies(EngineStepOptions options) => options.Verifies ?? options.Assertion;
        }

        /// <summary>
        /// Merges what the handle's <c>Info</c> reports into <see cref="Environment"/>, best effort. Raced, not trusted to the engine: an
        /// <c>Info</c> that ignores its budget holds nothing. Upstream's <c>readFacts</c>.
        /// </summary>
        internal async Task ReadFactsAsync(CancellationToken cancellationToken)
        {
            if (_engine?.Info is not { } info || _ended)
            {
                return;
            }

            using var budget = new CancellationTokenSource(InfoBudget, _clock);
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
            var operation = new OperationContext(OperationOrigin.Test) { Signal = bounded.Token, Timeout = InfoBudget };
            try
            {
                var facts = await Call<IReadOnlyDictionary<string, string>>(
                        operation,
                        "handle facts",
                        () => Timing.RaceAbortAsync(() => info(Of(operation)), bounded.Token, "reading handle facts"),
                        steps: false
                    )
                    .ConfigureAwait(false);
                Environment.Push(facts);
                _onEnvironment?.Invoke(facts);
            }
            catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
            {
                // The facts are optional: an engine that fails or hangs gives none. A caller's cancel is not one of those and surfaces.
                System.Diagnostics.Debug.WriteLine($"reading handle facts failed: {cause.Message}");
            }
        }

        public async Task SettleAsync(OperationContext operation)
        {
            // Again here, not only at open: some facts exist once the attempt ran, such as a page's user agent or a launched app's versions.
            await ReadFactsAsync(operation.Signal).ConfigureAwait(false);
            Exception? flushed = null;
            // With a failure already waiting the verdict is that failure, and a handler that hangs would only delay it, so the flush is skipped.
            if (Live?.Flush is { } flush && !_pending.Waiting)
            {
                try
                {
                    await Call(operation, "flushing background handlers", () => flush(Of(operation)), steps: false)
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    flushed = cause;
                }
            }

            // A failure a handler reported comes first: it is what went wrong, and a flush that failed after it never masks it. The ones after it
            // are its cascade, dropped so none fails what runs after the settle (an afterEach).
            if (_pending.Drain() is { } reported)
            {
                throw reported;
            }

            if (flushed is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(flushed).Throw();
            }
        }

        public void ThrowPending() => _pending.ThrowFirst();

        public PendingErrors? Pending => _pending;

        /// <summary>The one disposal <see cref="CloseAsync"/> started; every later close shares it. Upstream's <c>closing</c>.</summary>
        private Task? _closing;

        public Task CloseAsync(OperationContext operation)
        {
            // The engine outlives the attempt; only the per-attempt isolation ends here, exactly once. A close during a close waits for the first disposal.
            lock (_locatedGate)
            {
                _ended = true;
                return _closing ??= DisposeHandleAsync(operation);
            }
        }

        /// <summary>Upstream's <c>disposeHandle</c>.</summary>
        private async Task DisposeHandleAsync(OperationContext operation)
        {
            if (_engine?.Dispose is { } dispose)
            {
                await Call(
                        operation,
                        "attempt end",
                        () =>
                            dispose(
                                new EngineDisposeOptions { Signal = operation.Signal, Timeout = Budget(operation) }
                            ),
                        steps: false
                    )
                    .ConfigureAwait(false);
            }
        }

        /// <summary>A located ref from a superseded resolution never reaches the engine. Observation refs are exempt: the engine checks them.</summary>
        private void RejectSupersededLocate(NodeRef reference, OperationContext operation)
        {
            if (!reference.Revision.StartsWith('l'))
            {
                return;
            }

            var m = Memory(operation);
            string? known;
            lock (_locatedGate)
            {
                m.Located.TryGetValue(reference.Id, out known);
            }

            if (known is not null && known != reference.Revision)
            {
                throw Stale(reference);
            }
        }

        private static EngineException Stale(NodeRef reference) =>
            new(EngineErrorCodes.NodeStale, $"node {reference.Id} is stale; re-resolve", retryable: true);

        /// <summary>Normalizes what an engine threw onto the error contract: anything outside it is an engine failure, never retryable.</summary>
        private static EngineException Normalize(Exception cause, string what) =>
            new(EngineErrorCodes.EngineFailure, $"{what} failed: {cause.Message}", retryable: false, cause);

        /// <summary>What a session remembers of one screen.</summary>
        private sealed class ScreenMemory
        {
            /// <summary>Only the newest revision per id is needed to reject superseded actions.</summary>
            public Dictionary<string, string> Located { get; } = new(StringComparer.Ordinal);

            // Upstream's `located` is a Map, whose insertion order is the age of an entry and which delete-then-set moves to the end. The port keeps each id's
            // latest sequence number, so an older entry for an id that was located again is skipped when it reaches the head.
            public Dictionary<string, long> Sequence { get; } = new(StringComparer.Ordinal);

            public Queue<(string Id, long Sequence)> Order { get; } = new();

            public long Counter { get; set; }

            /// <summary>The root ref of the newest observation, the address of a viewport swipe; null until the first observation.</summary>
            public NodeRef? Root { get; set; }
        }

        /// <summary>
        /// An engine's <c>screens.list</c> answer, asked again while the engine says the failure is one to retry (a window that closed under the read)
        /// and the operation's budget lasts. Here, so every caller of every engine gets one contract: <c>context.screens()</c>, <c>waitForScreen</c>, and
        /// each screen's own reads. Upstream's <c>retryListing</c>.
        /// </summary>
        private async Task<IReadOnlyList<EngineScreen>> RetryListingAsync(
            Func<OperationContext, Task<IReadOnlyList<EngineScreen>>> list,
            OperationContext operation
        )
        {
            var startedAt = _clock.GetTimestamp();
            var spent = TimeSpan.Zero;
            while (true)
            {
                try
                {
                    return await Call(operation, "screens", () =>
                            list(
                                spent == TimeSpan.Zero
                                    ? operation
                                    : operation with
                                    {
                                        Timeout = operation.Timeout is { } budget ? budget - spent : null,
                                    }
                            )
                        )
                        .ConfigureAwait(false);
                }
                catch (EngineException cause)
                {
                    var elapsed = _clock.GetElapsedTime(startedAt);
                    var wait = E2E.Internal.Time.PollDelay(elapsed);
                    // Only while a read can still follow the wait: at the end of the budget the failure being retried stands.
                    if (!cause.Retryable || (operation.Timeout is { } budget && budget - elapsed <= wait))
                    {
                        throw;
                    }

                    await E2E.Internal.Time.Sleep(wait, _clock, operation.Signal).ConfigureAwait(false);
                    spent = _clock.GetElapsedTime(startedAt);
                }
            }
        }

        /// <summary>A screen the engine reported, refused when its id is the name of the first screen: a call naming it would go to another screen.</summary>
        private EngineScreen CheckScreen(EngineScreen screen) =>
            screen.Id == OperationContext.FirstScreen
                ? throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"engine {_engineName} reported a screen with the id \"{OperationContext.FirstScreen}\", which names the first screen wherever a screen id goes and is never an id; the engine must give the screen another id",
                    retryable: false
                )
                : screen;

        /// <summary>Drops what is remembered of the screens <paramref name="listed"/> no longer holds; the calls that name no screen keep theirs.</summary>
        private void ForgetClosedScreens(IReadOnlyList<EngineScreen> listed)
        {
            var open = new HashSet<string>(listed.Select(screen => screen.Id), StringComparer.Ordinal);
            if (listed.Any(screen => screen.First))
            {
                open.Add(OperationContext.FirstScreen);
            }

            lock (_locatedGate)
            {
                foreach (var key in _memories.Keys.ToArray())
                {
                    if (key != ActiveScreen && !open.Contains(key))
                    {
                        _memories.Remove(key);
                    }
                }
            }
        }

        // Closes of screens take turns (upstream's `tabCloses`): an indexed close lists the open screens after the one before it closed its own, so
        // two closes at once never both see a second tab and leave none open. An explicit screen close takes its turn too, and may close the last screen.
        private readonly SemaphoreSlim _closes = new(1, 1);

        /// <summary>Waits for the close ahead; a close whose own budget runs out in the queue times out, and one whose signal aborts is cancelled.</summary>
        private async Task TakeTurnAsync(OperationContext operation)
        {
            var wait = operation.Timeout is { } budget
                ? TimeSpan.FromTicks(Math.Max(0, budget.Ticks))
                : Timeout.InfiniteTimeSpan;
            if (!await _closes.WaitAsync(wait, operation.Signal).ConfigureAwait(false))
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "closing a tab timed out waiting for the close ahead of it",
                    retryable: false
                );
            }
        }

        private sealed class SessionWindows(EngineSession session) : ISessionWindows
        {
            public bool Addressable => session._engine?.Screens is not null;

            public bool Opens => session._engine?.Screens?.Open is not null;

            public bool HasUrl => session._engine?.Screens?.Url is not null;

            /// <summary>The open screens in the order the engine listed them, which is the order they opened: how the agent counts tabs.</summary>
            public async Task<IReadOnlyList<EngineScreen>> ListScreensRawAsync(OperationContext operation)
            {
                var list = session.Live?.Screens?.List ?? throw session.Unsupported("screens");
                var listed = (
                    await session.RetryListingAsync(context => list(Of(context)), operation).ConfigureAwait(false)
                )
                    .Select(session.CheckScreen)
                    .ToArray();
                session.ForgetClosedScreens(listed);
                return listed;
            }

            public async Task<IReadOnlyList<EngineScreen>> ListAsync(OperationContext operation)
            {
                var listed = (await ListScreensRawAsync(operation).ConfigureAwait(false)).ToArray();
                var first = Array.FindIndex(listed, screen => screen.First);
                return first <= 0 ? listed : [listed[first], .. listed[..first], .. listed[(first + 1)..]];
            }

            public Task ActivateAsync(string id, OperationContext operation) =>
                session.Call(
                    operation,
                    "screens",
                    session.Live?.Screens?.Focus is { } focus
                        ? () => focus(new EngineScreenTarget(id), Of(operation))
                        : null
                );

            public async Task CloseAsync(string id, OperationContext operation)
            {
                await session.TakeTurnAsync(operation).ConfigureAwait(false);
                try
                {
                    await CloseUnqueuedAsync(id, operation).ConfigureAwait(false);
                }
                finally
                {
                    session._closes.Release();
                }
            }

            /// <summary>Closes a screen with no turn taken: the caller holds <c>_closes</c>.</summary>
            internal async Task CloseUnqueuedAsync(string id, OperationContext operation)
            {
                await session
                    .Call(
                        operation,
                        "screens",
                        session.Live?.Screens?.Close is { } close
                            ? () => close(new EngineScreenTarget(id), Of(operation))
                            : null
                    )
                    .ConfigureAwait(false);
                lock (session._locatedGate)
                {
                    session._memories.Remove(id);
                }
            }

            public async Task<EngineScreen> OpenAsync(OperationContext operation)
            {
                var open = session.Live?.Screens?.Open;
                var opened = await session
                    .Call<EngineScreen>(operation, "opening a screen", open is null ? null : () => open(Of(operation)))
                    .ConfigureAwait(false);
                return session.CheckScreen(opened);
            }

            public Task<string> UrlAsync(OperationContext operation) =>
                session.Call<string>(
                    operation,
                    "screens",
                    session.Live?.Screens?.Url is { } url ? () => url(Of(operation)) : null,
                    bound: true
                );

            public async Task<string> TitleAsync(OperationContext operation)
            {
                if (session.Live?.Screens?.Title is { } title)
                {
                    return await session
                        .Call<string>(operation, "screens", () => title(Of(operation)), bound: true)
                        .ConfigureAwait(false);
                }

                var listed = await ListAsync(operation).ConfigureAwait(false);
                var found =
                    operation.Screen == OperationContext.FirstScreen ? listed.FirstOrDefault(each => each.First)
                    : operation.Screen is { } id ? listed.FirstOrDefault(each => each.Id == id)
                    : listed.FirstOrDefault(each => each.Active);
                if (found is not null)
                {
                    return found.Title;
                }

                throw listed.Count == 0
                    ? new TestException("APP_NOT_OPEN", "no app page is open; call app.open() or context.goto() first")
                    : new TestException(
                        "ACTION_FAILED",
                        "the screen has closed; context.screens() lists the open ones"
                    );
            }
        }

        private sealed class SessionKeyboard(EngineSession session) : ISessionKeyboard
        {
            public Task TypeAsync(string text, bool replace, OperationContext operation) =>
                session.Call(
                    operation,
                    "keyboard input",
                    session.Live?.Keyboard?.Type is { } type
                        ? () => type(new EngineTypeOptions(text) { Replace = replace }, Of(operation))
                        : null
                );

            public Task PressAsync(string key, OperationContext operation)
            {
                RequireKey(key);
                return session.Call(
                    operation,
                    "keyboard input",
                    session.Live?.Keyboard?.Press is { } press
                        ? () => press(new EnginePressOptions(key), Of(operation))
                        : null
                );
            }

            public Task DismissAsync(OperationContext operation) =>
                session.Call(
                    operation,
                    "keyboard dismissal",
                    session.Live?.Keyboard?.Dismiss is { } dismiss ? () => dismiss(Of(operation)) : null
                );
        }

        private sealed class SessionApp(EngineSession session) : ISessionApp
        {
            public bool HasOpen => session.HasOpen;

            public Task OpenAppAsync(OperationContext operation, object? options = null) =>
                session.Call(
                    operation,
                    "opening the app",
                    session.Live?.OpenApp is { } openApp ? () => openApp(options, Of(operation))
                        : session.Live?.Restart is { } restart ? () => restart(Of(operation))
                        : null,
                    bound: true
                );

            public Task OpenAsync(string url, OperationContext operation, object? options = null) =>
                session.Call(
                    operation,
                    "navigation",
                    session.Live?.Navigate is { } navigate
                        ? () => navigate(new EngineNavigateOptions(url, options), Of(operation))
                        : null
                );

            // A device engine has no URL to open: its navigate opens a link.
            public Task OpenLinkAsync(string url, OperationContext operation, object? options = null) =>
                session.Call(
                    operation,
                    "app links",
                    session.Live?.Navigate is { } navigate
                        ? () => navigate(new EngineNavigateOptions(url, options), Of(operation))
                        : null
                );

            public Task BackAsync(OperationContext operation) =>
                session.Call(
                    operation,
                    "back navigation",
                    session.Live?.Back is { } back ? () => back(Of(operation)) : null
                );

            public Task ResizeAsync(ViewportSize size, OperationContext operation) =>
                session.Call(
                    operation,
                    "viewport resizing",
                    session.Live?.Resize is { } resize ? () => resize(size, Of(operation)) : null
                );

            /// <summary>The open screen at a zero-based index, in the order the screens opened, as the agent counts tabs. Upstream's <c>screenAt</c>.</summary>
            private async Task<EngineScreen> ScreenAtAsync(int index, OperationContext operation)
            {
                var listed = await ((SessionWindows)session.Windows)
                    .ListScreensRawAsync(operation)
                    .ConfigureAwait(false);
                return index >= 0 && index < listed.Count
                    ? listed[index]
                    : throw new TestException(
                        "ACTION_FAILED",
                        $"there is no tab {index + 1}: {listed.Count} {(listed.Count == 1 ? "is" : "are")} open"
                    );
            }

            public async Task SwitchTabAsync(int index, OperationContext operation)
            {
                var startedAt = session._clock.GetTimestamp();
                var screen = await ScreenAtAsync(index, operation).ConfigureAwait(false);
                await session
                    .Windows.ActivateAsync(screen.Id, session.LeftSince(operation, startedAt))
                    .ConfigureAwait(false);
            }

            public async Task CloseTabAsync(int index, OperationContext operation)
            {
                var startedAt = session._clock.GetTimestamp();
                // Past its budget the queued close times out, as the engine call it never made would have.
                await session.TakeTurnAsync(operation).ConfigureAwait(false);
                try
                {
                    var listed = await ((SessionWindows)session.Windows)
                        .ListScreensRawAsync(session.LeftSince(operation, startedAt))
                        .ConfigureAwait(false);
                    if (listed.Count <= 1)
                    {
                        throw new TestException("ACTION_FAILED", "the last open tab cannot be closed");
                    }

                    if (index < 0 || index >= listed.Count)
                    {
                        throw new TestException(
                            "ACTION_FAILED",
                            $"there is no tab {index + 1}: {listed.Count} are open"
                        );
                    }

                    await ((SessionWindows)session.Windows)
                        .CloseUnqueuedAsync(listed[index].Id, session.LeftSince(operation, startedAt))
                        .ConfigureAwait(false);
                }
                finally
                {
                    session._closes.Release();
                }
            }

            public Task RestartAsync(OperationContext operation) =>
                session.Call(
                    operation,
                    "app restart",
                    session.Live?.Restart is { } restart ? () => restart(Of(operation)) : null
                );

            public Task CloseAppAsync(OperationContext operation) =>
                session.Call(
                    operation,
                    "closing the app",
                    session.Live?.CloseApp is { } close ? () => close(Of(operation)) : null
                );

            public Task ResetAsync(OperationContext operation) =>
                session.Call(
                    operation,
                    "app state reset",
                    session.Live?.Reset is { } reset ? () => reset(Of(operation)) : null
                );
        }

        private sealed class SessionArtifacts(EngineSession session) : ISessionArtifacts
        {
            public Task<string> ScreenshotAsync(
                string? label,
                OperationContext operation,
                EngineScreenshotOptions? options = null
            )
            {
                return session.Call<string>(
                    operation,
                    "screenshots",
                    session.Live?.Artifacts?.Screenshot is { } screenshot
                        ? async () =>
                        {
                            var png = await screenshot(options, Of(operation)).ConfigureAwait(false);
                            return await session.WriteScreenshotAsync(png, label, operation).ConfigureAwait(false);
                        }
                        : null
                );
            }

            public Func<OperationContext, Task>? StartVideo =>
                session.Live?.Artifacts?.StartVideo is { } start
                    ? operation => session.Call(operation, "video recording", () =>
                        {
                            // A new recording ends the retry window of the one whose write failed: a later stop belongs to this one.
                            session._unwrittenVideos = null;
                            return start(Of(operation));
                        })
                    : null;

            public Func<OperationContext, Task<IReadOnlyList<SessionVideoSegment>>>? StopVideo =>
                session.Live?.Artifacts?.StopVideo is { } stop
                    ? operation =>
                        session.Call(
                            operation,
                            "video recording",
                            async () =>
                            {
                                // A retry after a write that failed writes the segments the engine already finalized: its recorder has
                                // handed them over and holds nothing a second stop could return.
                                var segments = Interlocked.Exchange(ref session._unwrittenVideos, null)
                                    ?? await stop(Of(operation)).ConfigureAwait(false);
                                try
                                {
                                    return await session.WriteVideosAsync(segments, operation).ConfigureAwait(false);
                                }
                                catch
                                {
                                    session._unwrittenVideos = segments;
                                    throw;
                                }
                            },
                            steps: false
                        )
                    : null;
        }
    }
}
