// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>The app a host drives: what <c>app.open()</c> opens on a browser, or launches on a device. Upstream's <c>LaunchApp</c> (<c>core/launch.ts</c>), a pick of the target's app.</summary>
public sealed record LaunchApp
{
    /// <summary>The app's URL on a browser.</summary>
    public string? Url { get; init; }

    /// <summary>HTTP Basic credentials for <see cref="Url"/>'s origin (upstream's <c>app.basicAuth</c>).</summary>
    public EngineBasicAuth? BasicAuth { get; init; }

    /// <summary>The bundle id or package of an installed app a device launches.</summary>
    public string? BundleId { get; init; }

    /// <summary>The build a device installs.</summary>
    public string? AppPath { get; init; }

    /// <summary>
    /// The base <c>App.OpenAsync(path)</c> joins a path to on a device; see <see cref="AppConfig.LinkBase"/>. The engine must open links, as the device engine does.
    /// </summary>
    public string? LinkBase { get; init; }

    /// <summary>The stable identity a saved state is bound to; see <see cref="AppConfig.Identity"/>.</summary>
    public string? Identity { get; init; }

    /// <summary>Arguments every fresh launch of the app takes, as a list.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Arguments every fresh launch of the app takes, as an object of argument name to value; see <see cref="AppConfig.LaunchArgumentValues"/>. At most one of this and <see cref="LaunchArguments"/> is set.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    /// <summary>Permissions the app holds, by name.</summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary><c>app.permissions: 'all'</c>.</summary>
    public bool AllPermissions { get; init; }
}

/// <summary>What <see cref="Launch.LaunchAsync(E2E.Engine.IEngine, E2E.LaunchOptions, System.Threading.CancellationToken)"/> is given. Upstream's <c>LaunchOptions</c> (<c>core/launch.ts</c>).</summary>
public sealed record LaunchOptions
{
    /// <summary>The app: <see cref="LaunchApp.Url"/> on a browser; <see cref="LaunchApp.BundleId"/> or <see cref="LaunchApp.AppPath"/> on a device.</summary>
    public LaunchApp? App { get; init; }

    /// <summary>
    /// Secret values by name, at least 6 characters each. Fill one through <see cref="Host.Secret"/>; an agent receives it by name only. The values
    /// are redacted from what <c>Screen.Tree()</c> and the agent read, and from the errors this host throws.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

    /// <summary>Shows the browser window; default false. Devices ignore it. Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>
    /// Default timeout of one operation: an action, a wait, a read, and <c>App.OpenAsync</c> or <c>App.RestartAsync</c>. Without it an action, a wait,
    /// or a read gets 30 seconds, and an app open or restart 120 seconds. A session changes it with <see cref="Session.SetDefaultTimeout"/>. An agent
    /// step has its own, <c>ActAsync</c>'s timeout. There is no session deadline.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Where screenshots, downloads, and recordings are written, from <see cref="Cwd"/>. Default: a fresh directory under the system temp directory,
    /// deleted when the host closes.
    /// </summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>The directory upload paths and relative files resolve against, <see cref="ArtifactsDir"/> included; default the current directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>
    /// The agents <see cref="Context.Agent"/> runs, by name: <c>default</c> is the one an agent call without <see cref="ActOptions.Agent"/> uses. The model
    /// loads on the first agent call, not before. Upstream's <c>agents</c>.
    /// </summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>The replay cache of <c>Agent.ActAsync</c>; default off. Upstream's <c>cache</c>, which also takes a mode: <see cref="CacheConfig.Mode"/>.</summary>
    public CacheConfig? Cache { get; init; }

    /// <summary>Cancels opening and operations on every context. Close each open context even after cancelling. Upstream's <c>signal</c>, whose <c>AbortSignal</c> a <see cref="CancellationToken"/> stands for.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>The environment the config and its secrets resolve against; default the process environment. An engine reads the process environment itself.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>
    /// What happened outside operations, on the host or any session of it:
    /// <list type="bullet">
    /// <item><description><see cref="SessionEvent.Notice"/>: progress such as provisioning, downloads, device leases.</description></item>
    /// <item><description><see cref="SessionEvent.Console"/>, <see cref="SessionEvent.PageError"/>, <see cref="SessionEvent.Network"/>, <see cref="SessionEvent.System"/>, <see cref="SessionEvent.Navigation"/>: what the app did on its own.</description></item>
    /// </list>
    /// Every event arrives with the host's secrets redacted, the <c>App.BasicAuth</c> password among them. What the listener throws is ignored. Upstream's <c>onEvent</c>, which replaces <c>onNotice</c>.
    /// </summary>
    public Action<SessionEvent>? OnEvent { get; init; }
}

/// <summary>What <see cref="Host.NewSessionAsync"/> is given. Upstream's <c>NewSessionOptions</c> (<c>core/launch.ts</c>).</summary>
public sealed record NewSessionOptions
{
    /// <summary>A state <see cref="Session.SaveStateAsync"/> captured, or <see cref="SessionState.ImportAsync"/> read, on a host of the same engine, platform, and app.</summary>
    public SessionState? State { get; init; }
}

/// <summary>
/// One isolated session: a browser context, or the app on a device. Holds <see cref="Screen"/>, <see cref="App"/>, <see cref="Platform"/>, and
/// <see cref="Browser"/>. Upstream's <c>Session</c> and <c>SessionControls</c> (<c>core/launch.ts</c>), over the port's <see cref="E2ESession"/>.
/// </summary>
public class Session : IAsyncDisposable
{
    private readonly E2ESession _session;
    private readonly StandaloneAttempt _attempt;
    private readonly StateIdentity _identity;
    private readonly Action _onClosed;
    private readonly ISessionGuest _guest;
    private readonly Lazy<Task> _closing;

    internal Session(
        StandaloneAttempt attempt,
        StateIdentity identity,
        SessionInternals internals,
        Action onClosed,
        ISessionGuest guest
    )
    {
        _guest = guest;
        Internals = internals;
        _attempt = attempt;
        _session = attempt.Session;
        _identity = identity;
        _onClosed = onClosed;
        _closing = new Lazy<Task>(CloseOnceAsync);
    }

    /// <summary>Semantic queries and the actions on their matches.</summary>
    public Screen Screen => _session.Screen;

    /// <summary>App lifecycle: open, restart, clear state, back, screenshot, recording.</summary>
    public App App => _session.App;

    /// <summary>The browser object of the session, whether or not the engine serves the alias: what <see cref="WebFixtures"/> wraps.</summary>
    internal Browser BrowserCore => _session.BrowserCore;

    /// <summary>The engine's platform label: <c>web</c>, <c>ios</c>, <c>android</c>, or an engine's own string.</summary>
    public string Platform => _session.Context.Platform;

    /// <summary>The engine's own session behind this one, which <see cref="IEngine{TFixtures}.CreateFixtures"/> builds the engine's fixtures from.</summary>
    internal IEngineSession EngineSession =>
        _session.EngineOrNull is { } started
            ? Engine.EngineSession.Unwrap(started)
            : throw new InvalidOperationException(
                "The session runs an engine handle, which has no engine session to build fixtures from."
            );

    internal E2ESession E2E => _session;

    /// <summary>What <see cref="CoreAgents.CreateAgent"/> reads off the session; see <see cref="SessionInternals"/>.</summary>
    internal SessionInternals Internals { get; }

    /// <summary>Captures the session's state (cookies, storage, app data) in memory. Persist it only with <see cref="SessionState.ExportAsync"/>. Upstream's <c>saveState</c>.</summary>
    public Task<SessionState> SaveStateAsync(CancellationToken cancellationToken = default) =>
        OpeningRedaction.RedactOpening(async () =>
        {
            var saved = await _session.CaptureStateAsync(cancellationToken).ConfigureAwait(false);
            return SessionState.Captured(_identity, saved.State, saved.Secrets);
        });

    /// <summary>
    /// The default timeout of operations started from now on: actions, waits, reads, and app opens and restarts. A running operation keeps the
    /// deadline it started with. Throws <c>INVALID_ARGUMENT</c> unless <paramref name="timeout"/> is positive and finite. Upstream's <c>setDefaultTimeout</c>.
    /// </summary>
    public void SetDefaultTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero || timeout == System.Threading.Timeout.InfiniteTimeSpan)
        {
            throw new TestException("INVALID_ARGUMENT", "setDefaultTimeout takes a positive, finite time span");
        }

        _session.SetDefaultTimeouts(timeout);
    }

    /// <summary>Ends the session. Idempotent. Throws an <see cref="AggregateException"/> of the failures closing found, such as a cleanup that did not finish. Upstream's <c>close</c>.</summary>
    public Task CloseAsync() => _closing.Value;

    /// <inheritdoc cref="CloseAsync"/>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    private async Task CloseOnceAsync()
    {
        // The closers run in order, before the attempt ends: an agent settles its replay cache here.
        List<Exception> errors;
        try
        {
            errors = await HostLifecycle
                .CloseGuestSessionAsync(_attempt, _guest, Internals.Closers)
                .ConfigureAwait(false);
        }
        finally
        {
            _onClosed();
        }

        HostLifecycle.ThrowClosingErrors(errors, "closing the session");
    }
}

/// <summary>
/// A session on an engine that contributes fixtures of its own: <see cref="Fixtures"/> holds them, such as <c>Device</c> on a mobile engine. Upstream's
/// <c>Session&lt;Fixtures&gt;</c> (<c>core/launch.ts</c>), the session type intersected with the engine's fixtures; C# has no intersection, so the
/// engine's fixtures are one member.
/// </summary>
/// <typeparam name="TFixtures">What the engine contributes, as <see cref="IEngine{TFixtures}"/> declares.</typeparam>
public sealed class Session<TFixtures> : Session
    where TFixtures : class
{
    internal Session(
        StandaloneAttempt attempt,
        StateIdentity identity,
        SessionInternals internals,
        Action onClosed,
        ISessionGuest guest,
        Func<IEngineSession, Context, TFixtures> fixtures
    )
        : base(attempt, identity, internals, onClosed, guest) =>
        Fixtures = fixtures(
            EngineSession,
            E2E.Context.Context
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "the session has no context to build the engine's fixtures from"
                )
        );

    /// <summary>What the engine contributes beside <see cref="Session.Screen"/>, <see cref="Session.App"/>, and <see cref="Session.Platform"/>.</summary>
    public TFixtures Fixtures { get; }
}

/// <summary>One engine instance, initialized: the owner of the sessions opened on it, one at a time. Upstream's <c>Host</c> (<c>core/launch.ts</c>).</summary>
public sealed class Host : IAsyncDisposable
{
    private readonly StandaloneHost _host;
    private readonly IEngine? _engine;
    private readonly EngineHandle? _handle;
    private readonly string _target;
    private readonly string _projectRoot;
    private readonly HostOutput _output;
    private readonly IReadOnlyDictionary<string, string> _secrets;
    private readonly StateIdentity _identity;
    private readonly TimeSpan? _timeout;
    private readonly LaunchApp? _app;
    private readonly bool _headed;
    private readonly string _hostId;
    private readonly Func<
        StandaloneAttempt,
        StateIdentity,
        SessionInternals,
        Action,
        ISessionGuest,
        Session
    > _newSession;
    private readonly Action _withdrawSecrets;
    private readonly Action<SessionEvent>? _onEvent;

    /// <summary>Whether the test that launched the host has taken charge of its end: it then withdraws the host's secrets at its own end, not at the host's.</summary>
    private bool _owned;
    private readonly Lock _gate = new();
    private readonly Lazy<Task> _closing;
    private Session? _open;

    internal Host(
        StandaloneHost host,
        IEngine? engine,
        EngineHandle? handle,
        string target,
        string projectRoot,
        HostOutput output,
        IReadOnlyDictionary<string, string> secrets,
        StateIdentity identity,
        TimeSpan? timeout,
        LaunchApp? app,
        bool headed,
        Action withdrawSecrets,
        string hostId,
        Func<StandaloneAttempt, StateIdentity, SessionInternals, Action, ISessionGuest, Session>? newSession = null,
        Action<SessionEvent>? onEvent = null
    )
    {
        _onEvent = onEvent;
        _hostId = hostId;
        _withdrawSecrets = withdrawSecrets;
        _newSession = newSession
            ?? (
                (attempt, sessionIdentity, internals, onClosed, guest) =>
                    new Session(attempt, sessionIdentity, internals, onClosed, guest)
            );
        _headed = headed;
        _app = app;
        _host = host;
        _engine = engine;
        _handle = handle;
        _target = target;
        _projectRoot = projectRoot;
        _output = output;
        _secrets = secrets;
        _identity = identity;
        _timeout = timeout;
        _closing = new Lazy<Task>(CloseOnceAsync);
    }

    /// <summary>The engine's platform label: <c>web</c>, <c>ios</c>, <c>android</c>, or an engine's own string.</summary>
    public string Platform => _identity.Platform;

    /// <summary>The handle of a secret passed to <see cref="Launch.LaunchHostAsync(E2E.Engine.IEngine, E2E.LaunchOptions, System.Threading.CancellationToken)"/>, for <c>FillAsync</c> or an agent's params. An unknown name throws <c>SECRET_UNAVAILABLE</c>.</summary>
    public Secret Secret(string name)
    {
        if (name is null || !_secrets.TryGetValue(name, out var value))
        {
            var known = _secrets.Keys.ToList();
            throw new ConfigurationException(
                "SECRET_UNAVAILABLE",
                $"secret {System.Text.Json.JsonSerializer.Serialize(name)} was not passed to launch; {(known.Count == 0 ? "it was given no secrets" : "it has " + string.Join(", ", known))}"
            );
        }

        return E2E.Secret.Create(name, value);
    }

    /// <summary>Opens a session. One at a time: the previous one must be closed.</summary>
    public Task<Session> NewSessionAsync(
        NewSessionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        // Decided now, when the call is made: a session a running test opens is that test's, however long the opening takes.
        var guest = SessionGuests.SessionGuest();
        return guest.Opening(OpenGuestSessionAsync(options, guest, cancellationToken));
    }

    /// <summary>Hands a test the host this seat was reserved for; false when the test gave the seat up, and the host is the caller's to close.</summary>
    internal bool TakeBy(IGuestSeat<IGuestHost, bool> seat) => _owned = seat.Take(new GuestHost(this));

    private async Task<Session> OpenGuestSessionAsync(
        NewSessionOptions? options,
        ISessionGuest guest,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await OpeningRedaction
                .RedactOpening(() => OpenSessionAsync(options, guest, cancellationToken))
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            guest.Failed(cause);
            throw;
        }
    }

    // Opens one session on the host, for the guest that was decided when the call was made.
    private async Task<Session> OpenSessionAsync(
        NewSessionOptions? options,
        ISessionGuest guest,
        CancellationToken cancellationToken
    )
    {
        if (_closing.IsValueCreated)
        {
            throw new EngineException("WORKER_PROTOCOL", "the host is closed");
        }

        var restored = options?.State is { } state ? SessionState.RestoredStateFor(state, _identity) : null;
        var failures = new FailureWatch();
        var attempt = await _host
            .OpenAttemptAsync(
                SessionOptions(restored, failures, guest),
                Time.Link(cancellationToken, guest.Signal),
                hosted: true
            )
            .ConfigureAwait(false);
        try
        {
            failures.Watch(attempt.Session.Recorder);
            var session = _newSession(
                attempt,
                _identity,
                new SessionInternals(attempt, _projectRoot, failures),
                () => Release(attempt),
                guest
            );
            if (_timeout is { } timeout)
            {
                session.SetDefaultTimeout(timeout);
            }

            // What a program configured is known to the session from the start: the agent fills it by name, and every output redacts it.
            attempt.Session.Remember(_secrets.Select(pair => E2E.Secret.Create(pair.Key, pair.Value)));
            lock (_gate)
            {
                if (_closing.IsValueCreated)
                {
                    throw new EngineException("WORKER_PROTOCOL", "the host is closed");
                }

                _open = session;
            }

            if (!guest.Attach(new GuestSession(_projectRoot, session, attempt)))
            {
                await session.CloseAsync().ConfigureAwait(false);
                throw new EngineException(
                    EngineErrorCodes.Cancelled,
                    "the test that opened the session ended before it was open"
                )
                {
                    Mapped = true,
                };
            }

            return session;
        }
        catch
        {
            await attempt.CloseAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Closes the open session, then the engine. Idempotent. Throws an <see cref="AggregateException"/> of the failures closing found. Upstream's <c>close</c>.</summary>
    public Task CloseAsync() => _closing.Value;

    /// <inheritdoc cref="CloseAsync"/>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    private void Release(StandaloneAttempt attempt)
    {
        lock (_gate)
        {
            if (_open is { } open && ReferenceEquals(open.E2E, attempt.Session))
            {
                _open = null;
            }
        }
    }

    private async Task CloseOnceAsync()
    {
        Session? open;
        lock (_gate)
        {
            open = _open;
        }

        List<Exception> errors;
        try
        {
            errors = await HostLifecycle
                .CloseHostAsync(
                    async () =>
                    {
                        var found = new List<Exception>();
                        try
                        {
                            if (open is not null)
                            {
                                await open.CloseAsync().ConfigureAwait(false);
                            }
                        }
                        catch (AggregateException cause)
                        {
                            found.AddRange(cause.InnerExceptions);
                        }
                        catch (Exception cause)
                        {
                            found.Add(cause);
                        }

                        return found;
                    },
                    _host,
                    _output
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // The host's values are shared with the sessions beside it for as long as it is open. A test that launched the host keeps them
            // shared until the test ends: it may close the host early and go on reading screens that show them.
            if (!_owned)
            {
                _withdrawSecrets();
            }
        }

        HostLifecycle.ThrowClosingErrors(errors, "closing the host");
    }

    private E2ESessionOptions SessionOptions(SavedSession? restored, FailureWatch failures, ISessionGuest guest) =>
        new()
        {
            Engine = _engine,
            EngineHandle = _handle,
            TargetName = _target,
            ProjectRoot = _projectRoot,
            ResultsDirectory = _output.Dir,
            AppIdentity = _identity.AppIdentity,
            BaseUrl = _app?.Url,
            BasicAuth = _app?.BasicAuth,
            BundleId = _app?.BundleId,
            AppPath = _app?.AppPath,
            LaunchArguments = _app?.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentRules.WithoutNulls(_app?.LaunchArgumentValues),
            Permissions = _app?.Permissions,
            AllPermissions = _app?.AllPermissions ?? false,
            TestTitle = "core",
            Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Video = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            CacheEnabled = false,
            CacheMode = CacheMode.Off,
            EmitRunEvents = false,
            // No session deadline: each operation keeps its own timeout.
            TestTimeout = System.Threading.Timeout.InfiniteTimeSpan,
            ActionTimeout = _timeout ?? E2EDefaults.ActionTimeout,
            AssertionTimeout = _timeout ?? E2EDefaults.AssertionTimeout,
            Headed = _headed,
            HostId = _hostId,
            OnEvent = _onEvent,
            // Named after the token, never the target, whose name is the platform an engine reports, and a platform can be a secret's value.
            ArtifactSegments = attemptId =>
                ["core", .. ArtifactPaths.AttemptSegments(null, $"host-{_hostId}-{attemptId}", 0)],
            CancelsOnClose = new CancelsOnClose(
                () => new EngineException(EngineErrorCodes.Cancelled, "the session is closed") { Mapped = true },
                call => new EngineException(
                    EngineErrorCodes.Cancelled,
                    "the session closed while " + call + " was running"
                )
            ),
            // No report stands between an operation's error and the program, so the error itself is classified and redacted.
            RedactThrown = true,
            RetainSteps = Launch.RetainedSteps,
            OnProgress = failures.OnProgress,
            Mirror = guest.Mirror,
            OnScreenshot = guest.Screenshot,
            OnRecording = guest.Recording,
            OnRecordingLink = guest.RecordingLink,
            OnDownload = guest.Download,
            // A test that keeps videos keeps one of each session it opens too, when the engine can record it; a program's own session records none.
            VideoRecording = guest.RecordsVideo ? new VideoRecording(Keep.Always, VideoPolicy.BestEffort) : null,
            State = restored,
        };

    // What the attempt a test runs in takes charge of: closing the host. Upstream's GuestHost.
    private sealed class GuestHost(Host host) : IGuestHost
    {
        public Task CloseAsync() => host.CloseAsync();

        public void Release() => host._withdrawSecrets();
    }

    // What the attempt a test runs in takes charge of: closing the session and cutting what it left running. Upstream's GuestSession.
    private sealed class GuestSession(string root, Session session, StandaloneAttempt attempt) : IGuestSession
    {
        public string Root { get; } = root;

        public bool Busy() => attempt.Session.Recorder.Busy;

        public Exception? AbandonRunning() => attempt.Session.Recorder.AbandonRunning();

        public Task CloseAsync() => session.CloseAsync();
    }
}

/// <summary>
/// A host on an engine that contributes fixtures: its sessions are <see cref="Session{TFixtures}"/>. Upstream's <c>Host&lt;Fixtures&gt;</c> (<c>core/launch.ts</c>).
/// </summary>
/// <typeparam name="TFixtures">What the engine contributes, as <see cref="IEngine{TFixtures}"/> declares.</typeparam>
public sealed class Host<TFixtures> : IAsyncDisposable
    where TFixtures : class
{
    private readonly Host _host;

    internal Host(Host host) => _host = host;

    /// <inheritdoc cref="Host.Platform"/>
    public string Platform => _host.Platform;

    /// <inheritdoc cref="Host.Secret"/>
    public Secret Secret(string name) => _host.Secret(name);

    /// <inheritdoc cref="Host.NewSessionAsync"/>
    public async Task<Session<TFixtures>> NewSessionAsync(
        NewSessionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => (Session<TFixtures>)await _host.NewSessionAsync(options, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc cref="Host.CloseAsync"/>
    public Task CloseAsync() => _host.CloseAsync();

    /// <inheritdoc cref="CloseAsync"/>
    public ValueTask DisposeAsync() => _host.DisposeAsync();
}

/// <summary>
/// <c>launch</c> from <c>@e2e-dev/core</c>: drive a browser or a device from plain code, with no test runner, config file, or report. A host is
/// one worker on one engine instance: it prepares the engine, initializes it, and opens sessions on it one at a time. Parallel work is more hosts.
/// Upstream's <c>core/launch.ts</c>.
/// </summary>
public static class Launch
{
    /// <summary>The finished steps a session keeps, what its agent reads as the steps before its own; a bot's session runs for days. Upstream's <c>RETAINED_STEPS</c>.</summary>
    internal const int RetainedSteps = 500;

    /// <summary>
    /// Launches <paramref name="engine"/>: prepares it (a first-run browser download, a device lease), starts one worker scope, and opens the first
    /// <see cref="Context"/> on it. <see cref="Context.CreateAsync"/> opens more beside it, any number at once, on the same worker. Contexts may share one
    /// engine instance across calls: each call starts its own scope. Close the context with <see cref="Context.CloseAsync"/>, even inside a test:
    /// closing the first context closes every context the launch made, then the engine. Its steps and videos stay out of the report. Upstream's <c>launch</c>.
    /// </summary>
    public static Task<Context> LaunchAsync(
        IEngine engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    ) => LaunchFamilyAsync(engine, null, options, cancellationToken);

    /// <summary>
    /// Launches an engine handle (<see cref="EngineManifest.DefineEngine"/>), as upstream's <c>launch</c> takes the handle <c>defineEngine</c>
    /// returns: see <see cref="LaunchAsync(IEngine, LaunchOptions, CancellationToken)"/>.
    /// </summary>
    public static Task<Context> LaunchAsync(
        EngineHandle engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (engine is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "launch takes an engine as its first argument and got null: pass an engine handle such as EngineManifest.DefineEngine(...)"
            );
        }

        return LaunchFamilyAsync(null, engine, options, cancellationToken);
    }

    /// <summary>Opens the worker <c>launch</c> checked and its first context. Upstream's <c>launchFamily</c>.</summary>
    private static async Task<Context> LaunchFamilyAsync(
        IEngine? engine,
        EngineHandle? handle,
        LaunchOptions? options,
        CancellationToken cancellationToken
    )
    {
        if (engine is null && handle is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "launch takes an engine as its first argument and got null: pass an engine such as new WebEngine()"
            );
        }

        options ??= new LaunchOptions();
        if (
            options.Timeout is { } timeout
            && (timeout <= TimeSpan.Zero || timeout == System.Threading.Timeout.InfiniteTimeSpan)
        )
        {
            throw new TestException("INVALID_ARGUMENT", "launch timeout must be a positive, finite time span");
        }

        var linkedSignal = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, options.Signal);
        var signal = linkedSignal.Token;

        // Before anything is prepared: a cancelled launch downloads no browser and leases no device.
        if (signal.IsCancellationRequested)
        {
            linkedSignal.Dispose();
            throw new InfrastructureException("CANCELLED", "launch was cancelled before it started");
        }

        var agents = options.Agents;
        foreach (var (name, agent) in agents ?? new Dictionary<string, AgentOptions>())
        {
            ResolvedAgent.CheckPlainTools(agent.ToolFactories, "agents." + name, message => new ConfigurationException(
                "INVALID_CONFIG",
                message
            ));
        }

        var secrets = CheckSecrets(options.Secrets);
        var projectRoot = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
        var given = options.ArtifactsDir is null ? null : Path.GetFullPath(options.ArtifactsDir, projectRoot);

        // What the test launching the worker offers, when one is, and the seats in it: reserved before anything is awaited, so what opens is that test's and no later one's.
        var owner = SessionGuests.CurrentGuests();
        var seat = owner?.Host();
        var guest = SessionGuests.SessionGuest();
        LaunchFamily? family = null;
        Action withdrawSecrets = static () => { };
        try
        {
            var (opened, _) = await HostLifecycle
                .OpenWithOutputAsync(given, "e2e-core-", output => OpeningRedaction.RedactOpening(async () =>
                    {
                        var worker = await OpenWorkerAsync(
                                engine,
                                handle,
                                options,
                                projectRoot,
                                secrets,
                                Time.Link(signal, seat?.Signal ?? default),
                                shared => withdrawSecrets = shared,
                                concurrent: true
                            )
                            .ConfigureAwait(false);
                        return family = new LaunchFamily(
                            worker.Worker,
                            engine,
                            handle,
                            worker.Target,
                            projectRoot,
                            output,
                            secrets,
                            worker.Identity,
                            options,
                            agents is not null && agents.TryGetValue("default", out var configured)
                                ? configured
                                : new AgentOptions(),
                            signal,
                            worker.HostId,
                            worker.OnEvent,
                            worker.WithdrawSecrets,
                            linkedSignal
                        );
                    }))
                .ConfigureAwait(false);
            return await opened.OpenFirstAsync(guest, owner, seat).ConfigureAwait(false);
        }
        catch (Exception opening) when (family is null)
        {
            linkedSignal.Dispose();
            withdrawSecrets();

            // The seats are settled whatever the opening failed with.
            if (seat?.Signal.IsCancellationRequested == true)
            {
                owner?.GaveUp(opening);
            }
            else
            {
                seat?.Release();
            }

            throw;
        }
    }

    /// <summary>
    /// Launches <paramref name="engine"/>: prepares it (a first-run browser download, a device lease), initializes one worker, and returns the host that
    /// opens sessions on it. Hosts may share one engine instance: each starts a worker of its own.
    /// </summary>
    public static Task<Host> LaunchHostAsync(
        IEngine engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    ) => LaunchCoreAsync(engine, null, options, null, cancellationToken);

    /// <summary>
    /// Launches an engine handle (<see cref="EngineManifest.DefineEngine"/>), as upstream's <c>launch</c> takes the handle <c>defineEngine</c>
    /// returns: prepares it, initializes one worker, and returns the host that opens sessions on it. The handle's own hooks run, its
    /// <see cref="EngineHandle.StartAttempt"/> and <see cref="EngineHandle.EndAttempt"/> own each attempt, and a failed start still ends its
    /// attempt. Hosts may share one handle: each starts a worker of its own.
    /// </summary>
    public static Task<Host> LaunchHostAsync(
        EngineHandle engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (engine is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "launch takes an engine as its first argument and got null: pass an engine handle such as EngineManifest.DefineEngine(...)"
            );
        }

        return LaunchCoreAsync(null, engine, options, null, cancellationToken);
    }

    /// <summary>
    /// Launches an engine that contributes fixtures (<see cref="IEngine{TFixtures}"/>), so each session of the host holds them as <see cref="Session{TFixtures}.Fixtures"/>.
    /// Upstream's <c>launch&lt;Fixtures&gt;</c>.
    /// </summary>
    public static async Task<Host<TFixtures>> LaunchHostAsync<TFixtures>(
        IEngine<TFixtures> engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    )
        where TFixtures : class
    {
        var host = await LaunchCoreAsync(
                engine,
                null,
                options,
                (attempt, identity, internals, onClosed, guest) =>
                    new Session<TFixtures>(attempt, identity, internals, onClosed, guest, engine.CreateFixtures),
                cancellationToken
            )
            .ConfigureAwait(false);
        return new Host<TFixtures>(host);
    }

    private static async Task<Host> LaunchCoreAsync(
        IEngine? engine,
        EngineHandle? handle,
        LaunchOptions? options,
        Func<StandaloneAttempt, StateIdentity, SessionInternals, Action, ISessionGuest, Session>? newSession,
        CancellationToken cancellationToken
    )
    {
        if (engine is null && handle is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "launch takes an engine as its first argument and got null: pass an engine such as new WebEngine()"
            );
        }

        // What the test launching the host offers, when one is, and the host's seat in it: reserved before anything is awaited, so the host is that test's and no later one's.
        var owner = SessionGuests.CurrentGuests();
        var seat = owner?.Host();

        options ??= new LaunchOptions();
        if (
            options.Timeout is { } timeout
            && (timeout <= TimeSpan.Zero || timeout == System.Threading.Timeout.InfiniteTimeSpan)
        )
        {
            throw new TestException("INVALID_ARGUMENT", "launch timeout must be a positive, finite time span");
        }

        var secrets = CheckSecrets(options.Secrets);
        var projectRoot = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
        var given = options.ArtifactsDir is null ? null : Path.GetFullPath(options.ArtifactsDir, projectRoot);
        Host? host = null;
        Action withdrawSecrets = static () => { };
        try
        {
            var (launched, _) = await HostLifecycle
                .OpenWithOutputAsync(given, "e2e-core-", async output =>
                {
                    host = await OpeningRedaction
                        .RedactOpening(async () =>
                        {
                            var (worker, onEvent, identity, target, hostId, shared) = await OpenWorkerAsync(
                                    engine,
                                    handle,
                                    options,
                                    projectRoot,
                                    secrets,
                                    Time.Link(cancellationToken, seat?.Signal ?? default),
                                    shared => withdrawSecrets = shared
                                )
                                .ConfigureAwait(false);
                            var app = options.App;
                            return new Host(
                                worker,
                                engine,
                                handle,
                                target,
                                projectRoot,
                                output,
                                secrets,
                                identity,
                                options.Timeout,
                                app,
                                options.Headed,
                                withdrawSecrets,
                                hostId,
                                newSession,
                                onEvent
                            );
                        })
                        .ConfigureAwait(false);
                    // A host a test launched is the test's to end: the attempt closes it if the test does not.
                    if (seat is not null && !host.TakeBy(seat))
                    {
                        await host.CloseAsync().ConfigureAwait(false);
                        var gaveUp = new EngineException(
                            EngineErrorCodes.Cancelled,
                            "the test that launched the host ended before it was open"
                        )
                        {
                            Mapped = true,
                        };
                        owner?.GaveUp(gaveUp);
                        throw gaveUp;
                    }

                    return host;
                })
                .ConfigureAwait(false);
            return launched;
        }
        catch (Exception opening) when (host is null)
        {
            withdrawSecrets();
            if (seat?.Signal.IsCancellationRequested == true)
            {
                owner?.GaveUp(opening);
            }

            throw;
        }
    }

    /// <summary>What <see cref="OpenWorkerAsync"/> opened: the worker and what the contexts on it share.</summary>
    private sealed record OpenedWorker(
        StandaloneHost Worker,
        Action<SessionEvent>? OnEvent,
        StateIdentity Identity,
        string Target,
        string HostId,
        Action WithdrawSecrets
    );

    /// <summary>Prepares the engine and starts one worker scope, for <see cref="LaunchCoreAsync"/> and <see cref="LaunchFamilyAsync"/>. Upstream's <c>openCoreHost</c> call and what leads to it.</summary>
    private static async Task<OpenedWorker> OpenWorkerAsync(
        IEngine? engine,
        EngineHandle? handle,
        LaunchOptions options,
        string projectRoot,
        IReadOnlyDictionary<string, string> secrets,
        CancellationToken cancellation,
        Action<Action> shared,
        bool concurrent = false
    )
    {
        // Before the engine prepares with it: a failure there can quote a key only this environment holds.
        Secrecy.RegisterProviderKeys(options.Env);
        // One event at a time whichever path it came by (a notice of prepare, an app event of a session).
        var hearing = new Lock();
        var onEvent = options.OnEvent is { } listener
            ? (Action<SessionEvent>)(
                heard =>
                {
                    lock (hearing)
                    {
                        HeardEvents.Tell(listener, heard);
                    }
                }
            )
            : null;
        var target = engine?.Platform ?? handle!.Platform;
        var app = options.App;
        var launchArguments = new AppConfig
        {
            LaunchArguments = app?.LaunchArguments,
            LaunchArgumentValues = app?.LaunchArgumentValues,
        };
        if (engine is not null)
        {
            TargetApps.CheckLaunchArgumentsFor(launchArguments, engine, "target \"" + target + "\" app");
            TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, engine, "target \"" + target + "\" app");
        }
        else
        {
            TargetApps.CheckLaunchArgumentsFor(launchArguments, handle!, "target \"" + target + "\" app");
            TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, handle!, "target \"" + target + "\" app");
        }
        var declaredApp = new AppConfig
        {
            Url = app?.Url,
            BasicAuth = app?.BasicAuth,
            BundleId = app?.BundleId,
            AppPath = app?.AppPath,
            LinkBase = app?.LinkBase,
            Identity = app?.Identity,
            LaunchArguments = app?.LaunchArguments,
            LaunchArgumentValues = app?.LaunchArgumentValues,
            Permissions = app?.Permissions,
            AllPermissions = app?.AllPermissions ?? false,
        };
        var appIdentity = engine is not null
            ? TargetApps.Validate(target, engine, declaredApp)
            : TargetApps.Validate(target, handle!, declaredApp);
        var resolved = TargetApps.ResolveTargetApp(target, declaredApp, projectRoot, appIdentity: appIdentity);
        var identity = new StateIdentity(
            engine?.Name ?? handle!.Name,
            target,
            (
                engine is not null
                    ? Sessions.TargetIdentity(target, target, engine, resolved)
                    : Sessions.TargetIdentity(target, target, handle!, resolved)
            ).AppIdentity,
            resolved.Identity
        );
        var withdrawSecrets = Secrecy.ShareStaticSecrets(
            secrets.Select(pair => E2E.Secret.Create(pair.Key, pair.Value))
        );
        shared(withdrawSecrets);
        // Hosts name their targets alike, so the engine gets a token per host to keep what it holds apart: a device session.
        // Random, so hosts in other processes or copies of this library differ too.
        var hostId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var worker = await Standalone
            .OpenWorkerAsync(
                new StandaloneHostOptions
                {
                    Engine = engine,
                    EngineHandle = handle,
                    TargetName = target,
                    HostId = hostId,
                    ProjectRoot = projectRoot,
                    Env = options.Env,
                    CancellationToken = cancellation,
                    Concurrent = concurrent,
                    Headed = options.Headed,
                    Notice = onEvent is null
                        ? null
                        : (_, message) => onEvent(new SessionEvent.Notice(OpenSession.Redact(message))),
                }
            )
            .ConfigureAwait(false);
        return new OpenedWorker(worker, onEvent, identity, target, hostId, withdrawSecrets);
    }

    private static Dictionary<string, string> CheckSecrets(IReadOnlyDictionary<string, string>? secrets)
    {
        var checkedSecrets = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in secrets ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ConfigurationException("INVALID_CONFIG", "launch secrets are named by a non-empty string");
            }

            if (!ConfigSecrets.IsSecretValue(value))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"launch secret \"{name}\" must be a string of at least {Secret.MinLength.ToString(CultureInfo.InvariantCulture)} characters, so that redacting it does not take ordinary text with it"
                );
            }

            checkedSecrets[name] = value;
        }

        return checkedSecrets;
    }
}

/// <summary>
/// The worker <see cref="Launch.LaunchAsync(IEngine, LaunchOptions, CancellationToken)"/> opened and what every context on it shares: it opens the first
/// context, and each <see cref="Context.CreateAsync"/> opens a sibling beside it, on the same worker. Closing the first context closes every context
/// the launch made, then the engine. Upstream's <c>Family</c> and its <c>openContext</c>, <c>closeContext</c>, <c>createSibling</c> and
/// <c>disposeAll</c> (<c>core/launch.ts</c>).
/// </summary>
internal sealed class LaunchFamily
{
    private readonly StandaloneHost _host;
    private readonly IEngine? _engine;
    private readonly EngineHandle? _handle;
    private readonly string _target;
    private readonly string _projectRoot;
    private readonly HostOutput _output;
    private readonly IReadOnlyDictionary<string, string> _secrets;
    private readonly StateIdentity _identity;
    private readonly LaunchOptions _options;
    private readonly AgentOptions _agent;
    private readonly CancellationToken _signal;
    private readonly string _hostId;
    private readonly Action<SessionEvent>? _onEvent;
    private readonly Action _withdrawSecrets;
    private readonly ContextNames _names = new();
    private readonly Lock _gate = new();
    private readonly HashSet<ContextLifetime> _open = [];

    /// <summary>What closing a context that failed to open found: its opener met the opening's failure, so the first context's close reports these. Upstream's <c>lostCleanups</c>.</summary>
    private readonly List<Exception> _lostCleanups = [];

    private readonly Lazy<Task> _disposing;
    private readonly IDisposable _ownedSignal;

    /// <summary>Whether the test that launched the worker has taken charge of its end.</summary>
    private bool _owned;

    public LaunchFamily(
        StandaloneHost host,
        IEngine? engine,
        EngineHandle? handle,
        string target,
        string projectRoot,
        HostOutput output,
        IReadOnlyDictionary<string, string> secrets,
        StateIdentity identity,
        LaunchOptions options,
        AgentOptions agent,
        CancellationToken signal,
        string hostId,
        Action<SessionEvent>? onEvent,
        Action withdrawSecrets,
        IDisposable ownedSignal
    )
    {
        _ownedSignal = ownedSignal;
        _host = host;
        _engine = engine;
        _handle = handle;
        _target = target;
        _projectRoot = projectRoot;
        _output = output;
        _secrets = secrets;
        _identity = identity;
        _options = options;
        _agent = agent;
        _signal = signal;
        _hostId = hostId;
        _onEvent = onEvent;
        _withdrawSecrets = withdrawSecrets;
        _disposing = new Lazy<Task>(DisposeAllCoreAsync);
    }

    /// <summary>Set once the first context's close started: no context opens after it.</summary>
    private bool Closing => _disposing.IsValueCreated;

    /// <summary>What every call on a context closed fails with, as the docs promise for each operation after <c>close()</c>. Upstream's <c>disposedOf</c>.</summary>
    private static InfrastructureException DisposedOf() => new("CANCELLED", "the context is closed");

    /// <summary>Hands a test the worker this seat was reserved for; false when the test gave the seat up.</summary>
    public bool TakeBy(IGuestSeat<IGuestHost, bool> seat) => _owned = seat.Take(new FamilyHost(this));

    /// <summary>Closes every context the launch made, then the engine, then the output directory. Upstream's <c>disposeAll</c>.</summary>
    public Task DisposeAllAsync() => _disposing.Value;

    /// <summary>Opens the first context, on the guest decided when <c>launch</c> was called.</summary>
    public async Task<Context> OpenFirstAsync(
        ISessionGuest guest,
        IAttemptGuests? owner,
        IGuestSeat<IGuestHost, bool>? seat
    )
    {
        // A worker a test launched is the test's to end: the attempt closes it if the test does not.
        if (seat is not null && !TakeBy(seat))
        {
            var gaveUp = new InfrastructureException(
                "CANCELLED",
                "the test that launched the context ended before it was open"
            );
            try
            {
                await DisposeAllAsync().ConfigureAwait(false);
            }
            finally
            {
                owner?.GaveUp(gaveUp);
            }

            throw gaveUp;
        }

        try
        {
            return await guest
                .Opening(OpenContextAsync(new ContextRequest("launch()", null, null, default), guest, first: true))
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // The caller meets this rejection: the seat of the context that never opened is released.
            guest.Failed(cause);
            try
            {
                await DisposeAllAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(
                    $"launch failed, and so did closing what it opened: {cause.Message}",
                    [cause, .. Flatten(cleanup)]
                );
            }

            throw;
        }
    }

    /// <summary><c>create()</c> on any context of the family: a sibling on the same worker, for the guest decided when the call was made. Upstream's <c>createSibling</c>.</summary>
    private Task<Context> CreateSiblingAsync(ContextOptions options)
    {
        NamedContext named;
        ISessionGuest guest;
        try
        {
            if (options is null)
            {
                throw new TestException("INVALID_ARGUMENT", "context.create() takes { name, storage, signal }");
            }

            if (options.Session is not null)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "context.create() on a launched context takes { name, storage, signal }: a saved session belongs to a test"
                );
            }

            var name = options.Name is null ? null : ContextOptionChecks.CheckContextName(options.Name);
            ContextOptionChecks.CheckSignal("context.create()", options.Signal);
            if (options.Signal is { IsCancellationRequested: true })
            {
                throw new InfrastructureException("CANCELLED", "context.create() was cancelled before it started");
            }

            // Reserved across the test, whichever create() made the context, before anything is awaited: a second one of the name is refused however long this one takes.
            named = name is null ? _names.TakeUnnamed() : _names.Take(name);
            guest = SessionGuests.CurrentGuests() is { } owner
                ? SessionGuests.OwnedGuestOf(owner, named)
                : SessionGuests.SessionGuest();
        }
        catch (Exception cause) when (cause is E2EException)
        {
            return Task.FromException<Context>(cause);
        }

        return guest.Opening(OpenSiblingAsync(named, guest, options));
    }

    private async Task<Context> OpenSiblingAsync(NamedContext named, ISessionGuest guest, ContextOptions options)
    {
        try
        {
            return await OpenContextAsync(
                    new ContextRequest("context.create()", named, options.Storage, options.Signal ?? default),
                    guest,
                    first: false
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // Nothing was recorded under the key of a context never seated: the next of its name takes it.
            if (guest is IOwnedGuest { Attached: true })
            {
                named.Release();
            }
            else
            {
                named.GiveBack();
            }

            guest.Failed(cause);
            throw;
        }
    }

    /// <summary>Opens one context of the family for <paramref name="guest"/>. Upstream's <c>openContext</c>.</summary>
    private async Task<Context> OpenContextAsync(ContextRequest request, ISessionGuest guest, bool first)
    {
        if (Closing)
        {
            throw DisposedOf();
        }

        var abandoned = new CancellationTokenSource();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(
            request.Signal,
            guest.Signal,
            abandoned.Token,
            _signal
        );
        var own = new ContextLifetime(this, guest, request.Named, abandoned, linked);
        lock (_gate)
        {
            // Counted among the family's contexts while it opens: the first context's close ends it too.
            _open.Add(own);
        }

        try
        {
            var state = request.Storage is { } storage
                ? new SavedSession(
                    new EngineStorageData(await storage.ToArrayAsync(linked.Token).ConfigureAwait(false)),
                    []
                )
                : null;
            own.Opening = OpeningRedaction.RedactOpening(() =>
                _host.OpenAttemptAsync(SessionOptions(own, request, state), linked.Token, hosted: true)
            );
            own.Attempt = await own.Opening.ConfigureAwait(false);
        }
        catch
        {
            own.FailedToOpen = true;
            lock (_gate)
            {
                _open.Remove(own);
            }

            await CloseLostAsync(own).ConfigureAwait(false);
            throw;
        }

        if (own.Closing.IsValueCreated)
        {
            try
            {
                await own.Closing.Value.ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                // The context was disposed of while it opened: that is what the caller meets.
                _ = cause;
            }

            throw new InfrastructureException("CANCELLED", "the context was disposed of while it was opening");
        }

        var attempt = own.Attempt;
        try
        {
            own.Failures.Watch(attempt.Session.Recorder);
            if (_options.Timeout is { } timeout)
            {
                attempt.Session.SetDefaultTimeouts(timeout);
            }

            // What a program configured is known to the session from the start: the agent fills it by name, and every output redacts it.
            attempt.Session.Remember(_secrets.Select(pair => E2E.Secret.Create(pair.Key, pair.Value)));
            if (!ContextOwner.IsLaunchedContext(attempt.Session.Context.Context))
            {
                throw new InfrastructureException(
                    "WORKER_PROTOCOL",
                    "the context fixture of a launch() attempt is not a launched context"
                );
            }
        }
        catch
        {
            own.FailedToOpen = true;
            await CloseLostAsync(own).ConfigureAwait(false);
            throw;
        }

        // The engine's members can take a while to build; a close of this context or of the family, or a signal, meanwhile closes it.
        if (own.Closing.IsValueCreated || Closing || linked.IsCancellationRequested)
        {
            own.FailedToOpen = true;
            await CloseLostAsync(own).ConfigureAwait(false);
            throw new InfrastructureException(
                "CANCELLED",
                "the context was disposed of or cancelled while it was opening"
            );
        }

        var context = attempt.Session.Context.Context!;
        if (!guest.Attach(new GuestSession(_projectRoot, attempt, () => own.Closing.Value)))
        {
            await own.Closing.Value.ConfigureAwait(false);
            throw new InfrastructureException("CANCELLED", "the test that opened the context ended before it was open");
        }

        return context;
    }

    /// <summary>Closes the context that failed to open; what that finds the first context's close reports, since the caller meets the opening's failure.</summary>
    private async Task CloseLostAsync(ContextLifetime own)
    {
        try
        {
            await own.Closing.Value.ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // Recorded by the close itself: the opener met the opening's failure.
            _ = cause;
        }
    }

    /// <summary>Ends one context alone: its calls, recordings and engine handle. Upstream's <c>closeOwn</c>.</summary>
    private async Task CloseOwnAsync(ContextLifetime own)
    {
        // Yields first: a cancellation it signals can call close() again synchronously, from a cancel callback, and that call joins this close.
        await Task.Yield();
        try
        {
            // Only an opening is cut here: an open context's calls are cancelled by its close, each by name.
            if (own.Attempt is null)
            {
                own.Abandoned.Cancel();
            }

            var opened = own.Attempt;
            if (opened is null && own.Opening is { } opening)
            {
                try
                {
                    // An opening still running is waited out, so what it opened is closed here and not left behind.
                    opened = await opening.ConfigureAwait(false);
                }
                catch (Exception cause)
                {
                    // The opening failed: nothing was opened to close, and the opener met its failure.
                    _ = cause;
                    opened = null;
                }
            }

            if (opened is null)
            {
                return;
            }

            HostLifecycle.ThrowClosingErrors(
                await HostLifecycle.CloseGuestSessionAsync(opened, own.Guest).ConfigureAwait(false),
                "disposing of the context"
            );
        }
        catch (Exception cause) when (own.FailedToOpen)
        {
            lock (_gate)
            {
                _lostCleanups.Add(cause);
            }
        }
        finally
        {
            lock (_gate)
            {
                _open.Remove(own);
            }

            own.Named?.Release();
            own.Linked.Dispose();
            own.Abandoned.Dispose();
        }
    }

    private async Task DisposeAllCoreAsync()
    {
        await Task.Yield();
        List<Exception> errors;
        try
        {
            errors = await HostLifecycle
                .CloseHostAsync(
                    async () =>
                    {
                        ContextLifetime[] open;
                        lock (_gate)
                        {
                            open = [.. _open];
                        }

                        // Each context's close throws what it found, as a program meets it.
                        var found = new List<Exception>();
                        foreach (var result in await Task.WhenAll(open.Select(CloseSettledAsync)).ConfigureAwait(false))
                        {
                            found.AddRange(result);
                        }

                        lock (_gate)
                        {
                            found.AddRange(_lostCleanups);
                            _lostCleanups.Clear();
                        }

                        return found;
                    },
                    _host,
                    _output
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // A test that launched the worker keeps its secrets shared until the test ends.
            if (!_owned)
            {
                _withdrawSecrets();
            }

            _ownedSignal.Dispose();
        }

        HostLifecycle.ThrowClosingErrors(errors, "disposing of the context");
    }

    private static async Task<IReadOnlyList<Exception>> CloseSettledAsync(ContextLifetime own)
    {
        try
        {
            await own.Closing.Value.ConfigureAwait(false);
            return [];
        }
        catch (Exception cause)
        {
            return Flatten(cause);
        }
    }

    private static List<Exception> Flatten(Exception cause) =>
        cause is AggregateException aggregate ? [.. aggregate.InnerExceptions] : [cause];

    private E2ESessionOptions SessionOptions(ContextLifetime own, ContextRequest request, SavedSession? restored)
    {
        var named = request.Named;
        var cache = _options.Cache;
        var cacheOn = cache is { Mode: not CacheMode.Off };
        var agents = _options.Agents;
        var maker = new SiblingMaker(this, own);
        var close = request.Named is null ? (Func<Task>)DisposeAllAsync : () => own.Closing.Value;
        return new E2ESessionOptions
        {
            Engine = _engine,
            EngineHandle = _handle,
            TargetName = _target,
            ProjectRoot = _projectRoot,
            ResultsDirectory = _output.Dir,
            AppIdentity = _identity.AppIdentity,
            BaseUrl = _options.App?.Url,
            BasicAuth = _options.App?.BasicAuth,
            BundleId = _options.App?.BundleId,
            AppPath = _options.App?.AppPath,
            LaunchArguments = _options.App?.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentRules.WithoutNulls(_options.App?.LaunchArgumentValues),
            Permissions = _options.App?.Permissions,
            AllPermissions = _options.App?.AllPermissions ?? false,
            TestTitle = $"core:{named?.Name ?? Context.DefaultName}",
            Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Video = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Model = _agent.Model,
            Judge = _agent.Judge,
            AgentExecutor = _agent.Executor,
            AgentSystem = _agent.System,
            AgentContext = _agent.Context,
            MaxSteps = _agent.MaxSteps ?? E2EDefaults.MaxSteps,
            MaxModelCalls = _agent.MaxModelCalls ?? E2EDefaults.MaxModelCalls,
            JudgmentTimeout = _agent.JudgmentTimeout,
            MaxObservationBytes = _agent.MaxObservationBytes,
            MaxInputTokens = _agent.MaxInputTokens,
            MaxContextBytes = _agent.MaxContextBytes,
            ProviderOptions = _agent.ProviderOptions,
            AgentTools = _agent.Tools,
            AgentToolFactories = _agent.ToolFactories,
            Agents = agents
                ?.Where(pair => !string.Equals(pair.Key, "default", StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            Cache = cacheOn ? cache!.Store ?? new FileStepCache(Path.GetFullPath(cache.Directory, _projectRoot)) : null,
            CacheEnabled = cacheOn,
            CacheMode = cacheOn ? cache!.Mode : CacheMode.Off,
            CacheStrict = cacheOn && cache!.Strict,
            EmitRunEvents = false,
            // No session deadline: each operation keeps its own timeout.
            TestTimeout = Timeout.InfiniteTimeSpan,
            ActionTimeout = _options.Timeout ?? E2EDefaults.ActionTimeout,
            AssertionTimeout = _options.Timeout ?? E2EDefaults.AssertionTimeout,
            LaunchTimeout = _options.Timeout ?? E2EDefaults.LaunchTimeout,
            Headed = _options.Headed,
            HostId = _hostId,
            OnEvent = _onEvent,
            // Named after the token, never the target, whose name is the platform an engine reports, and a platform can be a secret's value.
            ArtifactSegments = attemptId =>
                ["core", .. ArtifactPaths.AttemptSegments(null, $"host-{_hostId}-{attemptId}", 0)],
            CancelsOnClose = new CancelsOnClose(
                () => new InfrastructureException("CANCELLED", "the context is disposed of"),
                call => new InfrastructureException(
                    "CANCELLED",
                    "the context was disposed of while " + call + " was running"
                )
            ),
            // No report stands between an operation's error and the program, so the error itself is classified and redacted.
            RedactThrown = true,
            RetainSteps = Launch.RetainedSteps,
            OnProgress = own.Failures.OnProgress,
            Mirror = own.Guest.Mirror,
            OnScreenshot = own.Guest.Screenshot,
            OnRecording = own.Guest.Recording,
            OnRecordingLink = own.Guest.RecordingLink,
            OnDownload = own.Guest.Download,
            // A test that keeps videos keeps one of each context it opens too, when the engine can record it; a program's own context records none.
            VideoRecording = own.Guest.RecordsVideo ? new VideoRecording(Keep.Always, VideoPolicy.BestEffort) : null,
            State = restored,
            ContextOwner = named is null
                ? new ContextOwner(maker, close, launched: true)
                : new ContextOwner(maker, named.Name, named.Key, close) { Launched = true },
        };
    }

    /// <summary>What opens a context: the call, the name it took, the storage it restores, and the signal that cancels it.</summary>
    private sealed record ContextRequest(string Api, NamedContext? Named, Blob? Storage, CancellationToken Signal);

    /// <summary>What a context holds of its own, from the start of its opening until its close finished. Upstream's <c>ContextLifetime</c> (<c>closeOwn</c>'s closure).</summary>
    private sealed class ContextLifetime
    {
        public ContextLifetime(
            LaunchFamily family,
            ISessionGuest guest,
            NamedContext? named,
            CancellationTokenSource abandoned,
            CancellationTokenSource linked
        )
        {
            Guest = guest;
            Named = named;
            Abandoned = abandoned;
            Linked = linked;
            Closing = new Lazy<Task>(() => family.CloseOwnAsync(this));
        }

        public ISessionGuest Guest { get; }

        public NamedContext? Named { get; }

        /// <summary>Aborts the opening when the context is closed before it is open.</summary>
        public CancellationTokenSource Abandoned { get; }

        /// <summary>The signal of the context: the caller's, the guest's, the abandoned one, and the launch's.</summary>
        public CancellationTokenSource Linked { get; }

        public FailureWatch Failures { get; } = new();

        public Task<StandaloneAttempt>? Opening { get; set; }

        public StandaloneAttempt? Attempt { get; set; }

        public bool FailedToOpen { get; set; }

        /// <summary>Shared by close, dispose, and any reentrant close from a cancel callback.</summary>
        public Lazy<Task> Closing { get; }
    }

    /// <summary>The <see cref="IContextMaker"/> of one context: it refuses to open a sibling once the context or the family is closed or cancelled.</summary>
    private sealed class SiblingMaker(LaunchFamily family, ContextLifetime own) : IContextMaker
    {
        public Task<Context> CreateAsync(ContextOptions options)
        {
            // A context closed, or one of a family that is, opens no sibling: the worker is ending or the caller let it go.
            if (own.Closing.IsValueCreated || family.Closing)
            {
                return Task.FromException<Context>(DisposedOf());
            }

            if (own.Linked.IsCancellationRequested)
            {
                return Task.FromException<Context>(
                    new InfrastructureException("CANCELLED", "the context is cancelled: its signal aborted")
                );
            }

            return family.CreateSiblingAsync(options);
        }
    }

    // What the attempt a test runs in takes charge of: closing the worker. Upstream's GuestHost.
    private sealed class FamilyHost(LaunchFamily family) : IGuestHost
    {
        public Task CloseAsync() => family.DisposeAllAsync();

        public void Release() => family._withdrawSecrets();
    }

    // What the attempt a test runs in takes charge of: closing the context's session and cutting what it left running.
    private sealed class GuestSession(string root, StandaloneAttempt attempt, Func<Task> close) : IGuestSession
    {
        public string Root { get; } = root;

        public bool Busy() => attempt.Session.Recorder.Busy;

        public Exception? AbandonRunning() => attempt.Session.Recorder.AbandonRunning();

        public Task CloseAsync() => close();
    }
}
