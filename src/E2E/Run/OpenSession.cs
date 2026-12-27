// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>What <see cref="E2EHost.OpenAsync"/> is given. Upstream's <c>OpenHostOptions</c> (<c>run/open-session.ts</c>).</summary>
public sealed record OpenHostOptions
{
    /// <summary>Where the config file is searched for upward; default the current directory. Upstream's <c>cwd</c>.</summary>
    public string? Cwd { get; init; }

    /// <summary>
    /// The config as a value, which the host uses instead of a file; its <see cref="E2EConfig.ProjectRoot"/> is the project root. Upstream's
    /// <c>config</c> when it is an object. An engine handle target (<see cref="E2EConfig.WithTarget(string, EngineHandle)"/>) holds a live engine; an in-tree engine comes from <see cref="EngineFactory"/>.
    /// </summary>
    public E2EConfig? Config { get; init; }

    /// <summary>
    /// The config file, as a path relative to <see cref="Cwd"/>; default the nearest <c>e2e.config.json</c>. It is loaded fresh per host. Upstream's
    /// <c>config</c> when it is a string, kept apart from <see cref="Config"/> because C# has no union of the two.
    /// </summary>
    public string? ConfigPath { get; init; }

    /// <summary>The target to open. It may be omitted only when the config declares one target. Upstream's <c>target</c>.</summary>
    public string? Target { get; init; }

    /// <summary>The variables the config, its services, and the engine's prepare and worker read; null is the process environment. Upstream's <c>env</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>Whether a web target opens a visible window. Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>Progress outside steps: provisioning, leases, and app processes, as the target's name and a line. Must not throw. Upstream's <c>onNotice</c>.</summary>
    public Action<string, string>? OnNotice { get; init; }

    /// <summary>
    /// .NET-only: builds the engine of the selected target. Upstream's config holds a live engine handle; <c>e2e.config.json</c> names a platform
    /// instead, so the host would build <see cref="WebEngine.Create"/> for a <c>web</c> target and fail for the others. A device or Windows target, or a
    /// test engine, comes from here, and a factory builds a fresh engine for each host.
    /// </summary>
    public Func<TargetConfig, IEngine>? EngineFactory { get; init; }

    /// <summary>.NET-only: the clock every session's deadline reads, so a test can let a deadline pass without its timer running. Upstream reads <c>Date.now</c>. It governs only the attempt timeout's expiry check: the screen and browser step budgets keep the system clock, so a test that moves it runs no steps.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>What <see cref="E2EHost.OpenSessionAsync"/> is given. Upstream's <c>OpenSessionOptions</c> (<c>run/open-session.ts</c>).</summary>
public sealed record OpenSessionOptions
{
    /// <summary>The test's title, treated as untrusted text and never a raw path component. Upstream's <c>name</c>.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The deadline of the session's operations, counted from when it opens; default the config's <c>timeout</c>. Positive and finite.
    /// Expiry cuts running operations and fails the session as timed out; it does not bound opening (use the cancellation token) and does not
    /// close the session. Upstream's <c>timeout</c>.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>The configured agent calls use when they name none. Upstream's <c>agent</c>.</summary>
    public string? Agent { get; init; }

    /// <summary>The step progress feed reporters receive. Must not block or throw. Upstream's <c>onStep</c>.</summary>
    public Action<Reports.StepProgress>? OnStep { get; init; }
}

/// <summary>
/// The worker-scoped owner of preparation, app processes, and engine initialization, that opens one isolated session at a time. Upstream's
/// <c>E2EHost</c> (<c>run/open-session.ts</c>). Open one with <see cref="OpenAsync"/>.
/// </summary>
public sealed class E2EHost : IAsyncDisposable
{
    // The longest deadline a CancellationTokenSource takes.
    private static readonly TimeSpan MaxTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private readonly StandaloneHost _host;
    private readonly E2EConfig _config;
    private readonly TargetConfig _declared;
    private readonly TargetConfig _target;
    private readonly IEngine? _engine;
    private readonly EngineHandle? _handle;
    private readonly Engine<object>? _definition;
    private readonly IAppProcesses _apps;
    private readonly ServiceValues _services;
    private readonly Action _release;
    private readonly TimeProvider _clock;
    private readonly Lazy<Task<IReadOnlyList<Exception>>> _closing;

    private E2EHost(
        StandaloneHost host,
        E2EConfig config,
        TargetConfig declared,
        TargetConfig target,
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        IAppProcesses apps,
        ServiceValues services,
        Action release,
        TimeProvider clock
    )
    {
        _clock = clock;
        _host = host;
        _config = config;
        _declared = declared;
        _target = target;
        _engine = engine;
        _handle = handle;
        _definition = definition;
        _apps = apps;
        _services = services;
        _release = release;
        _closing = new Lazy<Task<IReadOnlyList<Exception>>>(CloseOnceAsync);
    }

    /// <summary>The id of the run the host belongs to; the same as its sessions'. Upstream's <c>runId</c>.</summary>
    public string RunId => _host.RunId;

    /// <summary>The name of the target the host opened. Upstream's <c>target</c>.</summary>
    public string Target => _target.Name;

    /// <summary>
    /// Opens the worker-scoped owner of preparation, app processes, and engine initialization. A cancelled <paramref name="cancellationToken"/> cancels
    /// provisioning, initialization, and every session's operations; close still releases resources. Upstream's <c>openHost</c>, which is a
    /// free function: C# has none, so the type it returns owns it. While an <see cref="Explore.ExploreAsync"/> runs in the process, it throws a
    /// <see cref="ConfigurationException"/> <c>RUNNER_BUSY</c>.
    /// </summary>
    public static Task<E2EHost> OpenAsync(
        OpenHostOptions? options = null,
        CancellationToken cancellationToken = default
    ) => OpeningRedaction.RedactOpening(() => OpenWorkerAsync(options ?? new OpenHostOptions(), cancellationToken));

    /// <summary>Loads the selected target and opens its worker behind the redacted public boundary. Upstream's <c>openHostWorker</c>.</summary>
    private static async Task<E2EHost> OpenWorkerAsync(OpenHostOptions options, CancellationToken cancellationToken)
    {
        var release = PublicOwnership.ReserveHostedRun();
        IAppProcesses? apps = null;
        try
        {
            Secrecy.RegisterProviderKeys(options.Env);
            var cwd = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
            var config = OpenSession.LoadHostConfig(cwd, options.Config, options.ConfigPath, options.Env);
            // Not shared with other sessions: upstream shares a run's config for the life of its worker, which runs one test at a time, and a
            // .NET process runs hosts side by side. A test's own launch host shares its secrets (Launch.LaunchHostAsync).
            OpenSession.SeedProcess(config.AllSecrets);
            var declared = SelectTarget.Select(config.Targets, options.Target, "pass `Target` to E2EHost.OpenAsync");
            // A target that declares an engine handle runs it as it is (upstream's target.engine is always a handle).
            if (options.EngineFactory is not null && (declared.EngineHandle ?? (object?)declared.Engine) is not null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{declared.Name}\" declares an engine, so OpenHostOptions.EngineFactory cannot replace it: set one"
                );
            }

            var handle = declared.EngineHandle;
            var engine = handle is null && declared.Engine is null ? options.EngineFactory?.Invoke(declared) : null;
            var declaredEngine = declared.Engine
                ?? (
                    handle is null && engine is null
                        ? TargetEngines.Create(declared, options.Headed ? false : null)
                        : null
                );
            var definition = declaredEngine is null ? null : EngineDefinitions.Of(declaredEngine);
            var where = $"target \"{declared.Name}\" app";
            if (definition is not null)
            {
                TargetApps.CheckTargetApp(declared, definition);
            }
            else if (handle is not null)
            {
                TargetApps.CheckTargetApp(declared, handle);
            }
            else
            {
                TargetApps.CheckAllPermissions(declared.App.AllPermissions, engine!, where);
            }

            Action<string>? notice = options.OnNotice is { } onNotice
                ? line => OpenSession.Notify(onNotice, declared.Name, line)
                : null;

            // The target's services start before the host opens, and a served app's URL is the service's.
            var acquisition = await RunApps
                .AcquireAsync(
                    config,
                    declared,
                    notice is null ? null : (line, _) => notice(line),
                    cancellationToken,
                    env: options.Env
                )
                .ConfigureAwait(false);
            var (target, processes) = acquisition;
            apps = processes;
            var host = await Standalone
                .OpenWorkerAsync(
                    new StandaloneHostOptions
                    {
                        Engine = engine,
                        EngineHandle = handle,
                        Definition = definition,
                        Headed = options.Headed,
                        LaunchTimeout = config.LaunchTimeout,
                        App =
                            handle is null && definition is null
                                ? null
                                : TargetApps.EngineAppInfoOf(
                                    TargetApps.ResolveTargetApp(
                                        target.Name,
                                        target.App,
                                        environment: target.Environment
                                    )
                                ),
                        TargetName = target.Name,
                        ProjectRoot = config.ProjectRoot,
                        Env = options.Env,
                        CleanupTimeout = config.CleanupTimeout,
                        CancellationToken = cancellationToken,
                        Notice = options.OnNotice is { } callback
                            ? (name, line) => OpenSession.Notify(callback, name, line)
                            : null,
                        RunId = AttemptReport.RunId,
                    }
                )
                .ConfigureAwait(false);
            return new E2EHost(
                host,
                config,
                declared,
                target,
                engine,
                handle,
                definition,
                apps,
                acquisition.Services,
                release,
                options.Clock
            );
        }
        catch
        {
            if (apps is not null)
            {
                await apps.StopAsync(_ => { }).ConfigureAwait(false);
            }

            release();
            throw;
        }
    }

    /// <summary>
    /// Opens one isolated session. One opening, live, or closing session per host; open them one after another. Upstream's <c>openSession</c>.
    /// The token cancels the opening and, as the session's own, every operation it runs.
    /// </summary>
    public Task<E2ESession> OpenSessionAsync(
        OpenSessionOptions options,
        CancellationToken cancellationToken = default
    ) => OpenAsync(options, cancellationToken, attempt => attempt.Session);

    /// <summary>Opens one isolated session, as <see cref="OpenSessionAsync"/>, and returns what <paramref name="result"/> makes of the attempt behind it (a typed host builds the engine's fixtures over it).</summary>
    internal Task<T> OpenAsync<T>(
        OpenSessionOptions options,
        CancellationToken cancellationToken,
        Func<StandaloneAttempt, T> result
    )
    {
        ArgumentNullException.ThrowIfNull(options);

        // Upstream's hosted session publishes its attempt while it is open. The slot is reserved here, in the caller's flow (this method is not async),
        // unless the caller runs inside a test's attempt, which keeps its own.
        if (Attempts.CurrentAttempt() is null)
        {
            Attempts.Reserve();
        }

        return OpeningRedaction.RedactOpening(async () =>
        {
            if (string.IsNullOrWhiteSpace(options.Name))
            {
                throw new ConfigurationException("INVALID_CONFIG", "a hosted session requires a name");
            }

            var timeout = options.Timeout ?? _config.Timeout;
            if (timeout <= TimeSpan.Zero || timeout > MaxTimeout)
            {
                throw new ConfigurationException("INVALID_CONFIG", "the session timeout must be positive and finite");
            }

            var attempt = await _host
                .OpenAttemptAsync(SessionOptions(options, timeout), cancellationToken, hosted: true)
                .ConfigureAwait(false);
            try
            {
                return result(attempt);
            }
            catch
            {
                // What was built over the attempt failed: end the attempt, as the host does when a session fails to attach. The cause is what the caller sees.
                try
                {
                    await attempt.CloseAsync().ConfigureAwait(false);
                }
#pragma warning disable CA1031 // The build failure is the error to report; a teardown failure must not replace it.
                catch (Exception cleanup)
                {
                    System.Diagnostics.Trace.TraceWarning(
                        "closing the attempt after a failed build also failed: " + cleanup.GetType().Name
                    );
                }
#pragma warning restore CA1031

                throw;
            }
        });
    }

    /// <summary>
    /// Cancels or ends a pending or active session, then disposes the worker and releases resources, once. A second call returns what the first did.
    /// Upstream's <c>close</c>, which returns <c>SerializedError[]</c>: see <see cref="E2ESession.CloseAsync"/>.
    /// </summary>
    public Task<IReadOnlyList<Exception>> CloseAsync() => _closing.Value;

    /// <summary>Closes the host and throws what <see cref="CloseAsync"/> returns as an <see cref="AggregateException"/>.</summary>
    public async ValueTask DisposeAsync()
    {
        var failures = await CloseAsync().ConfigureAwait(false);
        if (failures.Count > 0)
        {
            throw new AggregateException(
                "closing the e2e host failed: " + string.Join("; ", failures.Select(failure => failure.Message)),
                failures
            );
        }
    }

    private async Task<IReadOnlyList<Exception>> CloseOnceAsync()
    {
        var errors = new List<Exception>();
        try
        {
            errors.AddRange(
                (await _host.CloseAsync().ConfigureAwait(false)).Select(error =>
                    (Exception)OpeningRedaction.Sanitize(error)
                )
            );
        }
#pragma warning disable CA1031 // The close result is cached, so a failure is one of the failures it returns, never a faulted task.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            errors.Add(OpeningRedaction.Sanitize(cause));
        }
        finally
        {
            try
            {
                await _apps.StopAsync(error => errors.Add(OpeningRedaction.Sanitize(error))).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As above.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                errors.Add(cause);
            }
            finally
            {
                _release();
            }
        }

        return errors;
    }

    /// <summary>
    /// Where a hosted session's artifacts go under the results directory: <c>host/&lt;file&gt;-&lt;title&gt;-&lt;digest&gt;</c>, the attempt's directory and the trace page's own, as upstream's. The digest covers the unique
    /// attempt id, so repeated names never share a directory, and the title slug is dropped while a provider's values are unknown, since no
    /// caller text can then be vouched for as a path. Upstream's <c>identity</c> of <c>openStandaloneHost</c> (<c>run/standalone-kinds.ts</c>).
    /// </summary>
    private IReadOnlyList<string> HostSegments(string attemptId, string name)
    {
        var providerSecrets = _config.AllSecrets.Any(secret => secret.Provider is not null);
        var title = providerSecrets ? "session" : global::E2E.OpenSession.Redact(name);
        return
        [
            "host",
            ArtifactPaths.ResultSegment(AttemptReport.ResultId(null, "host:" + attemptId), "host", [title]),
        ];
    }

    private E2ESessionOptions SessionOptions(OpenSessionOptions options, TimeSpan timeout)
    {
        var agent = _config.Agent;
        var cacheMode = _config.Cache.Mode ?? CacheMode.ReadWrite;
        var effectiveApp = _declared.App.WithUrl(_target.App.Url ?? _declared.App.Url);
        var appIdentity =
            _definition is not null
                ? TargetApps.ResolveTargetIdentity(
                    _declared.Name,
                    _definition,
                    _config.ProjectRoot,
                    _target.AppIdentity,
                    effectiveApp
                )
            : _handle is null
                ? TargetApps.ResolveTargetIdentity(
                    _declared.Name,
                    _engine!,
                    _config.ProjectRoot,
                    _target.AppIdentity,
                    effectiveApp
                )
            : TargetApps.ResolveTargetIdentity(
                _declared.Name,
                _handle,
                _config.ProjectRoot,
                _target.AppIdentity,
                effectiveApp
            );
        var resolvedApp = TargetApps.ResolveTargetApp(
            _target.Name,
            _declared.App,
            appIdentity: appIdentity,
            environment: _target.Environment
        );
        var identity = (
            _definition is not null
                ? Sessions.TargetIdentity(_target.Name, _declared.Platform, _definition, resolvedApp)
            : _handle is null ? Sessions.TargetIdentity(_target.Name, _declared.Platform, _engine!, resolvedApp)
            : Sessions.TargetIdentity(_target.Name, _declared.Platform, _handle, resolvedApp)
        ).AppIdentity;
        var replayIdentity = (
            _definition is not null
                ? Sessions.ReplayIdentity(_target.Name, _declared.Platform, _definition, resolvedApp)
            : _handle is null ? Sessions.ReplayIdentity(_target.Name, _declared.Platform, _engine!, resolvedApp)
            : Sessions.ReplayIdentity(_target.Name, _declared.Platform, _handle, resolvedApp)
        ).AppIdentity;
        return new E2ESessionOptions
        {
            Engine = _engine,
            EngineHandle = _handle,
            Definition = _definition,
            WorkerData = _host.WorkerData,
            Services = _services,
            SnapshotPathTemplate = _config.SnapshotPathTemplate,
            Registry = _config.Secrets,
            Config = HostTestFilters.Resolve(_config, [], target: _target),
            AppIdentity = identity,
            TargetAppIdentity = appIdentity,
            ReplayAppIdentity = replayIdentity,
            Model = agent.CreateModel(),
            Judge = agent.CreateJudge(),
            AgentExecutor = agent.Executor,
            AgentSystem = agent.System,
            AgentContext = agent.Context,
            JudgmentTimeout = agent.JudgmentTimeout,
            MaxObservationBytes = agent.MaxObservationBytes,
            MaxInputTokens = agent.MaxInputTokens,
            MaxContextBytes = agent.MaxContextBytes,
            ProviderOptions = agent.ProviderOptions,
            AgentTools = agent.Tools,
            AgentToolFactories = agent.ToolFactories,
            Agents = _config
                .Agents.Where(pair => !string.Equals(pair.Key, "default", StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal),
            Agent = options.Agent,
            BaseUrl = _target.App.Url,
            Permissions = _target.App.Permissions,
            AllPermissions = _target.App.AllPermissions,
            BasicAuth = _target.App.BasicAuth,
            BundleId = _target.App.BundleId,
            AppPath = _target.App.AppPath,
            LaunchArguments = _target.App.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(_target.App.LaunchArgumentValues),
            ProjectRoot = _config.ProjectRoot,
            IgnoreSnapshots = _config.IgnoreSnapshots,
            ResultsDirectory = OutputLayout.Of(_config.Output).Results,
            TargetName = _target.Name,
            Cache =
                cacheMode == CacheMode.Off ? null : _config.Cache.Store ?? new FileStepCache(_config.Cache.Directory),
            ArtifactStore = _config.ArtifactStore,
            CacheEnabled = cacheMode != CacheMode.Off,
            CacheMode = cacheMode,
            CacheStrict = _config.Cache.Strict,
            TestTitle = options.Name,
            ArtifactSegments = attemptId => HostSegments(attemptId, options.Name),
            Trace = _target.Trace,
            Video = _target.Video,
            TestTimeout = timeout,
            PublishesAttempt = true,
            Clock = _clock,
            LaunchTimeout = _config.LaunchTimeout,
            CleanupTimeout = _config.CleanupTimeout,
            ActionTimeout = _config.ActionTimeout,
            AssertionTimeout = _config.AssertionTimeout,
            MaxModelCalls = agent.MaxModelCalls ?? E2EDefaults.MaxModelCalls,
            MaxSteps = agent.MaxSteps ?? E2EDefaults.MaxSteps,
            OnProgress = options.OnStep is { } onStep
                ? progress => OpenSession.Notify(onStep, StepProgressWire.Public(progress))
                : null,
        };
    }
}

/// <summary>
/// A hosted session on an engine that contributes fixtures: <see cref="Fixtures"/> holds them, such as <c>Gadget</c> on a test engine or <c>Device</c> on a
/// mobile one. Upstream's <c>E2ESession&lt;Fixtures&gt;</c> (<c>run/open-session.ts</c>), whose <c>fixtures</c> are the test fixtures intersected with the engine's;
/// C# has no intersection, so the engine's fixtures are one member and <see cref="Session"/> is the session itself.
/// </summary>
/// <typeparam name="TFixtures">What the engine contributes, as <see cref="IEngine{TFixtures}"/> declares.</typeparam>
public sealed class E2ESession<TFixtures> : IAsyncDisposable
    where TFixtures : class
{
    internal E2ESession(E2ESession session, TFixtures fixtures)
    {
        Session = session;
        Fixtures = fixtures;
    }

    /// <summary>The hosted session: its screen, app, steps, report, and close.</summary>
    public E2ESession Session { get; }

    /// <summary>What the engine contributes beside the session's own members.</summary>
    public TFixtures Fixtures { get; }

    /// <inheritdoc cref="E2ESession.CloseAsync"/>
    public Task<IReadOnlyList<Exception>> CloseAsync() => Session.CloseAsync();

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => Session.DisposeAsync();
}

/// <summary>
/// A host on an engine that contributes fixtures: its sessions are <see cref="E2ESession{TFixtures}"/>. Upstream's <c>E2EHost&lt;Fixtures&gt;</c>
/// (<c>run/open-session.ts</c>), which <c>openHost</c> returns for an engine handle that declares fixtures.
/// </summary>
/// <typeparam name="TFixtures">What the engine contributes, as <see cref="IEngine{TFixtures}"/> declares.</typeparam>
public sealed class E2EHost<TFixtures> : IAsyncDisposable
    where TFixtures : class
{
    private readonly E2EHost _host;
    private readonly IEngine<TFixtures> _engine;

    private E2EHost(E2EHost host, IEngine<TFixtures> engine)
    {
        _host = host;
        _engine = engine;
    }

    /// <inheritdoc cref="E2EHost.RunId"/>
    public string RunId => _host.RunId;

    /// <inheritdoc cref="E2EHost.Target"/>
    public string Target => _host.Target;

    /// <summary>
    /// Opens a host that runs <paramref name="engine"/> on the selected target, as <see cref="E2EHost.OpenAsync"/>. Its
    /// <see cref="OpenHostOptions.EngineFactory"/> must be unset: the engine is the one given.
    /// </summary>
    public static async Task<E2EHost<TFixtures>> OpenAsync(
        IEngine<TFixtures> engine,
        OpenHostOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        options ??= new OpenHostOptions();
        if (options.EngineFactory is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "E2EHost<TFixtures>.OpenAsync runs the engine it is given, so OpenHostOptions.EngineFactory cannot replace it"
            );
        }

        var host = await E2EHost
            .OpenAsync(options with { EngineFactory = _ => engine }, cancellationToken)
            .ConfigureAwait(false);
        return new E2EHost<TFixtures>(host, engine);
    }

    /// <inheritdoc cref="E2EHost.OpenSessionAsync"/>
    public Task<E2ESession<TFixtures>> OpenSessionAsync(
        OpenSessionOptions options,
        CancellationToken cancellationToken = default
    ) =>
        _host.OpenAsync(options, cancellationToken, attempt => new E2ESession<TFixtures>(
            attempt.Session,
            _engine.CreateFixtures(
                EngineSession.Unwrap(attempt.Session.Engine),
                attempt.Session.Context.Context
                    ?? throw new EngineException(
                        "WORKER_PROTOCOL",
                        "the session has no context to build the engine's fixtures from"
                    )
            )
        ));

    /// <inheritdoc cref="E2EHost.CloseAsync"/>
    public Task<IReadOnlyList<Exception>> CloseAsync() => _host.CloseAsync();

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _host.DisposeAsync();
}

/// <summary>Hosted test runners keep a worker alive while opening isolated per-test attempts. Upstream's <c>run/open-session.ts</c>.</summary>
internal static class OpenSession
{
    private static readonly Lock Gate = new();
    private static readonly List<(string Name, string Value)> Secrets = [];
    private static readonly HashSet<(string Name, string Value)> Known = [];
    private static Redactor _redactor = Redactor.None;
    private static Combined? _combined;

    // The process redactor joined with the shared values and provider keys it was built from.
    private sealed record Combined(
        Redactor Ledger,
        int Revision,
        IReadOnlyList<(string Name, string Value)> Keys,
        Redactor Redactor
    );

    private static int _errorRedactorInstalled;

    /// <summary>
    /// Shares the static values of <paramref name="secrets"/> with every session in the process from now on, and seeds the process ledger with
    /// them, so output before any session opens is covered too. What a run does with its config: the sessions of a <c>launch()</c> host a test
    /// opens redact its values. Upstream's <c>registerStaticSecrets</c> (<c>run/secrecy.ts</c>).
    /// </summary>
    public static void RegisterStaticSecrets(IEnumerable<Secret> secrets)
    {
        var list = secrets.ToList();
        SeedProcess(list);
        _ = Secrecy.Share(list.Select(secret => (secret.Name, secret.Value)), permanent: true);
    }

    /// <summary>Seeds the process ledger with the static values of <paramref name="secrets"/>, so an opening failure is redacted like any text. Upstream's <c>seedProcess</c>.</summary>
    internal static void SeedProcess(IEnumerable<Secret> secrets)
    {
        // Makes the process ledger the redactor a serialized error falls back to. Upstream's <c>setErrorRedactor(processSecrets.redact)</c>.
        if (Interlocked.Exchange(ref _errorRedactorInstalled, 1) == 0)
        {
            _ = ErrorRedaction.Install(Secrecy.RedactError);
        }

        // A key exported since the process started, by a config file or a setup step.
        Secrecy.RegisterProviderKeys();

        lock (Gate)
        {
            foreach (var secret in secrets)
            {
                if (Known.Add((secret.Name, secret.Value)))
                {
                    Secrets.Add((secret.Name, secret.Value));
                }
            }

            _redactor = Redactor.For(Secrets);
        }
    }

    /// <summary>The process ledger keeps a value a session learned for good: text the process emits stays covered after the session is gone. Upstream's <c>processSecrets.register</c>.</summary>
    internal static void Learned(string name, string value)
    {
        lock (Gate)
        {
            if (Known.Add((name, value)))
            {
                Secrets.Add((name, value));
                _redactor = Redactor.For(Secrets);
            }
        }
    }

    /// <summary>The config a host opens: a value is used as it is; a file is read fresh, with the host's environment. Upstream's <c>loadHostConfig</c>.</summary>
    public static E2EConfig LoadHostConfig(
        string cwd,
        E2EConfig? config,
        string? configPath,
        IReadOnlyDictionary<string, string?>? env
    )
    {
        if (config is not null)
        {
            return configPath is null
                ? config
                : throw new ConfigurationException("INVALID_CONFIG", "pass Config or ConfigPath, not both");
        }

        var path = configPath is null ? E2EConfig.Find(cwd) : Path.GetFullPath(configPath, cwd);
        if (path is null)
        {
            throw new ConfigurationException(
                "CONFIG_NOT_FOUND",
                "no " + E2EConfig.FileName + " found from " + cwd + " upward; create one"
            );
        }

        if (!File.Exists(path))
        {
            throw configPath is null
                ? new ConfigurationException(
                    "CONFIG_NOT_FOUND",
                    "no " + E2EConfig.FileName + " found from " + cwd + " upward; create one"
                )
                : E2EConfig.ExplicitConfigNotFound(cwd, configPath, path);
        }

        return E2EConfig.Load(path, env is null ? null : name => env.GetValueOrDefault(name));
    }

    /// <summary>Calls an owner's callback, which must not throw: one that does never stops the host.</summary>
    public static void Notify<T>(Action<T> callback, T value)
    {
        try
        {
            callback(value);
        }
#pragma warning disable CA1031 // The contract is that the callback does not throw; a throwing one is not a failure of the session.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    /// <inheritdoc cref="Notify{T}(Action{T}, T)"/>
    public static void Notify(Action<string, string> callback, string target, string line)
    {
        try
        {
            callback(target, line);
        }
#pragma warning disable CA1031 // As above.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    /// <summary>The values the process ledger holds: the static values a config gave, and the values sessions learned.</summary>
    internal static IReadOnlyList<(string Name, string Value)> Entries()
    {
        lock (Gate)
        {
            return [.. Secrets];
        }
    }

    /// <summary>Replaces the process's known secret values in <paramref name="text"/>. Upstream's <c>processSecrets.redact</c> (<c>run/secrecy.ts</c>).</summary>
    internal static string Redact(string text) => CurrentRedactor().Redact(text);

    /// <summary>The redactor over what the process knows now, as a stream redacts with it (upstream's <c>processSecrets</c>).</summary>
    internal static Redactor CurrentRedactor()
    {
        Redactor redactor;
        (string Name, string Value)[] own;
        lock (Gate)
        {
            redactor = _redactor;
            own = [.. Secrets];
        }

        // The process ledger redacts what the sessions beside it share too, without holding it.
        // The revision is read before the values: a share in between then makes the next call build again.
        var revision = Secrecy.BesideRevision;
        var besides = Secrecy.Beside();
        var keys = Secrecy.ProviderKeys();
        if (besides.Count == 0 && keys.Count == 0)
        {
            return redactor;
        }

        // Kept until a value changes: a stream asks on every write.
        if (
            Volatile.Read(ref _combined) is { } built
            && ReferenceEquals(built.Ledger, redactor)
            && built.Revision == revision
            && built.Keys.SequenceEqual(keys)
        )
        {
            return built.Redactor;
        }

        built = new Combined(
            redactor,
            revision,
            [.. keys],
            Redactor.For(own.Concat(besides).Distinct().ToArray(), keys)
        );
        Volatile.Write(ref _combined, built);
        return built.Redactor;
    }
}
