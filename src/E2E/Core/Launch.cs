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
    /// Secret values by name, at least 6 characters each. An agent receives one by name only. The values
    /// are redacted from what <c>Screen.Tree()</c> and the agent read, and from the errors a context throws.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Secrets { get; init; }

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
    /// deleted when the first context is disposed of.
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
    /// What happened outside operations, on any context:
    /// <list type="bullet">
    /// <item><description><see cref="SessionEvent.Notice"/>: progress such as provisioning, downloads, device leases.</description></item>
    /// <item><description><see cref="SessionEvent.Console"/>, <see cref="SessionEvent.PageError"/>, <see cref="SessionEvent.Network"/>, <see cref="SessionEvent.System"/>, <see cref="SessionEvent.Navigation"/>: what the app did on its own.</description></item>
    /// </list>
    /// Every event arrives with the host's secrets redacted, the <c>App.BasicAuth</c> password among them. What the listener throws is ignored. Upstream's <c>onEvent</c>, which replaces <c>onNotice</c>.
    /// </summary>
    public Action<SessionEvent>? OnEvent { get; init; }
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
    ) => LaunchFamilyAsync(engine, null, options, cancellationToken, null);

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

        return LaunchFamilyAsync(null, engine, options, cancellationToken, null);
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
        LaunchFamilyAsync(engine, null, options, cancellationToken, (session, controls) =>
            engine.CreateFixtures(session, controls)
        );

    /// <summary>Opens the worker <c>launch</c> checked and its first context. Upstream's <c>launchFamily</c>.</summary>
    private static async Task<Context> LaunchFamilyAsync(
        IEngine? engine,
        EngineHandle? handle,
        LaunchOptions? options,
        CancellationToken cancellationToken,
        Func<IEngineSession, Context, object?>? fixtures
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
        var cacheConfig = LaunchFamily.ResolveCacheConfig(options.Cache, projectRoot, options);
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
                            worker.AppIdentity,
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
            return await opened.OpenFirstAsync(guest, owner, seat).ConfigureAwait(false);
        }
        catch (Exception opening) when (family is null)
        {
            linkedSignal.Dispose();
            withdrawSecrets();

            // The seats are settled whatever the opening failed with.
            guest.Failed(opening);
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

    /// <summary>What <see cref="OpenWorkerAsync"/> opened: the worker and what the contexts on it share.</summary>
    private sealed record OpenedWorker(
        StandaloneHost Worker,
        Action<SessionEvent>? OnEvent,
        string AppIdentity,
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
        var targetIdentity = engine is not null
            ? Sessions.TargetIdentity(target, target, engine, resolved)
            : Sessions.TargetIdentity(target, target, handle!, resolved);
        var storageIdentity = Sessions.StorageIdentity(targetIdentity);
        // Checked before the engine prepares, and again as it restores: an expired or mismatched Blob downloads no browser and leases no device.
        if (options.Storage is { } storage)
        {
            StorageBlob.RestorableStorage("launch()", storage, storageIdentity, target);
        }
        var withdrawStatic = Secrecy.ShareStaticSecrets(
            secrets.Select(pair => E2E.Secret.Create(pair.Key, pair.Value))
        );
        // Values any context learns stay shared until the last context closes and the worker ends.
        var launchSharing = new Secrecy.Sharing();
        var withdrawSecrets = () =>
        {
            withdrawStatic();
            launchSharing.Withdraw();
        };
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
                    LaunchTimeout = options.Timeout ?? E2EDefaults.LaunchTimeout,
                    Concurrent = concurrent,
                    Headed = options.Headed,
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
            storageIdentity,
            target,
            hostId,
            withdrawSecrets,
            launchSharing
        );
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
/// context, and each <see cref="Context.CreateAsync"/> opens a sibling beside it, on the same worker. Each context closes alone, and the worker ends when the
/// last one has closed. Upstream's <c>Family</c> and its <c>openContext</c>, <c>closeContext</c> and <c>createSibling</c> (<c>core/launch.ts</c>).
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
    private readonly string _appIdentity;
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
        string appIdentity,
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
        _target = target;
        _projectRoot = projectRoot;
        _output = output;
        _secrets = secrets;
        _appIdentity = appIdentity;
        _engineName = engine?.Name ?? handle!.Name;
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
    /// The replay cache <c>launch()</c> was given, with its directory resolved against the project root and the
    /// <c>E2E_CACHE_DIR</c> variable replacing it beside no custom store, as a config's does; off when none was given.
    /// </summary>
    internal static CacheConfig ResolveCacheConfig(CacheConfig? cache, string projectRoot, LaunchOptions options)
    {
        if (cache is null)
        {
            return new CacheConfig { Mode = CacheMode.Off };
        }

        if (cache.Strict && cache.Mode == CacheMode.Off)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "cache.strict needs the replay cache: cache must be on for a strict replay to fail a step it does not replay whole"
            );
        }

        var directory = cache.Directory;
        if (
            cache.Store is null
            && (
                options.Env is { } env
                    ? env.TryGetValue("E2E_CACHE_DIR", out var variable)
                        ? variable
                        : null
                    : Environment.GetEnvironmentVariable("E2E_CACHE_DIR")
            )
                is { Length: > 0 } shared
            && !string.IsNullOrWhiteSpace(shared)
        )
        {
            directory = shared;
        }

        return new CacheConfig
        {
            Mode = cache.Mode,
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

    /// <summary>Hands a test the worker this seat was reserved for; false when the test gave the seat up.</summary>
    public bool TakeBy(IGuestSeat<IGuestHost, bool> seat) => _owned = seat.Take(new FamilyHost(this));

    /// <summary>Closes every context still open, then the engine, then the output directory: what a test's end does with a worker it launched. Upstream's <c>disposeAll</c>.</summary>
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
                .Opening(
                    OpenContextAsync(
                        new ContextRequest("launch()", null, null, _options.Storage, default),
                        guest,
                        first: true
                    )
                )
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
        NamedContext? named;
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
            var (storage, _) = ContextOptionChecks.ContextState("context.create()", options);
            if (storage is not null)
            {
                StorageBlob.RestorableStorage("context.create()", storage, _storageIdentity, _target);
            }

            var owner = SessionGuests.CurrentGuests();
            if (owner is null)
            {
                named = null;
                guest = SessionGuests.SessionGuest();
            }
            else
            {
                // Reserved across the test, whichever create() made the context, before anything is awaited: a second one of the name is refused however long this one takes.
                named = name is null ? owner.Names.TakeUnnamed() : owner.Names.Take(name);
                guest = SessionGuests.OwnedGuestOf(owner, named, "context.CreateAsync()");
            }
        }
#pragma warning disable CA1031 // A create() refused before anything is awaited rejects as one nobody handled, whatever refused it.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            return Task.FromException<Context>(cause);
        }

        return guest.Opening(OpenSiblingAsync(named, guest, options));
    }

    private async Task<Context> OpenSiblingAsync(NamedContext? named, ISessionGuest guest, ContextOptions options)
    {
        try
        {
            return await OpenContextAsync(
                    new ContextRequest(
                        "context.create()",
                        named,
                        options.Name,
                        options.Storage,
                        options.Signal ?? default
                    ),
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
                named?.Release();
            }
            else
            {
                named?.GiveBack();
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
        var own = new ContextLifetime(this, guest, request.Named, abandoned, linked, first);
        lock (_gate)
        {
            // Counted among the family's contexts while it opens: the first context's close ends it too.
            _open.Add(own);
        }

        try
        {
            // Checked again past the engine's preparation, which can take long enough for a Blob to expire.
            var state = request.Storage is { } storage
                ? await StorageBlob
                    .RestoredStorageAsync(request.Api, storage, _storageIdentity, _target, linked.Token)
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
                        new CacheTargetIdentity(_target, _target, _engineName, _appIdentity)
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
            attempt.Session.Remember(_secrets.Select(pair => E2E.Secret.Create(pair.Key, pair.Value)));
            if (!ContextOwner.IsLaunchedContext(attempt.Session.Context.Context))
            {
                throw new InfrastructureException(
                    "WORKER_PROTOCOL",
                    "the context fixture of a launch() attempt is not a launched context"
                );
            }

            var built = attempt.Session.Context.Context!;
            built.SetStorage(new ContextStorage(attempt.Session, _storageIdentity, _target, _engineName));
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

        var context = attempt.Session.Context.Context!;
        if (!guest.Attach(new GuestSession(_projectRoot, attempt, () => own.Closing.Value)))
        {
            await own.Closing.Value.ConfigureAwait(false);
            throw new InfrastructureException("CANCELLED", "the test that opened the context ended before it was open");
        }

        return context;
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
        catch (Exception cleanup) when (own.First)
        {
            // The first context's opener closes the family and reports it (OpenFirstAsync).
            _ = cleanup;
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
                errors.AddRange(
                    await HostLifecycle.CloseGuestSessionAsync(opened, own.Guest, closers).ConfigureAwait(false)
                );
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
        }

        own.Named?.Release();
        own.Linked.Dispose();
        own.Abandoned.Dispose();
        if (last)
        {
            errors.AddRange(await CloseHostOnceAsync().ConfigureAwait(false));
        }
        else if (own.FailedToOpen)
        {
            // The caller receives the opening error. The last close reports any cleanup failures.
            lock (_gate)
            {
                _lostCleanups.AddRange(errors);
            }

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
            // A test that launched the worker keeps its secrets shared until the test ends.
            if (!_owned)
            {
                _withdrawSecrets();
            }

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
        var named = request.Named;
        var agents = _options.Agents;
        var maker = new SiblingMaker(this, own);
        Func<Task> close = () => own.Closing.Value;
        return new E2ESessionOptions
        {
            Engine = _engine,
            EngineHandle = _handle,
            TargetName = _target,
            ProjectRoot = _projectRoot,
            ResultsDirectory = _output.Dir,
            AppIdentity = _appIdentity,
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
            Mirror = own.Guest.Mirror,
            OnScreenshot = own.Guest.Screenshot,
            OnRecording = own.Guest.Recording,
            OnRecordingLink = own.Guest.RecordingLink,
            OnDownload = own.Guest.Download,
            // A test that keeps videos keeps one of each context it opens too, when the engine can record it; a program's own context records none.
            VideoRecording = own.Guest.RecordsVideo ? new VideoRecording(Keep.Always, VideoPolicy.BestEffort) : null,
            State = restored,
            ContextOwner = new ContextOwner(maker, request.Name, named?.Key ?? request.Name ?? "default", close)
            {
                Launched = true,
            },
        };
    }

    /// <summary>What opens a context: the call, the name it took, the storage it restores, and the signal that cancels it.</summary>
    private sealed record ContextRequest(
        string Api,
        NamedContext? Named,
        string? Name,
        Blob? Storage,
        CancellationToken Signal
    );

    /// <summary>What a context holds of its own, from the start of its opening until its close finished. Upstream's <c>ContextLifetime</c> (<c>closeOwn</c>'s closure).</summary>
    private sealed class ContextLifetime
    {
        public ContextLifetime(
            LaunchFamily family,
            ISessionGuest guest,
            NamedContext? named,
            CancellationTokenSource abandoned,
            CancellationTokenSource linked,
            bool first
        )
        {
            Guest = guest;
            Named = named;
            First = first;
            Abandoned = abandoned;
            Linked = linked;
            Closing = new Lazy<Task>(() => family.CloseOwnAsync(this));
        }

        public ISessionGuest Guest { get; }

        public NamedContext? Named { get; }

        /// <summary>Whether this is the first context, whose opener closes the family when it fails to open.</summary>
        public bool First { get; }

        /// <summary>The replay cache of this context's agent steps, settled when it closes.</summary>
        public AgentCacheContext? Cache { get; set; }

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

        // A launched session's secrets are its host's: the host's own `Release` stops sharing them.
        public void Release() { }
    }
}
