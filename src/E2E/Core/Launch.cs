// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.ExceptionServices;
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
    /// The base <c>Screen.NavigateAsync(path)</c> joins a path to on a device; see <see cref="AppConfig.LinkBase"/>. The engine must open links, as the device engine does.
    /// </summary>
    public string? LinkBase { get; init; }

    /// <summary>The stable identity a saved state is bound to; see <see cref="AppConfig.Identity"/>.</summary>
    public string? Identity { get; init; }

    /// <summary>
    /// Separates replay recordings and sessions for the same app: <c>test</c>, <c>staging</c>, or <c>production</c>. Defaults to <c>test</c> for loopback,
    /// <c>.localhost</c> and <c>.test</c> hosts, a file URL or no URL, and <c>production</c> otherwise. See <see cref="AppConfig.Environment"/>.
    /// </summary>
    public string? Environment { get; init; }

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
    /// Secret values by name, at least 6 characters each. An agent receives one by name only. The values
    /// are redacted from what <c>Screen.Tree()</c> and the agent read, and from the errors a context throws.
    /// A <see langword="null"/> value takes its value from the <c>E2E_SECRET_&lt;NAME&gt;</c> variable of the same name
    /// (<see cref="Env"/>): the name uppercased with every character outside A-Z and 0-9, <c>-</c> included, replaced by <c>_</c>, so <c>stripe-key</c> reads <c>E2E_SECRET_STRIPE_KEY</c>. Read one with <see cref="Context.Secrets"/>. A value computed at fill time goes in <see cref="SecretProviders"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string?>? Secrets { get; init; }

    /// <summary>
    /// Secrets whose value a function computes, asked on every fill, by name. .NET-only: upstream's <c>secrets</c> entry is a string or a
    /// function, and a C# dictionary holds one type, so the functions sit beside <see cref="Secrets"/> as <see cref="Runner"/>'s
    /// <c>SecretProviders</c> do. A value given in <see cref="Secrets"/> under the same name is refused.
    /// </summary>
    public IReadOnlyDictionary<string, SecretProvider>? SecretProviders { get; init; }

    /// <summary>Storage <c>context.storage.get()</c> read on a context of the same engine and app, restored into the first context.</summary>
    public Blob? Storage { get; init; }

    /// <summary>Shows the browser window; default false. Devices ignore it. Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>
    /// Default timeout of one operation: an action, a wait, a read, and <c>App.OpenAsync</c> or <c>App.RestartAsync</c>. Without it an action, a wait,
    /// or a read gets 30 seconds, an app open or restart 120 seconds, and the engine's start 60 seconds. An agent
    /// step has its own, <c>ActAsync</c>'s timeout. There is no session deadline.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>
    /// Where screenshots, downloads, and recordings are written, from <see cref="Cwd"/>. Default: a fresh directory under the system temp directory,
    /// deleted when the last context is disposed of.
    /// </summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>The directory upload paths and relative files resolve against, <see cref="ArtifactsDir"/> included; default the current directory.</summary>
    public string? Cwd { get; init; }

    /// <summary>
    /// The agents <see cref="Context.Agent"/> runs, by name: <c>default</c> is the one an agent call without <see cref="ActOptions.Agent"/> uses. The model
    /// loads on the first agent call, not before. Upstream's <c>agents</c>.
    /// </summary>
    public IReadOnlyDictionary<string, AgentOptions>? Agents { get; init; }

    /// <summary>
    /// The replay cache of <c>Agent.ActAsync</c>; default off. Upstream's <c>cache</c>, which also takes a bare mode
    /// (<see cref="CacheMode.ReadWrite"/> converts): an unset <see cref="CacheConfig.Mode"/> is read-write, or read-only in CI.
    /// </summary>
    public CacheConfig? Cache { get; init; }

    /// <summary>Cancels opening and operations on every context. Close each open context even after cancelling. Upstream's <c>signal</c>, whose <c>AbortSignal</c> a <see cref="CancellationToken"/> stands for.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>The environment the config and its secrets resolve against; default the process environment. An engine reads the process environment itself.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>
    /// Engine-specific settings for this client alone, as upstream's <c>overrides</c>: on a device target,
    /// <c>MobileLaunchOptions.Device</c> selects one local device for it. Null uses the engine defaults.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>
    /// What happened outside operations, on any context:
    /// <list type="bullet">
    /// <item><description><see cref="SessionEvent.Notice"/>: progress such as provisioning, downloads, device leases.</description></item>
    /// <item><description><see cref="SessionEvent.Console"/>, <see cref="SessionEvent.PageError"/>, <see cref="SessionEvent.Network"/>, <see cref="SessionEvent.System"/>, <see cref="SessionEvent.Navigation"/>: what the app did on its own.</description></item>
    /// <item><description><see cref="SessionEvent.Failure"/>: a failure on a path no call awaited, such as a throwing route handler. The error can fail a call already in progress. Otherwise, the next call into that context fails before it reaches the engine. If the error is still pending at <see cref="Context.CloseAsync"/>, closing fails.</description></item>
    /// </list>
    /// Every event arrives with the host's secrets redacted, the <c>App.BasicAuth</c> password among them. What the listener throws is ignored. Upstream's <c>onEvent</c>, which replaces <c>onNotice</c>.
    /// </summary>
    public Action<SessionEvent>? OnEvent { get; init; }

    /// <summary>.NET-only: the wall clock every launched context's deadline and storage expiry reads, so a test can let a deadline pass without its timer running. Upstream reads <c>Date.now</c>. It governs no step budget: those keep the system clock.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>
/// <c>launch</c> from <c>@e2e-dev/core</c>: drive a browser or a device from plain code, with no test runner, config file, or report. It prepares
/// the engine, starts one worker, and opens the first context on it; <see cref="Context.CreateAsync"/> opens siblings beside it, any number
/// at once, on the same worker. Each context closes alone; the engine ends with the last context to close. Upstream's <c>core/launch.ts</c>.
/// </summary>
public static class Launch
{
    /// <summary>The finished steps a session keeps, what its agent reads as the steps before its own; a bot's session runs for days. Upstream's <c>RETAINED_STEPS</c>.</summary>
    internal const int RetainedSteps = 500;

    /// <summary>
    /// Launches <paramref name="engine"/>: prepares it (a first-run browser download, a device lease), starts one worker scope, and opens the first
    /// <see cref="Context"/> on it. <see cref="Context.CreateAsync"/> opens more beside it, any number at once, on the same worker. Contexts may share one
    /// engine instance across calls: each call starts its own scope. Close the context with <see cref="Context.CloseAsync"/>, even inside a test:
    /// each context closes alone, and the last one to close ends the engine. Its steps and videos stay out of the report. Upstream's <c>launch</c>.
    /// </summary>
    public static Task<Context> LaunchAsync(
        IEngine engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    ) => LaunchFamilyAsync(engine, null, null, options, cancellationToken, null);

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
            return Task.FromException<Context>(
                new TestException(
                    "INVALID_ARGUMENT",
                    "launch takes an engine as its first argument and got null: call the engine's factory, such as EngineManifest.DefineEngine(...)"
                )
            );
        }

        return LaunchFamilyAsync(null, engine, null, options, cancellationToken, null);
    }

    /// <summary>
    /// Launches a v2 engine (<see cref="Engine{TWorkerData}"/>), as upstream's <c>launch</c> takes the <c>Engine</c> a target declares: see
    /// <see cref="LaunchAsync(IEngine, LaunchOptions, CancellationToken)"/>. Its <c>Prepare</c> runs first, its <c>Start</c> opens one worker for the
    /// contexts, and each context is a handle that worker opens.
    /// </summary>
    public static Task<Context> LaunchAsync<TWorkerData>(
        Engine<TWorkerData> engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (engine is null)
        {
            return Task.FromException<Context>(
                new TestException(
                    "INVALID_ARGUMENT",
                    "launch takes an engine as its first argument and got null: pass an Engine<TWorkerData>"
                )
            );
        }

        return LaunchFamilyAsync(null, null, EngineDefinitions.Of(engine), options, cancellationToken, null);
    }

    /// <summary>
    /// Launches an engine that contributes fixtures (<see cref="IEngine{TFixtures}"/>), so each context it opens holds them as
    /// <see cref="Context.Members{TFixtures}"/>: upstream's <c>launch&lt;Engine&gt;</c>, whose context carries the engine's fixtures.
    /// </summary>
    public static Task<Context> LaunchAsync<TFixtures>(
        IEngine<TFixtures> engine,
        LaunchOptions? options = null,
        CancellationToken cancellationToken = default
    )
        where TFixtures : class =>
        LaunchFamilyAsync(engine, null, null, options, cancellationToken, (session, controls) =>
            engine.CreateFixtures(session, controls)
        );

    /// <summary>Opens the worker <c>launch</c> checked and its first context. Upstream's <c>launchFamily</c>.</summary>
    private static async Task<Context> LaunchFamilyAsync(
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        LaunchOptions? options,
        CancellationToken cancellationToken,
        Func<IEngineSession, Context, object?>? fixtures
    )
    {
        if (engine is null && handle is null && definition is null)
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

        ContextOptionChecks.CheckOverrides("launch", options.Overrides);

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

        var secrets = ResolveSecrets(options);
        var projectRoot = Path.GetFullPath(options.Cwd ?? Directory.GetCurrentDirectory());
        var cacheConfig = LaunchFamily.ResolveCacheConfig(options.Cache, projectRoot, options);
        var given = options.ArtifactsDir is null ? null : Path.GetFullPath(options.ArtifactsDir, projectRoot);

        // One event at a time whichever path it came by (a notice of prepare, an app event of a session, a cleanup warning).
        var hearing = new Lock();
        var listener = options.OnEvent;
        Action<SessionEvent>? onEvent = listener is null
            ? null
            : heard =>
            {
                lock (hearing)
                {
                    HeardEvents.Tell(listener, heard);
                }
            };
        void Warn(string message)
        {
            if (onEvent is not null)
            {
                onEvent(new SessionEvent.Notice(message));
            }
            else
            {
                HostLifecycle.WarnToProcess(message);
            }
        }

        LaunchFamily? family = null;
        Action withdrawSecrets = static () => { };
        try
        {
            var (opened, _) = await HostLifecycle
                .OpenWithOutputAsync(given, "e2e-core-", Warn, output => OpeningRedaction.RedactOpening(async () =>
                    {
                        var worker = await OpenWorkerAsync(
                                engine,
                                handle,
                                definition,
                                options,
                                projectRoot,
                                secrets,
                                signal,
                                onEvent,
                                shared => withdrawSecrets = shared,
                                concurrent: true
                            )
                            .ConfigureAwait(false);
                        return family = new LaunchFamily(
                            worker.Worker,
                            engine,
                            handle,
                            definition,
                            worker.Target,
                            projectRoot,
                            output,
                            secrets,
                            worker.AppIdentity,
                            worker.ReplayAppIdentity,
                            worker.StorageIdentity,
                            options,
                            agents is not null && agents.TryGetValue("default", out var configured)
                                ? configured
                                : new AgentOptions(),
                            signal,
                            worker.HostId,
                            worker.OnEvent,
                            worker.WithdrawSecrets,
                            worker.LaunchSharing,
                            linkedSignal,
                            fixtures,
                            cacheConfig
                        );
                    }))
                .ConfigureAwait(false);
            return await opened.OpenFirstAsync().ConfigureAwait(false);
        }
        catch (Exception) when (family is null)
        {
            linkedSignal.Dispose();
            withdrawSecrets();
            throw;
        }
    }

    /// <summary>What <see cref="OpenWorkerAsync"/> opened: the worker and what the contexts on it share.</summary>
    private sealed record OpenedWorker(
        StandaloneHost Worker,
        Action<SessionEvent>? OnEvent,
        string AppIdentity,
        string ReplayAppIdentity,
        string StorageIdentity,
        string Target,
        string HostId,
        Action WithdrawSecrets,
        Secrecy.Sharing LaunchSharing
    );

    /// <summary>Prepares the engine and starts one worker scope for <see cref="LaunchFamilyAsync"/>. Upstream's <c>openCoreHost</c> call and what leads to it.</summary>
    private static async Task<OpenedWorker> OpenWorkerAsync(
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        LaunchOptions options,
        string projectRoot,
        IReadOnlyDictionary<string, Secret> secrets,
        CancellationToken cancellation,
        Action<SessionEvent>? onEvent,
        Action<Action> shared,
        bool concurrent = false
    )
    {
        // Before the engine prepares with it: a failure there can quote a key only this environment holds.
        Secrecy.RegisterProviderKeys(options.Env);
        var target = definition?.Platform ?? engine?.Platform ?? handle!.Platform;
        var app = options.App;
        if (engine is not null)
        {
            TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, engine, "target \"" + target + "\" app");
        }
        else if (definition is not null)
        {
            TargetApps.CheckAllPermissions(
                app?.AllPermissions ?? false,
                definition.Name,
                false,
                "target \"" + target + "\" app"
            );
        }
        else
        {
            TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, handle!, "target \"" + target + "\" app");
        }
        TargetApps.CheckEnvironment(target, app?.Environment);
        var declaredApp = new AppConfig
        {
            Url = app?.Url,
            BasicAuth = app?.BasicAuth,
            BundleId = app?.BundleId,
            AppPath = app?.AppPath,
            LinkBase = app?.LinkBase,
            Identity = app?.Identity,
            Environment = app?.Environment,
            LaunchArguments = app?.LaunchArguments,
            LaunchArgumentValues = app?.LaunchArgumentValues,
            Permissions = app?.Permissions,
            AllPermissions = app?.AllPermissions ?? false,
        };
        // Shared before the engine checks the app and the overrides, so an error that echoes a secret is redacted (upstream's `shareLaunchSecrets` runs before `checkTargetApp`).
        // Values any context learns stay shared until the last context closes and the worker ends.
        IReadOnlyList<Secret> launchSecrets = [.. secrets.Values];
        var withdrawSecrets = Secrecy.ShareLaunchSecrets(launchSecrets, out var launchSharing);
        shared(withdrawSecrets);
        var appIdentity =
            engine is not null ? TargetApps.Validate(target, engine, declaredApp, options.Overrides)
            : definition is not null ? TargetApps.Validate(target, definition, declaredApp, options.Overrides)
            : TargetApps.Validate(target, handle!, declaredApp, options.Overrides);
        var resolved = TargetApps.ResolveTargetApp(target, declaredApp, projectRoot, appIdentity: appIdentity);
        var targetIdentity =
            engine is not null ? Sessions.TargetIdentity(target, target, engine, resolved)
            : definition is not null ? Sessions.TargetIdentity(target, target, definition, resolved)
            : Sessions.TargetIdentity(target, target, handle!, resolved);
        var storageIdentity = Sessions.StorageIdentity(targetIdentity);
        // The replay cache keys on the identity with the engine's replay profile folded in (upstream's `replayIdentity(target, options.overrides)`);
        // saved storage keeps the bare target identity.
        var replayIdentity =
            engine is not null ? Sessions.ReplayIdentity(target, target, engine, resolved, options.Overrides)
            : definition is not null ? Sessions.ReplayIdentity(target, target, definition, resolved, options.Overrides)
            : Sessions.ReplayIdentity(target, target, handle!, resolved, options.Overrides);
        // Checked before the engine prepares, and again as it restores: an expired or mismatched Blob downloads no browser and leases no device.
        if (options.Storage is { } storage)
        {
            StorageBlob.RestorableStorage("launch()", storage, storageIdentity, target, options.Clock);
        }
        // Hosts name their targets alike, so the engine gets a token per host to keep what it holds apart: a device session.
        // Random, so hosts in other processes or copies of this library differ too.
        var hostId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var worker = await Standalone
            .OpenWorkerAsync(
                new StandaloneHostOptions
                {
                    Engine = engine,
                    EngineHandle = handle,
                    Definition = definition,
                    App = handle is null && definition is null ? null : TargetApps.EngineAppInfoOf(resolved),
                    TargetName = target,
                    HostId = hostId,
                    ProjectRoot = projectRoot,
                    Env = options.Env,
                    CancellationToken = cancellation,
                    LaunchTimeout = options.Timeout ?? E2EDefaults.LaunchTimeout,
                    Concurrent = concurrent,
                    Headed = options.Headed,
                    Overrides = options.Overrides,
                    Notice = onEvent is null
                        ? null
                        : (_, message) => onEvent(new SessionEvent.Notice(OpenSession.Redact(message))),
                }
            )
            .ConfigureAwait(false);
        return new OpenedWorker(
            worker,
            onEvent,
            targetIdentity.AppIdentity,
            replayIdentity.AppIdentity,
            storageIdentity,
            target,
            hostId,
            withdrawSecrets,
            launchSharing
        );
    }

    /// <summary>
    /// The secrets a launch holds: a value given in code, a provider's function, or, for an entry left <see langword="null"/>, the
    /// <c>E2E_SECRET_&lt;NAME&gt;</c> variable. A given value or provider wins over the variable. Upstream's <c>resolveLaunchConfig</c> mapping of
    /// <c>options.secrets</c> and its <c>resolveSecrets</c> (<c>core/launch.ts</c>, <c>config/resolve.ts</c>).
    /// </summary>
    private static Dictionary<string, Secret> ResolveSecrets(LaunchOptions options)
    {
        var resolved = new Dictionary<string, Secret>(StringComparer.Ordinal);
        var names = new List<string>();
        foreach (var name in (options.Secrets?.Keys ?? []).Concat(options.SecretProviders?.Keys ?? []))
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ConfigurationException("INVALID_CONFIG", "launch secrets are named by a non-empty string");
            }

            if (names.Contains(name, StringComparer.Ordinal))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"launch secret \"{name}\" is given as a value and as a provider; give one"
                );
            }

            if (options.SecretProviders?.GetValueOrDefault(name) is null && options.Secrets?.ContainsKey(name) != true)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"launch secret \"{name}\" has no provider function"
                );
            }

            names.Add(name);
        }

        E2EConfig.CheckEnvNameCollisions("E2E_SECRET", "secrets", names);
        foreach (var name in names)
        {
            if (options.SecretProviders is { } providers && providers.TryGetValue(name, out var provider))
            {
                resolved[name] = Secret.Create(name, provider, "generic-secret");
                continue;
            }

            var variable = E2E.Secrets.EnvironmentVariable(name);
            var value = options.Secrets![name];
            if (value is null)
            {
                value = options.Env is { } env
                    ? env.TryGetValue(variable, out var fromEnv)
                        ? fromEnv
                        : null
                    : Environment.GetEnvironmentVariable(variable);
                if (value is null)
                {
                    throw new ConfigurationException(
                        "INVALID_CONFIG",
                        $"secret \"{name}\" has no value; set {variable}"
                    );
                }
            }

            if (!ConfigSecrets.IsSecretValue(value))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"launch secret \"{name}\" must be a string of at least {Secret.MinLength.ToString(CultureInfo.InvariantCulture)} characters, so that redacting it does not take ordinary text with it"
                );
            }

            resolved[name] = Secret.Create(name, value, "generic-secret");
        }

        return resolved;
    }
}

/// <summary>
/// The worker <see cref="Launch.LaunchAsync(IEngine, LaunchOptions, CancellationToken)"/> opened and what every context on it shares: it opens the first
/// context, and each <see cref="Context.CreateAsync"/> opens a sibling beside it, on the same worker. Each context closes alone, and the worker ends when the
/// last one has closed. Upstream's <c>Family</c> and its <c>openContext</c>, <c>closeContext</c> and <c>createSibling</c> (<c>core/launch.ts</c>).
/// </summary>
internal sealed class LaunchFamily
{
    private readonly StandaloneHost _host;
    private readonly IEngine? _engine;
    private readonly EngineHandle? _handle;
    private readonly Engine<object>? _definition;
    private readonly string _target;
    private readonly string _projectRoot;
    private readonly HostOutput _output;
    private readonly IReadOnlyDictionary<string, Secret> _secrets;
    private readonly string _appIdentity;
    private readonly string _replayAppIdentity;
    private readonly string _engineName;
    private readonly CacheConfig _cacheConfig;
    private readonly string _storageIdentity;
    private readonly Func<IEngineSession, Context, object?>? _fixtures;
    private readonly LaunchOptions _options;
    private readonly AgentOptions _agent;
    private readonly CancellationToken _signal;
    private readonly string _hostId;
    private readonly Action<SessionEvent>? _onEvent;
    private readonly Action _withdrawSecrets;
    private readonly Secrecy.Sharing _launchSharing;
    private readonly Lock _gate = new();
    private readonly HashSet<ContextLifetime> _open = [];

    /// <summary>What closing a context that failed to open found: its opener met the opening's failure, so the first context's close reports these. Upstream's <c>lostCleanups</c>.</summary>
    private readonly List<Exception> _lostCleanups = [];

    private readonly Lazy<Task> _disposing;

    /// <summary>Ends the worker, once, when the last open context closed; what that found. Upstream's <c>closeHost</c> call in <c>closeContext</c>.</summary>
    private Task<List<Exception>>? _hostClose;
    private readonly IDisposable _ownedSignal;

    public LaunchFamily(
        StandaloneHost host,
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        string target,
        string projectRoot,
        HostOutput output,
        IReadOnlyDictionary<string, Secret> secrets,
        string appIdentity,
        string replayAppIdentity,
        string storageIdentity,
        LaunchOptions options,
        AgentOptions agent,
        CancellationToken signal,
        string hostId,
        Action<SessionEvent>? onEvent,
        Action withdrawSecrets,
        Secrecy.Sharing launchSharing,
        IDisposable ownedSignal,
        Func<IEngineSession, Context, object?>? fixtures,
        CacheConfig cacheConfig
    )
    {
        _ownedSignal = ownedSignal;
        _host = host;
        _engine = engine;
        _handle = handle;
        _definition = definition;
        _target = target;
        _projectRoot = projectRoot;
        _output = output;
        _secrets = secrets;
        _appIdentity = appIdentity;
        _replayAppIdentity = replayAppIdentity;
        _engineName = definition?.Name ?? engine?.Name ?? handle!.Name;
        _cacheConfig = cacheConfig;
        _storageIdentity = storageIdentity;
        _fixtures = fixtures;
        _options = options;
        _agent = agent;
        _signal = signal;
        _hostId = hostId;
        _onEvent = onEvent;
        _withdrawSecrets = withdrawSecrets;
        _launchSharing = launchSharing;
        _disposing = new Lazy<Task>(DisposeAllCoreAsync);
    }

    /// <summary>Set once the family is being closed as a whole (a test's end) or its worker is ending with the last context: no context opens after it.</summary>
    private bool Closing => _disposing.IsValueCreated || HostClosing;

    private bool HostClosing
    {
        get
        {
            lock (_gate)
            {
                return _hostClose is not null;
            }
        }
    }

    /// <summary>
    /// The replay cache <c>launch()</c> was given, resolved as <c>resolveCacheConfig</c> resolves a config's: an unset mode is
    /// <see cref="CacheMode.ReadWrite"/>, demoted to <see cref="CacheMode.ReadOnly"/> in CI unless a store is set, and an explicit mode is
    /// honored as written. The directory resolves against the project root, and a non-blank <c>E2E_CACHE_DIR</c> replaces it beside no
    /// custom store, as a config's does; off when none was given (<c>launch</c>'s <c>cache ?? 'off'</c>).
    /// </summary>
    internal static CacheConfig ResolveCacheConfig(CacheConfig? cache, string projectRoot, LaunchOptions options)
    {
        if (cache is null)
        {
            return new CacheConfig { Mode = CacheMode.Off };
        }

        string? Variable(string name) =>
            options.Env is { } env ? env.GetValueOrDefault(name) : Environment.GetEnvironmentVariable(name);

        if (string.IsNullOrWhiteSpace(cache.Directory))
        {
            throw new ConfigurationException("INVALID_CONFIG", "cache.dir must be a non-empty path");
        }

        var mode = cache.Mode
            ?? (E2EConfig.IsCi(Variable) && cache.Store is null ? CacheMode.ReadOnly : CacheMode.ReadWrite);
        if (cache.Strict && mode == CacheMode.Off)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "cache.strict replays recordings, so it needs the replay cache: cache mode is 'off'"
            );
        }

        var directory = cache.Directory;
        if (
            cache.Store is null
            && Variable("E2E_CACHE_DIR") is { Length: > 0 } shared
            && !string.IsNullOrWhiteSpace(shared)
        )
        {
            directory = E2EConfig.ExpandHome(shared);
        }

        return new CacheConfig
        {
            Mode = mode,
            Directory = Path.IsPathFullyQualified(directory) ? directory : Path.GetFullPath(directory, projectRoot),
            Strict = cache.Strict,
            Store = cache.Store,
        };
    }

    /// <summary>The engine's own session behind a context, which a typed launch builds its fixtures from.</summary>
    private static IEngineSession EngineSessionOf(StandaloneAttempt attempt) =>
        attempt.Session.EngineOrNull is { } started
            ? EngineSession.Unwrap(started)
            : throw new InvalidOperationException(
                "The session runs an engine handle, which has no engine session to build fixtures from."
            );

    /// <summary>What every call on a context closed fails with, as the docs promise for each operation after <c>close()</c>. Upstream's <c>disposedOf</c>.</summary>
    private static InfrastructureException DisposedOf() => new("CANCELLED", "the context is closed");

    /// <summary>Closes every context the launch made, then the engine, then the output directory. Upstream's <c>disposeAll</c>.</summary>
    public Task DisposeAllAsync() => _disposing.Value;

    /// <summary>Opens the first context.</summary>
    public async Task<Context> OpenFirstAsync()
    {
        try
        {
            return await OpenContextAsync(
                    new ContextRequest("launch()", null, _options.Storage, default, _options.Overrides),
                    first: true
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            try
            {
                await DisposeAllAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                // What closing the opening context already joined to the failure is reported once.
                var known = Flatten(cause);
                var more = Flatten(cleanup).FindAll(error => !known.Contains(error));
                if (more.Count > 0)
                {
                    throw new AggregateException(
                        $"launch failed, and so did closing what it opened: {cause.Message}",
                        [cause, .. more]
                    );
                }
            }

            // Nothing new was found closing: the caller meets the opening's failure as it was.
            ExceptionDispatchInfo.Capture(cause).Throw();
            throw;
        }
    }

    /// <summary>Opens a sibling context on the same worker. Upstream's <c>createSibling</c>.</summary>
    private Task<Context> CreateSiblingAsync(ContextOptions options)
    {
        string? name;
        Blob? storage;
        CancellationToken signal;
        object? overrides;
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

            name = options.Name is null ? null : ContextOptionChecks.CheckContextName(options.Name);
            (storage, _) = ContextOptionChecks.ContextState("context.create()", options);
            overrides = ContextOptionChecks.CheckOverrides("context.create()", options.Overrides);
            signal = options.Signal ?? default;
            if (storage is not null)
            {
                StorageBlob.RestorableStorage("context.create()", storage, _storageIdentity, _target, _options.Clock);
            }
        }
#pragma warning disable CA1031 // A create() refused before anything is awaited rejects as one nobody handled, whatever refused it.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            return Task.FromException<Context>(cause);
        }

        return OpenContextAsync(new ContextRequest("context.create()", name, storage, signal, overrides), first: false);
    }

    /// <summary>Opens one context of the family. Upstream's <c>openContext</c>.</summary>
    private async Task<Context> OpenContextAsync(ContextRequest request, bool first)
    {
        var abandoned = new CancellationTokenSource();
        var linked = CancellationTokenSource.CreateLinkedTokenSource(request.Signal, abandoned.Token, _signal);
        var own = new ContextLifetime(this, abandoned, linked, first);
        bool refused;
        lock (_gate)
        {
            // Reserved in the same hold that checks the worker is not ending, so a last close cannot slip between: it then keeps the worker for this opening.
            refused = Closing;
            if (!refused)
            {
                _open.Add(own);
            }
        }

        if (refused)
        {
            linked.Dispose();
            abandoned.Dispose();
            throw DisposedOf();
        }

        try
        {
            // Checked again past the engine's preparation, which can take long enough for a Blob to expire.
            var state = request.Storage is { } storage
                ? await StorageBlob
                    .RestoredStorageAsync(request.Api, storage, _storageIdentity, _target, linked.Token, _options.Clock)
                    .ConfigureAwait(false)
                : null;
            own.Cache =
                _cacheConfig.Mode == CacheMode.Off
                    ? null
                    : CacheContexts.CreateAgentCacheContext(
                        _cacheConfig,
                        _projectRoot,
                        0,
                        "@e2e-dev/core",
                        $"core:{request.Name ?? "default"}",
                        new CacheTargetIdentity(_target, _target, _engineName, _replayAppIdentity)
                    );
            own.Opening = OpeningRedaction.RedactOpening(() =>
                _host.OpenAttemptAsync(SessionOptions(own, request, state), linked.Token, hosted: true)
            );
            own.Attempt = await own.Opening.ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            own.FailedToOpen = true;
            await CloseLostAsync(own, cause).ConfigureAwait(false);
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
            attempt.Session.Remember(_secrets.Values);
            if (!ContextOwner.IsLaunchedContext(attempt.Session.Context.Context))
            {
                throw new InfrastructureException(
                    "WORKER_PROTOCOL",
                    "the context fixture of a launch() attempt is not a launched context"
                );
            }

            var built = attempt.Session.Context.Context!;
            built.SetStorage(new ContextStorage(attempt.Session, _storageIdentity, _target, _engineName));
            built.SetSecrets(_secrets);
            if (_fixtures is not null)
            {
                // A factory's failure can quote a configured secret, as an engine open's can: sanitize it the same way.
                built.FixturesSlot = await OpeningRedaction
                    .RedactOpening(() => Task.FromResult(_fixtures(EngineSessionOf(attempt), built)))
                    .ConfigureAwait(false);
            }
        }
        catch (Exception cause)
        {
            own.FailedToOpen = true;
            await CloseLostAsync(own, cause).ConfigureAwait(false);
            throw;
        }

        // The engine's members can take a while to build; a close of this context or of the family, or a signal, meanwhile closes it.
        if (own.Closing.IsValueCreated || Closing || linked.IsCancellationRequested)
        {
            own.FailedToOpen = true;
            var cancelled = new InfrastructureException(
                "CANCELLED",
                "the context was disposed of or cancelled while it was opening"
            );
            await CloseLostAsync(own, cancelled).ConfigureAwait(false);
            throw cancelled;
        }

        return attempt.Session.Context.Context!;
    }

    /// <summary>
    /// Closes the context that failed to open. Its caller meets the opening's failure, so what the close finds goes to the last context's close, unless this
    /// is the last: then it is joined to the failure, as upstream's <c>openContext</c> does.
    /// </summary>
    private async Task CloseLostAsync(ContextLifetime own, Exception opening)
    {
        try
        {
            await own.Closing.Value.ConfigureAwait(false);
        }
        catch (Exception cleanup)
        {
            throw new AggregateException(
                $"context.create() failed, and so did closing what it opened: {opening.Message}",
                [opening, .. Flatten(cleanup)]
            );
        }
    }

    /// <summary>
    /// Ends one context alone: its calls, recordings and engine handle. The worker ends with the last open context, which also reports what the contexts
    /// that failed to open could not clean up. Upstream's <c>closeContext</c> and <c>closeOwn</c>.
    /// </summary>
    private async Task CloseOwnAsync(ContextLifetime own)
    {
        // Yields first: a cancellation it signals can call close() again synchronously, from a cancel callback, and that call joins this close.
        await Task.Yield();
        var errors = new List<Exception>();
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

            if (opened is not null)
            {
                // Cancellation cuts running calls at the attempt's close. Only steps verified before close can confirm recordings.
                var settlement = opened.Session.BudgetCancelled
                    ? null
                    : own.Failures.Settlement(opened.Session.Recorder);
                List<Func<Task>>? closers = own.Cache is null
                    ? null
                    :
                    [
                        () =>
                            Time.WaitAtMost(
                                Task.Run(() => CacheContexts.SettleStagedTraces(own.Cache, settlement)),
                                E2EDefaults.CleanupTimeout
                            ),
                    ];
                errors.AddRange(await HostLifecycle.CloseSessionAsync(opened, closers ?? []).ConfigureAwait(false));
            }
        }
        catch (Exception cause)
        {
            errors.Add(cause);
        }

        bool last;
        lock (_gate)
        {
            _open.Remove(own);
            last = _open.Count == 0;
            if (last)
            {
                // The worker is ending from here on: a create() racing this close is refused, not opened on it.
                _ = CloseHostOnceLocked();
            }
            else if (own.FailedToOpen)
            {
                // Published with the removal, so the last close cannot drain the list before it: the caller meets the opening's failure.
                _lostCleanups.AddRange(errors);
            }
        }

        own.Linked.Dispose();
        own.Abandoned.Dispose();
        if (last)
        {
            errors.AddRange(await CloseHostOnceAsync().ConfigureAwait(false));
        }
        else if (own.FailedToOpen)
        {
            // The caller receives the opening error. The last close reports any cleanup failures.
            return;
        }

        HostLifecycle.ThrowClosingErrors(errors, "disposing of the context");
    }

    /// <summary>Ends the worker, then the output directory, once, whichever close of the family gets there first; every caller gets what it found.</summary>
    private Task<List<Exception>> CloseHostOnceAsync()
    {
        lock (_gate)
        {
            return CloseHostOnceLocked();
        }
    }

    private Task<List<Exception>> CloseHostOnceLocked() => _hostClose ??= CloseHostCoreAsync();

    private async Task<List<Exception>> CloseHostCoreAsync()
    {
        await Task.Yield();
        try
        {
            return await HostLifecycle
                .CloseHostAsync(
                    () =>
                    {
                        lock (_gate)
                        {
                            IReadOnlyList<Exception> lost = [.. _lostCleanups];
                            _lostCleanups.Clear();
                            return Task.FromResult(lost);
                        }
                    },
                    _host,
                    _output
                )
                .ConfigureAwait(false);
        }
        finally
        {
            _withdrawSecrets();

            _ownedSignal.Dispose();
        }
    }

    private async Task DisposeAllCoreAsync()
    {
        await Task.Yield();
        ContextLifetime[] open;
        lock (_gate)
        {
            open = [.. _open];
        }

        // Each context's close throws what it found, as a program meets it; the last of them ends the worker.
        var errors = new List<Exception>();
        foreach (var result in await Task.WhenAll(open.Select(CloseSettledAsync)).ConfigureAwait(false))
        {
            errors.AddRange(result);
        }

        if (open.Length == 0)
        {
            // Every context closed before, and the last of them ended the worker: its errors are reported again, as a joined close does.
            errors.AddRange(await CloseHostOnceAsync().ConfigureAwait(false));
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
        var agents = _options.Agents;
        var maker = new SiblingMaker(this, own);
        Func<Task> close = () => own.Closing.Value;
        return new E2ESessionOptions
        {
            Clock = _options.Clock,
            Engine = _engine,
            EngineHandle = _handle,
            Definition = _definition,
            WorkerData = _host.WorkerData,
            TargetName = _target,
            ProjectRoot = _projectRoot,
            ResultsDirectory = _output.Dir,
            AppIdentity = _appIdentity,
            ReplayAppIdentity = _replayAppIdentity,
            BaseUrl = _options.App?.Url,
            BasicAuth = _options.App?.BasicAuth,
            BundleId = _options.App?.BundleId,
            AppPath = _options.App?.AppPath,
            LaunchArguments = _options.App?.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(_options.App?.LaunchArgumentValues),
            Permissions = _options.App?.Permissions,
            AllPermissions = _options.App?.AllPermissions ?? false,
            TestTitle = $"core:{request.Name ?? Context.DefaultName}",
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
            Cache = null,
            CacheEnabled = false,
            CacheMode = CacheMode.Off,
            AgentCache = own.Cache,
            EmitRunEvents = false,
            // No session deadline: each operation keeps its own timeout.
            TestTimeout = Timeout.InfiniteTimeSpan,
            ActionTimeout = _options.Timeout ?? E2EDefaults.ActionTimeout,
            AssertionTimeout = _options.Timeout ?? E2EDefaults.AssertionTimeout,
            LaunchTimeout = _options.Timeout ?? E2EDefaults.LaunchTimeout,
            Headed = _options.Headed,
            Overrides = request.Overrides,
            HostId = _hostId,
            LaunchSharing = _launchSharing,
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
            State = restored,
            ContextOwner = new ContextOwner(maker, request.Name, request.Name ?? "default", close) { Launched = true },
        };
    }

    /// <summary>What opens a context: the call, the name it took, the storage it restores, the signal that cancels it, and its engine-specific settings.</summary>
    private sealed record ContextRequest(
        string Api,
        string? Name,
        Blob? Storage,
        CancellationToken Signal,
        object? Overrides = null
    );

    /// <summary>What a context holds of its own, from the start of its opening until its close finished. Upstream's <c>ContextLifetime</c> (<c>closeOwn</c>'s closure).</summary>
    private sealed class ContextLifetime
    {
        public ContextLifetime(
            LaunchFamily family,
            CancellationTokenSource abandoned,
            CancellationTokenSource linked,
            bool first
        )
        {
            First = first;
            Abandoned = abandoned;
            Linked = linked;
            Closing = new Lazy<Task>(() => family.CloseOwnAsync(this));
        }

        /// <summary>Whether this is the first context, whose opener closes the family when it fails to open.</summary>
        public bool First { get; }

        /// <summary>The replay cache of this context's agent steps, settled when it closes.</summary>
        public AgentCacheContext? Cache { get; set; }

        /// <summary>Aborts the opening when the context is closed before it is open.</summary>
        public CancellationTokenSource Abandoned { get; }

        /// <summary>The signal of the context: the caller's, the abandoned one, and the launch's.</summary>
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
}
