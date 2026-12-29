// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.SessionTools;
using E2E.Engine;
using E2E.Internal;
using E2E.Mobile;
using E2E.Reports;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Session;

/// <summary>How a <see cref="SessionHost"/> finds the config, boots the engine, and reports.</summary>
internal sealed class SessionHostOptions
{
    /// <summary>The absolute path of the config a session loads, without evaluating it; the argument overrides the server's default.</summary>
    public required Func<string?, string> LocateConfig { get; init; }

    /// <summary>Loads the config at an absolute path fresh for each session, so an edited config applies without a restart.</summary>
    public Func<string, Task<E2EConfig>> LoadConfig { get; init; } = path => Task.Run(() => E2EConfig.Load(path));

    /// <summary>The config of a session opened with <c>engine</c>: one target on that engine, every other setting at its default (upstream's <c>loadEngineConfig</c>).</summary>
    public Func<EngineSession, Task<E2EConfig>>? LoadEngineConfig { get; init; }

    /// <summary>
    /// Runs one config load that registers the config's secrets, holding what anyone prints until it ends. Upstream's
    /// <c>withholdOutput</c>, which <c>e2e mcp</c> points at <c>SessionOutput.withholdDuring</c>.
    /// </summary>
    public Func<Func<Task<E2EConfig>>, Task<E2EConfig>> WithholdOutput { get; init; } = static load => load();

    /// <summary>
    /// Every secret value the process knows. .NET-only: upstream's <c>processSecrets</c> is a module global; the port hands the
    /// ledger in so <c>e2e mcp</c> redacts what user code prints with the same values the host registers.
    /// </summary>
    public SecretLedger? Secrets { get; init; }

    /// <summary>
    /// Creates the handle of one session: the target's, and whether the session shows its UI. A handle it returns is driven as it is and
    /// <see cref="CreateEngine"/> is not asked for that target. .NET-only: upstream's config holds the handle; the port's host builds an
    /// <see cref="IEngine"/> for a target that holds none.
    /// </summary>
    public Func<TargetConfig, bool, EngineHandle?>? CreateEngineHandle { get; init; }

    /// <summary>
    /// Creates the v2 engine of one session: the target's, and whether the session shows its UI. An engine it returns is driven as it is
    /// and <see cref="CreateEngineHandle"/> and <see cref="CreateEngine"/> are not asked for that target. .NET-only.
    /// </summary>
    public Func<TargetConfig, bool, IEngineDefinition?>? CreateEngineDefinition { get; init; }

    /// <summary>
    /// Creates the engine of one session in place of the engine the target's platform picks: the target's, and whether the session shows its
    /// UI. Null picks the platform's. .NET-only.
    /// </summary>
    public Func<TargetConfig, bool, IEngine>? CreateEngine { get; init; }

    /// <summary>Creates the device engine of a session whose <c>engine.options.device</c> names a hosted provider (<c>limrun</c> or <c>devflow</c>).</summary>
    public Func<TargetConfig, ProviderCall?, IEngineDefinition> CreateDeviceEngine { get; init; } =
        static (target, device) => device is null ? DeviceTargets.Create(target) : DeviceTargets.Create(target, device);

    /// <summary>Creates the web engine of a session whose <c>engine.options.browser</c> names a hosted browser provider (<c>kernel</c> or <c>testmu</c>).</summary>
    public Func<TargetConfig, ProviderCall, bool, IEngineDefinition> CreateBrowserEngine { get; init; } =
        BrowserTargets.Create;

    /// <summary>The credentials of the hosted device services the session may lease from, redacted wherever the server returns or logs text.</summary>
    public Func<IReadOnlyList<Secret>> Credentials { get; init; } = DeviceTargets.Credentials;

    /// <summary>Whether a session shows its UI when <c>open_session</c> does not say, from <c>--headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>The target every session opens on, from <c>--target</c>; a call may still name one.</summary>
    public string? DefaultTarget { get; init; }

    /// <summary>How many sessions may be open at once, from <c>--max-sessions</c>.</summary>
    public int MaxSessions { get; init; } = SessionHost.SessionBounds.Default;

    /// <summary>A session nobody has touched for this long is closed, so no browser is left behind.</summary>
    public TimeSpan Idle { get; init; } = SessionHost.SessionIdle;

    /// <summary>How long one session may live, whatever happens.</summary>
    public TimeSpan Ttl { get; init; } = SessionHost.SessionTtl;

    /// <summary>Logs a line for the operator and the client: <c>info</c>, <c>warning</c>, or <c>error</c>.</summary>
    public Action<string, string> Log { get; init; } = static (_, _) => { };

    /// <summary>
    /// Test seam (.NET-only): runs when a session's teardown ends, after its engine and app stopped; a throw fails the close,
    /// as upstream's <c>onSessionEnd</c> hook does. The port sends no telemetry, so it has no usage hook.
    /// </summary>
    public Action? OnSessionEnd { get; init; }

    /// <summary>Which gateway serves the sessions, for the phrasing of replies and errors (upstream's <c>gateway</c>).</summary>
    public SessionGateway Gateway { get; init; } = SessionGateway.Mcp;

    /// <summary>Told after a session finishes closing when no sessions remain admitted (upstream's <c>onEmpty</c>).</summary>
    public Action? OnEmpty { get; init; }

    /// <summary>Holds background work that outlived a cancelled call until it drains (upstream's <c>trackWork</c>).</summary>
    public Action<Task>? TrackWork { get; init; }
}

/// <summary>
/// The live sessions behind <c>e2e mcp</c>: each one a standalone attempt on one target, driven by a coding
/// agent through a fixed, four-tool surface. <c>open_session</c> loads the project's config and starts the
/// engine; <c>tools</c> renders the session's catalog; <c>call</c> runs one catalog tool by name;
/// <c>close_session</c> ends the attempt and disposes the engine. Several sessions may be open at once, up to the
/// server's limit, so parallel agents each drive their own browser. A call names its session by id, and may leave
/// it out only while one is open. The catalog is data, not registrations, so it follows the config and the
/// target without a restart and the client's tool list never changes. Only a test a session runs first
/// (<c>open_session {test}</c>) reads or writes the replay cache: nobody else asked it to record a test.
/// </summary>
internal class SessionHost : IDisposable
{
    /// <summary>Where an agent reads how to write a test, said in the server's instructions and every session's opening.</summary>
    public const string ReadWritingGuide = SessionHints.McpWritingGuide;

    /// <summary>How many sessions <c>e2e mcp --max-sessions</c> allows at once, each a browser or a device.</summary>
    public static readonly (int Min, int Max, int Default) SessionBounds = (1, 16, 4);

    /// <summary>A session nobody has touched for this long is closed.</summary>
    internal static readonly TimeSpan SessionIdle = TimeSpan.FromMinutes(30);

    /// <summary>How long one session may live.</summary>
    internal static readonly TimeSpan SessionTtl = TimeSpan.FromHours(4);

    /// <summary>How long the attempt outlives the session's lifetime, so a session that hit it is still closed in order.</summary>
    /// <summary>What sessions opened with <c>engine</c> claim as their config: they hold no secrets, so they share it whatever the engine.</summary>
    private const string EngineDefaults = "engine defaults, with no config file";

    private static readonly TimeSpan CloseGrace = TimeSpan.FromMinutes(1);

    private readonly SessionHostOptions _options;
    private readonly SessionHints _hints;
    private readonly SessionRegistry<LiveSession> _sessions;
    private readonly SecretLedger _secrets;

    /// <summary>Aborts every open still running once the server shuts down, so none leaves a browser behind.</summary>
    private readonly CancellationTokenSource _shutdown = new();

    public SessionHost(SessionHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _hints = SessionHints.For(options.Gateway);
        _secrets = options.Secrets ?? new SecretLedger();
        _sessions = new SessionRegistry<LiveSession>(options.MaxSessions, options.Gateway);
    }

    public bool IsOpen => _sessions.HasLive;

    /// <summary>True while any session is opening, live, or closing (upstream's <c>hasAny</c>).</summary>
    public bool HasAny => _sessions.HasAny;

    /// <summary>Whether <paramref name="id"/> names a currently live session.</summary>
    public bool IsLive(string id) => _sessions.IsLive(id);

    /// <summary>The gateway hints this host words its replies and errors with.</summary>
    internal SessionHints Hints => _hints;

    internal Func<string, string> Redact => _secrets.Redact;

    /// <summary>Captures the session identity before a call that may outlive its attachment (upstream's <c>sessionIdentity</c>).</summary>
    public (string Id, string Kind) SessionIdentity(string? session)
    {
        var live = _sessions.Resolve(session);
        return (live.Id, "standalone");
    }

    /// <summary>Snapshot of currently live sessions, in admission order (upstream's <c>list</c>).</summary>
    public virtual IReadOnlyList<SessionInfo> List()
    {
        return
        [
            .. _sessions
                .List()
                .Select(live => new SessionInfo(
                    live.Id,
                    "standalone",
                    live.TargetName,
                    live.Platform,
                    EngineInfoOf(live),
                    live.Headed,
                    live.Calls,
                    SessionInfoBuilder.Iso(live.OpenedAt),
                    SessionInfoBuilder.Iso(live.LastActivityAt),
                    live.OutputDir
                )),
        ];
    }

    /// <summary>
    /// Opens a session and returns its metadata and opening text: the summary, the catalog, and the line that names the first screen.
    /// <paramref name="cancellationToken"/> is the request's: a client that cancels it, or disconnects, aborts the open and what it started.
    /// </summary>
    public virtual Task<OpenSessionResult> OpenAsync(
        OpenSessionOptions options,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        var headed = options.Headed ?? _options.Headed;
        Task<OpenSessionResult> opening;
        try
        {
            OpenSessionSchema.Validate(options, _hints);
            opening = _sessions.AdmitAsync(id => OpenSessionAsync(id, options, headed, cancellationToken));
        }
        catch (Exception cause)
        {
            opening = Task.FromException<OpenSessionResult>(cause);
        }

        return FinishOpenAsync(opening);
    }

    private async Task<OpenSessionResult> FinishOpenAsync(Task<OpenSessionResult> opening)
    {
        try
        {
            return await opening.ConfigureAwait(false);
        }
        catch
        {
            if (!_sessions.HasAny)
            {
                _options.OnEmpty?.Invoke();
            }

            throw;
        }
    }

    /// <summary>Closes one session, the only one when <paramref name="session"/> is omitted, and returns what happened; a session already closing returns that close.</summary>
    public virtual async Task<SessionClose> CloseAsync(string reason, string? session = null)
    {
        if (session is null && !_sessions.HasLive)
        {
            return new SessionClose(false, "No session is open.");
        }

        try
        {
            return new SessionClose(
                true,
                await _sessions.CloseAsync(session, reason, live => TeardownAsync(live, reason)).ConfigureAwait(false)
            );
        }
        finally
        {
            if (!_sessions.HasAny)
            {
                _options.OnEmpty?.Invoke();
            }
        }
    }

    /// <summary>Closes every session, for a server that is shutting down; null when none was open.</summary>
    public async Task<string?> CloseAllAsync(string reason)
    {
        await _shutdown.CancelAsync().ConfigureAwait(false);
        try
        {
            // One session that fails to close still leaves the others to close.
            var summaries = await _sessions
                .CloseAllAsync(reason, live => TeardownOrReportAsync(live, reason))
                .ConfigureAwait(false);
            return summaries.Count == 0 ? null : string.Join('\n', summaries);
        }
        finally
        {
            // An open the shutdown cancelled leaves its cleanup in the pools, and the process must not exit before that cleanup stops what it started.
            await RunApps.DrainedAsync().ConfigureAwait(false);
        }
    }

    private async Task<string> TeardownOrReportAsync(LiveSession live, string reason)
    {
        try
        {
            return await TeardownAsync(live, reason).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A server that shuts down reports the failed close in its summary and closes the other sessions.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            return live.Session.Redactor.Redact(
                _secrets.Redact(
                    "Session " + live.Id + " did not close cleanly (" + reason + "): " + Tools.CodedMessage(cause)
                )
            );
        }
    }

    /// <summary>The session's catalog, or one tool's full contract, with the text that renders it (upstream's <c>catalog</c>).</summary>
    public CatalogInfo Catalog(string? session, string? tool)
    {
        var live = _sessions.Resolve(session);
        return SessionInfoBuilder.StandaloneCatalogInfo(
            live.Id,
            live.TargetName,
            live.Catalog,
            text => live.Session.Redactor.Redact(_secrets.Redact(text)),
            _hints,
            tool
        );
    }

    /// <summary>
    /// Runs one catalog tool inside the live session and returns its result with session metadata and, for a failure, its code and
    /// category. What comes back, a result or a failure, passes the session's secret ledger (upstream's <c>call</c>).
    /// </summary>
    public async Task<CallResultWithMeta> CallAsync(
        string? session,
        string name,
        JsonElement? args,
        CancellationToken cancellationToken
    )
    {
        var live = _sessions.Resolve(session);
        var tool = live.Catalog.Find(name)
            ?? throw Tools.UnavailableSessionTool(live.TargetName, live.Catalog, name, _hints.Gateway);
        CallToolResult result;
        string? errorCode = null;
        string? errorCategory = null;
        Touch(live);
        live.Calls++;
        var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, live.Abort.Token);
        var executionStarted = false;
        try
        {
            // One call at a time: the page is one thing, and a second call would act on a screen the first is changing.
            await live.Gate.WaitAsync(linked.Token).ConfigureAwait(false);
            var input = args is { ValueKind: JsonValueKind.Object } given ? given : Parse("{}");
            var execution = Task.Run(
                async () =>
                {
                    try
                    {
                        return await Tools
                            .InvokeToolAsync(name, tool, input, linked.Token, _hints.Gateway)
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        live.Gate.Release();
                        linked.Dispose();
                    }
                },
                CancellationToken.None
            );
            executionStarted = true;
            _options.TrackWork?.Invoke(execution);
            try
            {
                result = await execution.WaitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                // The caller hears of its cancellation at once; the command keeps draining behind the gate, holding output
                // until it settles, as upstream's interactive session does.
                (errorCode, errorCategory) = (EngineErrorCodes.Cancelled, "infrastructure");
                result = Tools.ErrorResult(
                    new InfrastructureException(EngineErrorCodes.Cancelled, "operation cancelled")
                );
            }
        }
#pragma warning disable CA1031 // A failure is a result the agent can react to, never a protocol error.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            (errorCode, errorCategory) = ClassifyCallFailure(cause);
            result = Tools.ErrorResult(cause);
        }
        finally
        {
            if (!executionStarted)
            {
                linked.Dispose();
            }
        }

        var redact = live.Session.Redactor.Redact;
        return new CallResultWithMeta(
            live.Id,
            live.OutputDir,
            Tools.RedactResult(result, text => redact(_secrets.Redact(text))),
            errorCode,
            errorCategory
        );
    }

    /// <summary>The code and category a failed call reports (upstream's <c>onActionFailed</c> classification).</summary>
    private static (string Code, string Category) ClassifyCallFailure(Exception cause)
    {
        if (cause is OperationCanceledException)
        {
            return (EngineErrorCodes.Cancelled, "infrastructure");
        }

        if (cause is ToolFailedException tool)
        {
            if (tool.Cause is { } inner and not ToolFailedException)
            {
                var classified = ErrorSerializer.Classify(inner);
                return (tool.Code ?? classified.Code, classified.Category);
            }

            return (tool.Code ?? "ERROR", "test");
        }

        var failure = ErrorSerializer.Classify(cause);
        return (failure.Code, failure.Category);
    }

    public void Dispose()
    {
        _shutdown.Dispose();
    }

    internal static CallToolResult RedactResult(CallToolResult result, Func<string, string> redact) =>
        Tools.RedactResult(result, redact);

    private static string? String(JsonElement args, string name)
    {
        return args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static EngineInfo EngineInfoOf(IEngine? engine, EngineHandle? handle, Engine<object>? definition) =>
        engine is not null ? new EngineInfo(engine.Name, engine.Version)
        : definition is not null ? new EngineInfo(definition.Name, definition.Version)
        : new EngineInfo(handle!.Name, handle.Version);

    private static EngineInfo EngineInfoOf(LiveSession live) => EngineInfoOf(live.Engine, live.Handle, live.Definition);

    private static string DescribeEngine(LiveSession live)
    {
        var info = EngineInfoOf(live);
        return info.Name + " " + info.Version;
    }

    // A v2 engine declares what it can do on the handle its session opened, so the open session is read for it.
    private static EngineCapabilities CapabilitiesOf(IEngine? engine, EngineHandle? handle, E2ESession? session) =>
        engine?.Capabilities
        ?? handle?.CapabilitiesOfMembers()
        ?? session?.TargetHandle.CapabilitiesOfMembers()
        ?? EngineCapabilities.None;

    private ConfigurationException NoNavigate(TargetConfig target) =>
        new(
            "INVALID_ARGUMENT",
            _hints.OpenName
                + ": path opens a page by navigating, and target \""
                + target.Name
                + "\"'s engine has no navigate"
        );

    private static InvalidOperationException NoVideo() => new("the session's engine declares no video recording");

    /// <summary>Logs a line for the operator and the client, redacted with every secret value the process knows.</summary>
    private void Log(string level, string message) => _options.Log(level, _secrets.Redact(message));

    private void ServiceNotice(string message, NoticeLevel level) =>
        Log(level == NoticeLevel.Warning ? "warning" : "info", "service: " + message);

    // Upstream's `ready` hook of the session's `ServicePool`.
    private void ServiceStarted(string name, TimeSpan duration) =>
        ServiceNotice(
            string.Create(CultureInfo.InvariantCulture, $"\"{name}\" started in {(long)duration.TotalMilliseconds} ms"),
            NoticeLevel.Info
        );

    private async Task<OpenSessionResult> OpenSessionAsync(
        string id,
        OpenSessionOptions options,
        bool headed,
        CancellationToken request
    )
    {
        // The config is claimed before it is read: a session on another config is refused while one is open.
        if (options.Test is not null && (options.Target is not null || options.Headed is not null))
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "target and headed do not apply with test: the test's own fixture picks its target and whether it shows its UI"
            );
        }

        var source = ConfigSourceOf(options);
        var configPath = source.File;
        _sessions.ClaimConfig(id, source.File is { } file ? "config " + file : EngineDefaults);
        var origin = source.File is { } located
            ? _hints.OriginConfig(located)
            : _hints.OriginEngine(source.Engine!.Engine.Package);
        // Known to the process before anything can fail with one, so an open failure is redacted like any other text, and before what the load printed is released.
        var config = await _options
            .WithholdOutput(async () =>
            {
                var loaded = source.File is { } path
                    ? await _options.LoadConfig(path).ConfigureAwait(false)
                    : await (
                        _options.LoadEngineConfig
                        ?? throw new ConfigurationException(
                            "INVALID_ARGUMENT",
                            _hints.OpenName + ": this server opens no session without a config file"
                        )
                    )(source.Engine!)
                        .ConfigureAwait(false);
                _secrets.Add(loaded.AllSecrets);
                _secrets.Add(_options.Credentials());
                return loaded;
            })
            .ConfigureAwait(false);
        var secrets = config.AllSecrets;
        var target = ResolveTarget(config, options.Target, source.File is not null);
        if (options.Path is not null && string.IsNullOrEmpty(target.App.Url) && target.App.Service is null)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                _hints.OpenName
                    + ": path opens a page of the app URL, and target \""
                    + target.Name
                    + "\" declares no app.url"
            );
        }

        var abort = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, request);
        StandaloneAttempt? attempt = null;
        // The lines the target's worker logs while the pinned app opens: how it opened, which only the engine knows.
        var opened = new List<string>();
        var openingApp = false;
        IAppProcesses? apps = null;
        IAppProcesses? testHold = null;
        IAppProcesses? releaseTestHold = null;
        ServiceValues? openedServices = null;
        SessionTests.TestAssembly? loadedTests = null;
        try
        {
            abort.Token.ThrowIfCancellationRequested();
            IEngine? engine = null;
            // A target that holds an engine handle is driven as it is, as upstream drives every engine: no IEngine stands in for it.
            // An engine of contract v2 the target declares is driven as it is too, with no handle in between.
            var definition =
                source.Engine is null && target.Engine is { } declaredEngine
                    ? EngineDefinitions.Of(declaredEngine)
                    : null;
            var handle = source.Engine is null && definition is null ? target.EngineHandle : null;
            if (definition is not null)
            {
                TargetApps.CheckTargetApp(target, definition);
            }
            else if (handle is not null)
            {
                TargetApps.CheckTargetApp(target, handle);
            }

            SessionTestOutcome? ran = null;
            var elapsed = TimeSpan.Zero;
            var declared = target;
            if (options.Test is { } testName)
            {
                // The test runs in this process, on the engine and session its own fixture builds; its session is handed over instead of disposed.
                var assembly = config.TestAssembly
                    ?? throw new ConfigurationException(
                        "INVALID_CONFIG",
                        _hints.OpenName + " {test} needs \"testAssembly\" (the built test assembly) in " + configPath
                    );
                // Collected again each open: a test rebuilt since the last open runs as it is now. Unloaded once the session closes.
                loadedTests = SessionTests.Load(assembly);
                var (tests, runner) = loadedTests;
                testName = SessionTests.SelectOne(runner, tests, testName, assembly);

                // The host holds the config's services for the test, as for any session: the test's fixture
                // takes them instead of starting its own.
                var testAcquisition = await RunApps
                    .AcquireAsync(config, target, ServiceNotice, abort.Token, serviceReady: ServiceStarted)
                    .ConfigureAwait(false);
                var hostTarget = testAcquisition.Target;
                testHold = testAcquisition.Processes;
                apps = testHold;
                var started = Stopwatch.StartNew();
                ran = await runner
                    .RunAsync(tests, testName, abort.Token, config, hostTarget, testAcquisition.Services)
                    .ConfigureAwait(false)
                    ?? throw new ConfigurationException(
                        "NO_TESTS",
                        "no test named \""
                            + testName
                            + "\" in "
                            + assembly
                            + " ran with an E2E session (a test whose set-up failed before the session started has none); use the full name, Namespace.Class.Method"
                    );
                elapsed = started.Elapsed;
                if (
                    ran.Session is { } ranSession
                    && (
                        ran.Engine is not null
                        || ran.Handle is not null
                        || ran.Definition is not null
                        || handle is not null
                        || definition is not null
                    )
                )
                {
                    engine = ran.Engine;
                    // The session the test handed over runs the handle its fixture built, in place of the target's own when it has one.
                    handle = ran.Handle ?? handle;
                    definition = ran.Definition ?? definition;
                    apps = testHold;
                    var liveRun = ran.Run;
                    var unload = loadedTests;
                    attempt = new StandaloneAttempt(ranSession, async () =>
                        await CloseRanAsync(ranSession, liveRun, unload).ConfigureAwait(false)
                    );
                    if (CapabilitiesOf(engine, handle, ranSession).HasFlag(EngineCapabilities.PinnedApp))
                    {
                        _sessions.ClaimEngine(id, target.Name);
                    }
                }
                else
                {
                    // No session holds the test's load context: it goes now.
                    loadedTests.Dispose();
                    loadedTests = null;
                    // Released once the session below holds the services again (the pool keeps them running meanwhile).
                    releaseTestHold = testHold;
                    apps = null;
                }
            }

            // A test that never started a session (its beforeAll failed) leaves none: the session opens on the app as a fresh one does.
            if (attempt is null)
            {
                // A definition factory stands in for CreateEngine: it is asked where the engine would be built, never for a hosted provider's engine.
                if (
                    handle is null
                    && definition is null
                    && (
                        source.Engine is not { } definitionEngine
                        || (
                            Config.DeviceProviderOf(definitionEngine.Engine, _hints.Gateway) is null
                            && Config.BrowserProviderOf(definitionEngine.Engine, _hints.Gateway) is null
                        )
                    )
                    && _options.CreateEngineDefinition?.Invoke(target, headed) is { } madeDefinition
                )
                {
                    definition = EngineDefinitions.Of(madeDefinition);
                    TargetApps.CheckTargetApp(target, definition);
                    ResolvedConfig.CheckEngineSecrets(
                        [
                            new ResolvedTarget(
                                target.Name,
                                target.Platform,
                                target.App,
                                new ResolvedEngine(
                                    madeDefinition.Name,
                                    new HashSet<string>(),
                                    madeDefinition.Secrets,
                                    null,
                                    null
                                )
                            ),
                        ],
                        config.Secrets,
                        config.Credentials
                    );
                }

                // A handle factory stands in for CreateEngine: it is asked where the engine would be built, never for a hosted provider's engine.
                if (
                    handle is null
                    && definition is null
                    && (
                        source.Engine is not { } namedEngine
                        || (
                            Config.DeviceProviderOf(namedEngine.Engine, _hints.Gateway) is null
                            && Config.BrowserProviderOf(namedEngine.Engine, _hints.Gateway) is null
                        )
                    )
                    && _options.CreateEngineHandle?.Invoke(target, headed) is { } made
                )
                {
                    handle = made;
                    TargetApps.CheckTargetApp(target, handle);
                    // A factory handle is no config target, so the resolve that checks a held handle's secrets never sees it: check it here.
                    ResolvedConfig.CheckEngineSecrets(
                        [
                            new ResolvedTarget(
                                target.Name,
                                target.Platform,
                                target.App,
                                new ResolvedEngine(
                                    made.Name,
                                    made.Capabilities,
                                    made.Secrets,
                                    made.Isolation,
                                    made.Fixtures?.Keys.ToList()
                                ),
                                made
                            ),
                        ],
                        config.Secrets,
                        config.Credentials
                    );
                }

                // A windows target no handle factory and no injected engine factory serves runs on the v2 engine of E2E.WinApp.
                if (
                    handle is null
                    && definition is null
                    && _options.CreateEngine is null
                    && target is { Engine: null, EngineHandle: null, Platform: "windows" }
                )
                {
                    definition = EngineDefinitions.Of(
                        WindowsTargets.Create(
                            target,
                            physicalInput: source.Engine is { } windows && Config.WindowsPhysicalInputOf(windows.Engine)
                        )
                    );
                    TargetApps.CheckTargetApp(target, definition);
                }

                // A macos target, or a session that asks for desktop options, runs on the v2 engine of E2E.Desktop.
                if (handle is null && definition is null)
                {
                    var desktopOptions = source.Engine is { } desktop ? Config.DesktopOptionsOf(desktop.Engine) : null;
                    if (
                        desktopOptions is not null
                        || (
                            _options.CreateEngine is null
                            && target is { Engine: null, EngineHandle: null, Platform: "macos" }
                        )
                    )
                    {
                        definition = EngineDefinitions.Of(
                            desktopOptions is null
                                ? MacosTargets.Create(target)
                                : MacosTargets.Create(target, desktopOptions)
                        );
                        TargetApps.CheckTargetApp(target, definition);
                    }
                }

                // An ios or android target, and one whose engine names a hosted device provider, runs on the v2 engine of E2E.Mobile.
                var provider = source.Engine is { } named
                    ? Config.DeviceProviderOf(named.Engine, _hints.Gateway)
                    : null;
                if (
                    handle is null
                    && definition is null
                    && (
                        provider is not null
                        || (
                            _options.CreateEngine is null
                            && target is { Engine: null, EngineHandle: null, Platform: "ios" or "android" }
                        )
                    )
                )
                {
                    definition = EngineDefinitions.Of(_options.CreateDeviceEngine(target, provider));
                    TargetApps.CheckTargetApp(target, definition);
                }

                // A web target, and one whose engine names a hosted browser provider, runs on the v2 web engine.
                if (handle is null && definition is null)
                {
                    var browser = source.Engine is { } hosted
                        ? Config.BrowserProviderOf(hosted.Engine, _hints.Gateway)
                        : null;
                    if (browser is not null)
                    {
                        definition = EngineDefinitions.Of(_options.CreateBrowserEngine(target, browser, !headed));
                        TargetApps.CheckTargetApp(target, definition);
                    }
                    else if (_options.CreateEngine is null)
                    {
                        definition = EngineDefinitions.Of(TargetEngines.Create(target, !headed));
                    }
                }

                engine = handle is not null || definition is not null ? null : _options.CreateEngine!(target, headed);
                // A v2 engine's capabilities are known once its session is open, where the claim is made below; a device target is known to
                // run one app, so it is claimed before its services and device are.
                if (
                    definition is null
                        ? CapabilitiesOf(engine, handle, null).HasFlag(EngineCapabilities.PinnedApp)
                        : definition.Platform is "ios" or "android"
                )
                {
                    _sessions.ClaimEngine(id, target.Name);
                }

                // The target's services start before the session opens, and a served app's URL is the service's.
                var acquisition = await RunApps
                    .AcquireAsync(config, target, ServiceNotice, abort.Token, serviceReady: ServiceStarted)
                    .ConfigureAwait(false);
                (target, apps) = acquisition;
                var sessionServices = acquisition.Services;
                openedServices = sessionServices;
                if (releaseTestHold is not null)
                {
                    await releaseTestHold.StopAsync(_ => { }).ConfigureAwait(false);
                    releaseTestHold = null;
                    testHold = null;
                }
                attempt = await Standalone
                    .OpenAttemptAsync(
                        new E2ESessionOptions
                        {
                            Engine = engine,
                            EngineHandle = handle,
                            Definition = definition,
                            Services = sessionServices,
                            Registry = config.Secrets,
                            Config = HostTestFilters.Resolve(config, [], target: target),
                            BaseUrl = target.App.Url,
                            // What a handle or v2 engine is started with: its base URL, as the runner's gets it.
                            HookApp = engine is null
                                ? TargetApps.EngineAppInfoOf(
                                    TargetApps.ResolveTargetApp(
                                        target.Name,
                                        target.App,
                                        environment: target.Environment
                                    )
                                )
                                : null,
                            BasicAuth = target.App.BasicAuth,
                            Permissions = target.App.Permissions,
                            AllPermissions = target.App.AllPermissions,
                            ProjectRoot = config.ProjectRoot,
                            TargetName = target.Name,
                            Cache = null,
                            CacheEnabled = false,
                            CacheMode = CacheMode.Off,
                            TestTitle = "e2e mcp session " + id,
                            TestTimeout = _options.Ttl + CloseGrace,
                            LaunchTimeout = config.LaunchTimeout,
                            CleanupTimeout = config.CleanupTimeout,
                            ActionTimeout = config.ActionTimeout,
                            AssertionTimeout = config.AssertionTimeout,
                            OnNotice = line =>
                            {
                                if (Volatile.Read(ref openingApp))
                                {
                                    lock (opened)
                                    {
                                        opened.Add(line);
                                    }
                                }
                            },

                            // An MCP session writes no trace page: the agent that drives it reads each answer as it comes.
                            Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
                        },
                        abort.Token
                    )
                    .ConfigureAwait(false);
            }

            var session = attempt.Session;
            if (
                definition is not null
                && ran is null
                && CapabilitiesOf(null, null, session).HasFlag(EngineCapabilities.PinnedApp)
            )
            {
                _sessions.ClaimEngine(id, target.Name);
            }

            // Every configured secret is a step secret: type_secret can fill it, and every output shows its name.
            session.Remember(secrets);

            // When opening a path on a target without app.url (a device deep link), launch any pinned app first, as a test's app.open() launches it.
            // The launch is bounded by the session's time limit (App links it) and by abort, as upstream bounds it by the attempt's timeout and signal.
            var openedApp = false;
            if (ran is null && string.IsNullOrEmpty(target.App.Url) && options.Path is not null)
            {
                if (CapabilitiesOf(engine, handle, session).HasFlag(EngineCapabilities.PinnedApp))
                {
                    throw NoNavigate(target);
                }

                Volatile.Write(ref openingApp, true);
                try
                {
                    openedApp = await session.App.OpenInitialAsync(abort.Token).ConfigureAwait(false);
                }
                finally
                {
                    Volatile.Write(ref openingApp, false);
                }
            }

            var attemptDir = session.App.ArtifactsDir ?? config.ProjectRoot;
            var now = DateTimeOffset.UtcNow;
            var live = new LiveSession(
                id,
                target.Name,
                origin,
                headed,
                engine,
                handle,
                definition,
                attempt,
                abort,
                apps!
            )
            {
                Platform = target.Platform,
                OutputDir = config.Output,
                OpenedAt = now,
                LastActivityAt = now,
                TestFailure = ran?.Failure,
                Teardown = ran?.Teardown,
                Opened = opened,
                OpenedApp = openedApp,
                CleanupTimeout = config.CleanupTimeout,
                ScreenshotsDir = Path.Combine(OutputLayout.Of(config.Output).Results, "mcp", id),
            };
            // The video hooks are the ones the target session declares (upstream's artifacts.startVideo).
            var artifacts = session.TargetSession.Artifacts;
            live.Recorder = !live.Capabilities.HasFlag(EngineCapabilities.Video)
                ? null
                : new SessionRecorder(
                    token => (artifacts.StartVideo ?? throw NoVideo())(OperationContext.Agent with { Signal = token }),
                    token => (artifacts.StopVideo ?? throw NoVideo())(OperationContext.Agent with { Signal = token }),
                    attemptDir,
                    OutputLayout.Of(config.Output).Videos(id),
                    config.CleanupTimeout,
                    () => live.SecretFilled,
                    _hints.CloseName
                );
            live.Catalog = SessionCatalog.Create(
                live,
                live.Capabilities,
                [.. secrets.Select(secret => secret.Name)],
                config.ProjectRoot,
                attemptDir,
                Uri.TryCreate(target.App.Url, UriKind.Absolute, out var appBase) ? appBase : null,
                live.Recorder,
                ran?.TestName,
                new TestLineFills(
                    [
                        .. config.Credentials.Values.Select(credential => new TestLineCredential(
                            credential.Name,
                            credential.Username,
                            credential.Password.Name
                        )),
                    ],
                    [.. config.Secrets.Names]
                ),
                session.TargetSession.Actions,
                session.TargetSession.PointerActions,
                session.TargetHandle.Keyboard?.Dismiss is not null,
                config.Agent.ToolFactories is { } factories
                    ? ResolvedAgent
                        .ResolveAgentTools(
                            config.AgentNames[0],
                            config.Agent.Tools,
                            factories,
                            session.Context.Services
                        )
                        .Tools
                    : config.Agent.Tools,
                target.Platform,
                message => Log("warning", message),
                [.. secrets.Select(secret => new ExecutorSecret(secret.Name, secret.Purpose))],
                hasAgent: config.Agent.HasModel || config.Agent.Executor is not null,
                gateway: _hints.Gateway
            );

            // The app as the session resolved it: the declared URL or the service's, named by the engine that opened it, read back from that
            // engine as it stands now (a test may have replaced it).
            var appIdentity =
                definition is not null
                    ? TargetApps.ResolveTargetIdentity(
                        target.Name,
                        definition,
                        config.ProjectRoot,
                        target.AppIdentity,
                        target.App
                    )
                : handle is not null
                    ? TargetApps.ResolveTargetIdentity(
                        target.Name,
                        handle,
                        config.ProjectRoot,
                        target.AppIdentity,
                        target.App
                    )
                : engine is not null
                    ? TargetApps.ResolveTargetIdentity(
                        target.Name,
                        engine,
                        config.ProjectRoot,
                        target.AppIdentity,
                        target.App
                    )
                : target.AppIdentity;
            var app = TargetApps.ResolveTargetApp(
                target.Name,
                // A served app has its URL on the opened target alone.
                declared.App.Service
                    is null
                    ? declared.App
                    : target.App,
                appIdentity,
                environment: target.Environment
            );
            var text = OpeningText(
                live,
                target,
                app,
                config,
                session.Context.Services,
                ran is not null,
                await FirstScreenAsync(
                        live,
                        target,
                        ran is not null,
                        options.Path,
                        active => Volatile.Write(ref openingApp, active),
                        abort.Token
                    )
                    .ConfigureAwait(false)
            );
            if (ran is not null)
            {
                text =
                    TestOutcome.Describe(
                        ran.TestName,
                        ran.Failure,
                        elapsed,
                        session.StepRecords,
                        session.Evidence,
                        session.Redactor.Redact,
                        config.ProjectRoot,
                        ran.Phase,
                        ran.Secondary,
                        ran.ExpectedFailure,
                        _hints.Gateway
                    )
                    + "\n"
                    + text;
            }

            // A first screen that came back despite the cancel must not become a live session nobody asked for.
            abort.Token.ThrowIfCancellationRequested();
            live.Lifetime = new Timer(
                _ =>
                    EndOnItsOwn(
                        live,
                        "the session reached its time limit of "
                            + Math.Round(_options.Ttl.TotalMinutes).ToString(CultureInfo.InvariantCulture)
                            + " minutes"
                    ),
                null,
                _options.Ttl,
                Timeout.InfiniteTimeSpan
            );
            _sessions.Activate(live);
            Touch(live);
            return new OpenSessionResult(
                id,
                target.Name,
                target.Platform,
                EngineInfoOf(live),
                headed,
                config.Output,
                text
            );
        }
        catch (Exception cause)
        {
            if (attempt is null)
            {
                // A test the caller cancelled may still be running in this assembly: it unloads once the turns queued so far have settled.
                if (loadedTests is { } unloaded)
                {
                    _ = SessionHandover.Drained.ContinueWith(
                        _ => unloaded.Dispose(),
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default
                    );
                }
            }
            else
            {
                await DisposeQuietlyAsync(attempt, failure =>
                        Log("warning", "closing the session that failed to open also failed: " + failure)
                    )
                    .ConfigureAwait(false);
            }

            if (releaseTestHold is not null)
            {
                await releaseTestHold.StopAsync(_ => { }).ConfigureAwait(false);
            }

            if (apps is not null)
            {
                await apps.StopAsync(failure =>
                        Log(
                            "warning",
                            "stopping the services of the session that failed to open also failed: " + failure.Message
                        )
                    )
                    .ConfigureAwait(false);
            }

            var cancelled = abort.IsCancellationRequested;
            abort.Dispose();
            if (cancelled && cause is OperationCanceledException)
            {
                throw new InfrastructureException(
                    EngineErrorCodes.Cancelled,
                    "opening session " + id + " was cancelled",
                    cause
                );
            }

            throw;
        }
    }

    /// <summary>Disposes the session a test left open; the failures come back as a list, as a standalone attempt's close does.</summary>
    private static async Task<IReadOnlyList<Exception>> CloseRanAsync(
        E2ESession session,
        LiveRun? run,
        SessionTests.TestAssembly? tests
    )
    {
        // What the test left rejected lands now; it is reported once, with the close's own failures.
        List<Exception> failures = [];
        try
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The close reports it.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            failures.Add(cause);
        }
        finally
        {
            // The test's load context goes with its session: the next open collects the test again.
            tests?.Dispose();
        }

        if (run is not null)
        {
            failures.InsertRange(0, run.End());
        }

        return failures;
    }

    private static IEnumerable<Exception> CleanupFailures(Exception cause)
    {
        if (cause is AggregateException aggregate)
        {
            foreach (var member in aggregate.InnerExceptions.SelectMany(CleanupFailures))
            {
                yield return member;
            }
        }
        else
        {
            yield return cause;
        }
    }

    private async Task<string> TeardownAsync(LiveSession live, string reason)
    {
        try
        {
            // Cancels the call in flight, if any, so it does not hold the engine the dispose is about to close; a command that
            // ignores its signal still drains before the engine is disposed (upstream's commands.close).
            await live.Abort.CancelAsync().ConfigureAwait(false);
            live.StopTimers();
            await live.Gate.WaitAsync().ConfigureAwait(false);
            live.Gate.Release();
            var lines = new List<string>
            {
                "Session "
                    + live.Id
                    + " closed ("
                    + reason
                    + "); "
                    + live.Calls.ToString(CultureInfo.InvariantCulture)
                    + " tool calls ran.",
            };

            // A recording still running is saved before the engine goes, and the close says where it went or why it was lost.
            if (live.Recorder is { } recorder)
            {
                try
                {
                    using var settle = new CancellationTokenSource(live.CleanupTimeout);
                    if (await recorder.StopAsync(settle.Token).ConfigureAwait(false) is { } recording)
                    {
                        lines.Add(SessionRecorder.Describe(recording));
                    }
                }
#pragma warning disable CA1031 // A recording that cannot be saved is reported to the agent, never thrown past the close.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    lines.Add("The running recording could not be saved: " + Tools.CodedMessage(cause));
                }
            }

            // Deferred teardown runs while the attempt is still open, so its hooks keep an active attempt token and replay state finalizes with its outcome.
            List<Exception> failures = [];
            if (live.Teardown is { } teardown)
            {
                try
                {
                    failures.AddRange(await teardown.RunAsync().ConfigureAwait(false));
                }
#pragma warning disable CA1031 // The close reports it.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    failures.Add(cause);
                }
            }

            var effectiveFailure = live.TestFailure;
            if (effectiveFailure is null && failures.Count > 0)
            {
                effectiveFailure = failures[0] is TeardownFailure { InnerException: { } cause } ? cause : failures[0];
                live.Session.FailurePhase = "afterEach";
            }

            try
            {
                live.Session.Complete(effectiveFailure);
                await live.Attempt.DisposeAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A failed cleanup is reported to the agent, never thrown past the close.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                failures.AddRange(CleanupFailures(cause));
            }

            foreach (var failure in failures)
            {
                var hook = failure is TeardownFailure { Phase: "afterEach" or "afterAll" } phased
                    ? $" ({phased.Phase})"
                    : string.Empty;
                lines.Add($"Cleanup{hook}: " + Tools.CodedMessage(failure));
            }

            // A service stops with the last session that holds it, after the engine is done with it.
            await live
                .Apps.StopAsync(failure => lines.Add("Cleanup: " + Tools.CodedMessage(failure)))
                .ConfigureAwait(false);
            live.Abort.Dispose();
            live.Recorder?.Dispose();

            // Redacted here, not only at the tool boundary: CloseAllAsync writes it to stderr.
            return live.Session.Redactor.Redact(_secrets.Redact(string.Join('\n', lines)));
        }
        finally
        {
            _options.OnSessionEnd?.Invoke();
        }
    }

    private static async Task DisposeQuietlyAsync(StandaloneAttempt attempt, Action<string> failed)
    {
        try
        {
            attempt.Session.Complete();
            await attempt.DisposeAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The open already failed; its own error is the one to report, and this one goes to the log: a hosted device may still be billing.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            failed(Tools.CodedMessage(cause));
        }
    }

    /// <summary>Closes a live session that ended without a close_session: it sat idle, or reached its limit.</summary>
    private void EndOnItsOwn(LiveSession live, string why)
    {
        if (!_sessions.IsLive(live.Id))
        {
            return;
        }

        Log("warning", "session " + live.Id + " ended: " + why);
        _ = CloseAsync(why, live.Id)
            .ContinueWith(
                task =>
                    Log(
                        "error",
                        "closing session "
                            + live.Id
                            + " failed: "
                            + Tools.CodedMessage(task.Exception!.GetBaseException())
                    ),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
    }

    private void Touch(LiveSession live)
    {
        live.LastActivityAt = DateTimeOffset.UtcNow;
        // A call that finishes after the close must not leave a timer behind.
        if (live.Abort.IsCancellationRequested)
        {
            return;
        }

        live.Idle?.Dispose();
        live.Idle = new Timer(
            _ =>
                EndOnItsOwn(
                    live,
                    "idle for "
                        + Math.Round(_options.Idle.TotalMinutes).ToString(CultureInfo.InvariantCulture)
                        + " minutes"
                ),
            null,
            _options.Idle,
            Timeout.InfiniteTimeSpan
        );
    }

    /// <summary>
    /// <paramref name="text"/> without the credentials, query strings, and fragments of <paramref name="path"/> or of any URL it quotes,
    /// or <c>navigation failed</c> when a query or fragment is still left. Upstream's <c>scrub</c> in the <c>open_session</c> handler of
    /// <c>mcp/session.ts</c>,.
    /// </summary>
    internal static string ScrubOpening(string text, string path, string? baseHref, string shown)
    {
        var rawLabel = Urls.NavigationLabel(path, baseHref);
        var trimmedUrl = path.Trim();
        var cleaned = text;
        if (trimmedUrl.Length > 1 && rawLabel != trimmedUrl)
        {
            cleaned = ReplaceUrlSpan(cleaned, trimmedUrl, shown);
        }

        if (path.Length > 1 && path != trimmedUrl && rawLabel != path)
        {
            cleaned = ReplaceUrlSpan(cleaned, path, shown);
        }

        cleaned = Urls.RedactUrlsInText(cleaned);
        return Urls.HasResidualSensitiveUrl(cleaned) ? "navigation failed" : cleaned;
    }

    private static string ReplaceUrlSpan(string text, string needle, string replacement)
    {
        var output = new StringBuilder();
        var cursor = 0;
        while (cursor < text.Length)
        {
            var index = text.IndexOf(needle, cursor, StringComparison.Ordinal);
            if (index == -1)
            {
                break;
            }

            // Consume any trailing URL-continuation characters (`;session=SECRET`, `&session=SECRET`) while leaving enclosing quotes, brackets, and punctuation.
            var end = index + needle.Length;
            while (end < text.Length && !(char.IsWhiteSpace(text[end]) || text[end] is '"' or '<' or '>'))
            {
                end++;
            }

            while (
                end > index + needle.Length
                && text[end - 1] is ')' or ',' or '.' or ';' or ':' or '!' or '?' or '\'' or '`' or ']' or '}'
            )
            {
                end--;
            }

            output.Append(text, cursor, index - cursor).Append(replacement);
            cursor = end;
        }

        return cursor == 0 ? text : output.Append(text, cursor, text.Length - cursor).ToString();
    }

    /// <summary>
    /// Opens the app the way a test's first <c>App.OpenAsync()</c> does (<see cref="App.OpenInitialAsync"/>: the URL the target declares, or the app a
    /// device pins), then observes. A path opens a page by navigating instead. A target with nothing to open says so. Upstream's <c>firstScreen</c>.
    /// </summary>
    private async Task<string> FirstScreenAsync(
        LiveSession live,
        TargetConfig target,
        bool testRan,
        string? path,
        Action<bool> setOpening,
        CancellationToken token
    )
    {
        var agent = live.Session.Agent;
        var opening = "";
        var url = path ?? target.App.Url;
        // What a failure names of the page: its label, which carries no credential, query, or fragment (upstream's `shown`).
        var shown = Urls.NavigationLabel(url, target.App.Url) is { Length: > 0 } label ? label : "the app";
        if (!testRan && path is not null && live.Capabilities.HasFlag(EngineCapabilities.PinnedApp))
        {
            throw NoNavigate(target);
        }

        // A test that ran opened the app itself, and the session's test lines continue it.
        if (!testRan && path is not null)
        {
            try
            {
                var navigated = await agent
                    .RunToolAsync(
                        "navigate",
                        Parse(JsonSerializer.Serialize(new { url = path })),
                        token,
                        live.Catalog.Screen
                    )
                    .ConfigureAwait(false);
                if (!navigated.Succeeded)
                {
                    opening =
                        "Opening "
                        + shown
                        + " failed: "
                        + ScrubOpening(
                            navigated.Error is null ? navigated.Content : navigated.Code + ": " + navigated.Error,
                            url!,
                            target.App.Url,
                            shown
                        )
                        + "\nUse navigate once the app is reachable.\n";
                }
                else
                {
                    live.Catalog.Lines.Opened(path);
                }
            }
            catch (E2EException cause)
            {
                opening =
                    "Opening "
                    + shown
                    + " failed: "
                    + ScrubOpening(Tools.CodedMessage(cause), url!, target.App.Url, shown)
                    + "\nUse navigate once the app is reachable.\n";
            }
        }
        else if (!testRan)
        {
            bool opened;
            setOpening(true);
            try
            {
                opened = await live.Session.App.OpenInitialAsync(token).ConfigureAwait(false);
            }
            catch (E2EException cause) when (!string.IsNullOrEmpty(target.App.Url))
            {
                // The app is down: the session still opens, and the agent navigates once it is reachable.
                opened = false;
                opening =
                    "Opening "
                    + shown
                    + " failed: "
                    + ScrubOpening(Tools.CodedMessage(cause), url!, target.App.Url, shown)
                    + "\nUse navigate once the app is reachable.\n";
            }
            finally
            {
                setOpening(false);
            }

            if (opened)
            {
                live.OpenedApp = true;
                live.Catalog.Lines.Opened();
            }
            else if (opening.Length == 0)
            {
                return "No screen to show: target \""
                    + target.Name
                    + "\" has no app.url and its engine launches no pinned app, so nothing is open yet.";
            }
        }

        // The screen a test stopped on is the one to show; a test that failed before it opened the app left none.
        if (testRan)
        {
            try
            {
                return Tools.FirstScreenLine(
                    live.Catalog.Screen,
                    await agent.ObserveScreenAsync(token).ConfigureAwait(false),
                    _hints.Gateway
                );
            }
            catch (E2EException cause)
            {
                return "No screen to show: " + cause.Message;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                // A session whose test timed out has its own token cancelled: it shows nothing, and the open goes on.
                return "No screen to show: the session's test timed out";
            }
        }

        return opening
            + Tools.FirstScreenLine(
                live.Catalog.Screen,
                await agent.ObserveScreenAsync(token).ConfigureAwait(false),
                _hints.Gateway
            );
    }

    private string OpeningText(
        LiveSession live,
        TargetConfig target,
        ResolvedApp app,
        E2EConfig config,
        ServiceValues services,
        bool testRan,
        string screen
    )
    {
        var lines = new List<string>
        {
            "Session "
                + live.Id
                + " open on target \""
                + target.Name
                + "\" (platform "
                + target.Platform
                + ", engine "
                + DescribeEngine(live)
                + "), "
                + (live.Headed ? "headed" : "headless")
                + "; "
                + live.Origin,
        };
        // A target's appIdentity is the config's own text, which may hold a secret (upstream redacts the app lines).
        lines.AddRange(
            AppLines
                .For(
                    app,
                    live.OpenedApp || (testRan && live.Capabilities.HasFlag(EngineCapabilities.PinnedApp)),
                    [.. services.Keys],
                    live.Opened,
                    target.App.ServedBy
                )
                .Select(line => live.Session.Redactor.Redact(_secrets.Redact(line)))
        );

        if (config.Credentials.Count > 0)
        {
            var described = config.Credentials.Values.Select(credential =>
                "\""
                + credential.Name
                + "\" (username "
                + JsonSerializer.Serialize(credential.Username)
                + ", password secret \""
                + credential.Password.Name
                + "\")"
            );
            lines.Add(
                "Credentials: "
                    + string.Join(", ", described)
                    + ". Type the username with type; fill the password with type_secret and its password secret's name."
            );
        }

        var names = config.Secrets.Names.ToList();
        if (names.Count > 0)
        {
            lines.Add(
                "Secrets: "
                    + string.Join(", ", names.Select(name => "\"" + name + "\""))
                    + ". Fill one into any input with type_secret and its name; you never see the value."
            );
        }

        lines.Add(_hints.PassSession(live.Id));
        lines.Add(
            "Tools (run one with "
                + _hints.CallSyntax
                + "; "
                + _hints.ToolDetailExample(null)
                + " shows a tool's arguments):"
        );
        lines.AddRange(CatalogLines(live));
        lines.Add(
            "Node ids (#id in observe) are valid only for the newest observation. Every action prints the test line that repeats it. "
                + _hints.CloseWhenDone
        );
        lines.Add(_hints.WritingGuide);
        return string.Join('\n', lines) + "\n\n" + screen;
    }

    private IEnumerable<string> CatalogLines(LiveSession live)
    {
        var redact = live.Session.Redactor.Redact;
        return live.Catalog.Entries.Select(pair =>
            Tools.CatalogLine(pair.Key, pair.Value, live.Catalog.ReadOnly.Contains(pair.Key), text =>
                redact(_secrets.Redact(text))
            )
        );
    }

    /// <summary>
    /// The project's config file, or the engine the call names for a project without one. Naming an engine excludes what only a config file
    /// gives: a path to one, a target of it, a test it discovers (upstream's <c>configSource</c>).
    /// </summary>
    private ConfigSource ConfigSourceOf(OpenSessionOptions options)
    {
        if (options.Engine is not { } engine)
        {
            if (options.App is not null)
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    _hints.OpenName
                        + ": "
                        + _hints.ArgName("app")
                        + " describes the session "
                        + _hints.ArgName("engine")
                        + " opens; pass "
                        + _hints.ArgName("engine")
                        + " with it, or leave it out"
                );
            }

            return new ConfigSource(_options.LocateConfig(options.Config), null);
        }

        var needsConfig =
            options.Config is not null ? "config"
            : options.Target is not null ? "target"
            : options.Test is not null ? "test"
            : null;
        if (needsConfig is not null)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                _hints.OpenName
                    + ": "
                    + _hints.ArgName(needsConfig)
                    + " names part of a config file, and "
                    + _hints.ArgName("engine")
                    + " opens a session without one; pass one or the other"
            );
        }

        return new ConfigSource(null, new EngineSession(engine, options.App));
    }

    private TargetConfig ResolveTarget(E2EConfig config, string? requested, bool fromFile)
    {
        // An engine session has one target, whatever --target names in a config.
        return SelectTarget.Select(
            config.Targets,
            fromFile ? requested ?? _options.DefaultTarget : null,
            _hints.TargetHint
        );
    }

    /// <summary>Where a session's config comes from: the project's file, or the engine the call names (upstream's <c>ConfigSource</c>).</summary>
    private sealed record ConfigSource(string? File, EngineSession? Engine);

    /// <summary>One open session: its attempt, its catalog, and the timers that end it.</summary>
    private sealed class LiveSession(
        string id,
        string targetName,
        string origin,
        bool headed,
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        StandaloneAttempt attempt,
        CancellationTokenSource abort,
        IAppProcesses apps
    ) : INamedSession, ISessionContext
    {
        public string Id { get; } = id;

        public string TargetName { get; } = targetName;

        public string Platform { get; init; } = "";

        public string OutputDir { get; init; } = "";

        public DateTimeOffset OpenedAt { get; init; }

        public DateTimeOffset LastActivityAt { get; set; }

        public string Origin { get; } = origin;

        public bool Headed { get; } = headed;

        /// <summary>The in-tree engine the session drives; null for a target that holds an <see cref="EngineHandle"/>.</summary>
        public IEngine? Engine { get; } = engine;

        /// <summary>The engine handle the session drives; null for an in-tree engine.</summary>
        public EngineHandle? Handle { get; } = handle;

        /// <summary>The v2 engine the session drives; null for an in-tree engine or an <see cref="EngineHandle"/>.</summary>
        public Engine<object>? Definition { get; } = definition;

        public EngineCapabilities Capabilities => CapabilitiesOf(Engine, Handle, Attempt.Session);

        public StandaloneAttempt Attempt { get; } = attempt;

        /// <summary>What the engine logged while the session opened its pinned app, such as that it attached to a copy already running.</summary>
        public IReadOnlyList<string> Opened { get; init; } = [];

        /// <summary>Whether the session opened a pinned app (<c>app.open()</c>) on startup.</summary>
        public bool OpenedApp { get; set; }

        /// <summary>The hold on the target's services, released when the session closes.</summary>
        public IAppProcesses Apps { get; } = apps;

        public E2ESession Session => Attempt.Session;

        /// <summary>Cancels the call in flight, and the attempt, when the session closes.</summary>
        public CancellationTokenSource Abort { get; } = abort;

        public SemaphoreSlim Gate { get; } = new(1, 1);

        /// <summary>The session's recordings; the catalog lists its tools when the engine records video.</summary>
        public SessionRecorder? Recorder { get; set; }

        /// <summary>A <c>type_secret</c> filled a secret in this session, so a video may show one.</summary>
        public bool SecretFilled { get; private set; }

        void ISessionContext.SecretFilled() => SecretFilled = true;

        /// <summary>Where a project tool's kept screenshots go: <c>&lt;results&gt;/mcp/&lt;session&gt;</c>, as upstream's session keeps them.</summary>
        public string? ScreenshotsDir { get; init; }

        private int _screenshots = -1;

        async Task<string> ISessionContext.AttachScreenshotAsync(
            ExecutorPixels pixels,
            string label,
            CancellationToken token
        )
        {
            var directory = ScreenshotsDir
                ?? throw new AgentException("POLICY_DENIED", "this tool host cannot attach screenshots", blocked: true);
            await ArtifactPaths.WriteScreenshotAsync(directory, label, pixels.Data, token).ConfigureAwait(false);
            return Id + ":artifact:" + Interlocked.Increment(ref _screenshots).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>How long saving a recording at close may take.</summary>
        public TimeSpan CleanupTimeout { get; init; } = E2EDefaults.CleanupTimeout;

        public SessionCatalog Catalog { get; set; } = null!;

        /// <summary>The failure of the test the session ran first, null when it passed or none ran; the cache settles with it at close.</summary>
        public Exception? TestFailure { get; init; }

        /// <summary>The teardown the test deferred to its session's close, or null when none was.</summary>
        public DeferredTeardown? Teardown { get; init; }

        public int Calls { get; set; }

        public Timer? Idle { get; set; }

        public Timer? Lifetime { get; set; }

        public void StopTimers()
        {
            Idle?.Dispose();
            Lifetime?.Dispose();
        }
    }
}
