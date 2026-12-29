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

    /// <summary>Arguments every fresh launch of the app takes, as a list.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Arguments every fresh launch of the app takes, as an object of argument name to value; see <see cref="AppConfig.LaunchArgumentValues"/>. At most one of this and <see cref="LaunchArguments"/> is set.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    /// <summary>Permissions the app holds, by name.</summary>
    public IReadOnlyDictionary<string, AppPermissionState>? Permissions { get; init; }

    /// <summary><c>app.permissions: 'all'</c>.</summary>
    public bool AllPermissions { get; init; }
}

/// <summary>
/// Settings shared by every client of a runtime: what <see cref="Launch.Prepare(E2E.Engine.IEngine, PrepareOptions)"/> is given once. Upstream's
/// <c>PrepareOptions</c> (<c>core/launch.ts</c>).
/// </summary>
public record PrepareOptions
{
    /// <summary>The app: <see cref="LaunchApp.Url"/> on a browser; <see cref="LaunchApp.BundleId"/> or <see cref="LaunchApp.AppPath"/> on a device.</summary>
    public LaunchApp? App { get; init; }

    /// <summary>
    /// Names the app under test (upstream's <c>appIdentity</c>). Recordings and storage are reused only for the same app. Unset, the engine's
    /// <see cref="E2E.Engine.IEngine.AppIdentity"/>.
    /// </summary>
    public string? AppIdentity { get; init; }

    /// <summary>What the runtime is: <c>test</c>, <c>staging</c>, or <c>production</c> (upstream's <c>environment</c>). Defaults to <c>test</c>.</summary>
    public string? Environment { get; init; } = "test";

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
    /// deleted when the last context of a direct launch is disposed of, or when the <see cref="PreparedEngine"/> is.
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

    /// <summary>The environment the config and its secrets resolve against; default the process environment. An engine reads the process environment itself.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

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

/// <summary>What <see cref="Launch.LaunchAsync(E2E.Engine.IEngine, E2E.LaunchOptions, System.Threading.CancellationToken)"/> is given. Upstream's <c>LaunchOptions</c> (<c>core/launch.ts</c>).</summary>
public sealed record LaunchOptions : PrepareOptions
{
    /// <summary>Storage <c>context.storage.get()</c> read on a context of the same engine and app, restored into the first context.</summary>
    public Blob? Storage { get; init; }

    /// <summary>Cancels opening and operations on every context. Close each open context even after cancelling. Upstream's <c>signal</c>, whose <c>AbortSignal</c> a <see cref="CancellationToken"/> stands for.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>
    /// Engine-specific settings for this client alone, as upstream's <c>overrides</c>: on a device target,
    /// <c>MobileLaunchOptions.Device</c> selects one local device for it. Null uses the engine defaults.
    /// </summary>
    public object? Overrides { get; init; }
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
                    "launch takes an engine as its first argument and got null: pass an Engine<TWorkerData> such as WebEngine.Create()"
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

    /// <summary>
    /// Shares one runtime across independent clients until the returned owner is disposed. Nothing starts before the first
    /// <see cref="LaunchAsync(PreparedEngine, ContextOptions, CancellationToken)"/>, which resolves <paramref name="options"/> for every client. Upstream's <c>prepare</c>.
    /// </summary>
    public static PreparedEngine Prepare(IEngine engine, PrepareOptions? options = null) =>
        PrepareFamily(engine, null, null, options, null);

    /// <summary>Prepares an engine handle (<see cref="EngineManifest.DefineEngine"/>): see <see cref="Prepare(IEngine, PrepareOptions)"/>.</summary>
    public static PreparedEngine Prepare(EngineHandle engine, PrepareOptions? options = null) =>
        PrepareFamily(null, engine, null, options, null);

    /// <summary>Prepares a v2 engine (<see cref="Engine{TWorkerData}"/>): see <see cref="Prepare(IEngine, PrepareOptions)"/>.</summary>
    public static PreparedEngine Prepare<TWorkerData>(Engine<TWorkerData> engine, PrepareOptions? options = null) =>
        PrepareFamily(null, null, engine is null ? null : EngineDefinitions.Of(engine), options, null);

    /// <summary>
    /// Prepares an engine that contributes fixtures, so each context launched on it holds them as <see cref="Context.Members{TFixtures}"/>:
    /// see <see cref="Prepare(IEngine, PrepareOptions)"/>.
    /// </summary>
    public static PreparedEngine Prepare<TFixtures>(IEngine<TFixtures> engine, PrepareOptions? options = null)
        where TFixtures : class =>
        PrepareFamily(engine, null, null, options, (session, controls) => engine.CreateFixtures(session, controls));

    /// <summary>
    /// Opens one isolated context on <paramref name="engine"/>'s shared runtime, starting it if this is the first. Of <paramref name="options"/>,
    /// a client gives <see cref="ContextOptions.Name"/>, <see cref="ContextOptions.Storage"/>, <see cref="ContextOptions.Signal"/> and
    /// <see cref="ContextOptions.Overrides"/>; every other setting belongs to <see cref="Prepare(IEngine, PrepareOptions)"/>. Closing the context
    /// leaves the runtime running. Upstream's <c>launch(prepared, options)</c>.
    /// </summary>
    public static Task<Context> LaunchAsync(
        PreparedEngine engine,
        ContextOptions? options = null,
        CancellationToken cancellationToken = default
    ) =>
        engine is null
            ? Task.FromException<Context>(
                new TestException(
                    "INVALID_ARGUMENT",
                    "launch takes an engine as its first argument and got null: pass what Launch.Prepare returns"
                )
            )
            : engine.OpenAsync(options ?? new ContextOptions(), cancellationToken);

    private static PreparedEngine PrepareFamily(
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        PrepareOptions? options,
        Func<IEngineSession, Context, object?>? fixtures
    )
    {
        if (engine is null && handle is null && definition is null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "prepare takes an engine as its first argument and got null: pass an engine such as WebEngine.Create()"
            );
        }

        // A LaunchOptions is a PrepareOptions, and what it names for one client would be dropped unsaid (upstream's `rejectUnknownOptions`).
        if (
            options is LaunchOptions { Storage: not null } or LaunchOptions { Overrides: not null }
            || options is LaunchOptions { Signal.CanBeCanceled: true }
        )
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "prepare takes no Storage, Signal or Overrides: pass them to each launch"
            );
        }

        CheckEngine(definition, "prepare");
        return new PreparedEngine(engine, handle, definition, options ?? new PrepareOptions(), fixtures);
    }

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
                "launch takes an engine as its first argument and got null: pass an engine such as WebEngine.Create()"
            );
        }

        CheckEngine(definition, "launch");
        options ??= new LaunchOptions();
        CheckTimeout(options);
        options = options with { Overrides = ContextOptionChecks.CheckOverrides("launch", options.Overrides) };

        var linkedSignal = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, options.Signal);
        var signal = linkedSignal.Token;

        LaunchFamily family;
        try
        {
            // Before anything is prepared: a cancelled launch downloads no browser and leases no device.
            if (signal.IsCancellationRequested)
            {
                throw new InfrastructureException("CANCELLED", "launch was cancelled before it started");
            }

            var config = ResolveLaunchConfig(
                engine,
                handle,
                definition,
                options,
                options.Storage,
                options.Overrides,
                fixtures
            );
            family = await StartFamilyAsync(config, signal, linkedSignal, options.Overrides, shared: false)
                .ConfigureAwait(false);
        }
        catch
        {
            linkedSignal.Dispose();
            throw;
        }

        return await family.OpenFirstAsync(options.Storage, options.Overrides).ConfigureAwait(false);
    }

    /// <summary>A v2 engine with an <see cref="EngineResults.EngineProblem"/> is refused. Upstream's <c>checkEngine</c>.</summary>
    private static void CheckEngine(Engine<object>? definition, string api)
    {
        if (definition is not null && EngineResults.EngineProblem(definition) is { } problem)
        {
            throw new TestException("INVALID_ARGUMENT", $"{api} takes an engine as its first argument ({problem})");
        }
    }

    private static void CheckTimeout(PrepareOptions options)
    {
        if (
            options.Timeout is { } timeout
            && (timeout <= TimeSpan.Zero || timeout == System.Threading.Timeout.InfiniteTimeSpan)
        )
        {
            throw new TestException("INVALID_ARGUMENT", "launch timeout must be a positive, finite time span");
        }
    }

    /// <summary>
    /// Checks and resolves what the engine starts with, before anything is started: the app, secrets, agents, cache, and the first client's
    /// storage and overrides. Upstream's <c>resolveLaunchConfig</c>.
    /// </summary>
    internal static LaunchConfig ResolveLaunchConfig(
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        PrepareOptions options,
        Blob? storage,
        object? overrides,
        Func<IEngineSession, Context, object?>? fixtures
    )
    {
        CheckTimeout(options);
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

        // Before the engine prepares with it: a failure there can quote a key only this environment holds.
        Secrecy.RegisterProviderKeys(options.Env);
        // Shared before the engine checks the app and the overrides, so an error that echoes a secret is redacted (upstream's `shareLaunchSecrets` runs before `checkTargetApp`).
        // Values any context learns stay shared until the last context closes and the worker ends.
        IReadOnlyList<Secret> launchSecrets = [.. secrets.Values];
        var withdrawSecrets = Secrecy.ShareLaunchSecrets(launchSecrets, out var launchSharing);
        try
        {
            var target = definition?.Platform ?? engine?.Platform ?? handle!.Platform;
            var app = options.App;
            if (engine is not null)
            {
                TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, engine, "target \"" + target + "\" app");
            }
            else if (handle is not null)
            {
                TargetApps.CheckAllPermissions(app?.AllPermissions ?? false, handle, "target \"" + target + "\" app");
            }
            TargetApps.CheckEnvironment("launch", options.Environment);
            var declaredApp = new AppConfig
            {
                Url = app?.Url,
                BasicAuth = app?.BasicAuth,
                BundleId = app?.BundleId,
                AppPath = app?.AppPath,
                LinkBase = app?.LinkBase,
                LaunchArguments = app?.LaunchArguments,
                LaunchArgumentValues = app?.LaunchArgumentValues,
                Permissions = app?.Permissions,
                AllPermissions = app?.AllPermissions ?? false,
            };
            if (engine is not null)
            {
                TargetApps.Validate(target, engine, declaredApp, overrides);
            }
            else if (definition is not null)
            {
                TargetApps.Validate(target, definition, declaredApp, overrides);
            }
            else
            {
                TargetApps.Validate(target, handle!, declaredApp, overrides);
            }

            var appIdentity =
                engine is not null
                    ? TargetApps.ResolveTargetIdentity(null, engine, projectRoot, options.AppIdentity, declaredApp)
                : definition is not null
                    ? TargetApps.ResolveTargetIdentity(null, definition, projectRoot, options.AppIdentity, declaredApp)
                : TargetApps.ResolveTargetIdentity(null, handle!, projectRoot, options.AppIdentity, declaredApp);
            var resolved = TargetApps.ResolveTargetApp(
                target,
                declaredApp,
                appIdentity: appIdentity,
                environment: options.Environment ?? "test"
            );
            var targetIdentity =
                engine is not null ? Sessions.TargetIdentity(target, target, engine, resolved)
                : definition is not null ? Sessions.TargetIdentity(target, target, definition, resolved)
                : Sessions.TargetIdentity(target, target, handle!, resolved);
            var storageIdentity = Sessions.StorageIdentity(targetIdentity);
            // Checked before the engine prepares, and again as it restores: an expired or mismatched Blob downloads no browser and leases no device.
            if (storage is not null)
            {
                StorageBlob.RestorableStorage("launch()", storage, storageIdentity, target, options.Clock);
            }
            return new LaunchConfig(
                engine,
                handle,
                definition,
                options,
                target,
                projectRoot,
                secrets,
                cacheConfig,
                resolved,
                targetIdentity.AppIdentity,
                client =>
                    engine is not null ? Sessions.ReplayIdentity(target, target, engine, resolved, client).AppIdentity
                    : definition is not null
                        ? Sessions.ReplayIdentity(target, target, definition, resolved, client).AppIdentity
                    : Sessions.ReplayIdentity(target, target, handle!, resolved, client).AppIdentity,
                storageIdentity,
                withdrawSecrets,
                launchSharing,
                fixtures
            );
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            var redacted = OpeningRedaction.Sanitize(cause);
            withdrawSecrets();
            throw redacted;
        }
    }

    /// <summary>Prepares the engine and starts one worker scope for the contexts. Upstream's <c>startFamily</c>.</summary>
    internal static async Task<LaunchFamily> StartFamilyAsync(
        LaunchConfig config,
        CancellationToken signal,
        IDisposable? ownedSignal,
        object? overrides,
        bool shared,
        Action<Exception>? onStartupCleanup = null
    )
    {
        var options = config.Options;
        var given = options.ArtifactsDir is null ? null : Path.GetFullPath(options.ArtifactsDir, config.ProjectRoot);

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

        try
        {
            var (family, _) = await HostLifecycle
                .OpenWithOutputAsync(given, "e2e-core-", Warn, output => OpeningRedaction.RedactOpening(async () =>
                    {
                        // Hosts name their targets alike, so the engine gets a token per host to keep what it holds apart: a device session.
                        // Random, so hosts in other processes or copies of this library differ too.
                        var hostId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
                        var worker = await Standalone
                            .OpenWorkerAsync(
                                new StandaloneHostOptions
                                {
                                    Engine = config.Engine,
                                    EngineHandle = config.Handle,
                                    Definition = config.Definition,
                                    App =
                                        config.Handle is null && config.Definition is null
                                            ? null
                                            : TargetApps.EngineAppInfoOf(config.App),
                                    TargetName = config.Target,
                                    HostId = hostId,
                                    ProjectRoot = config.ProjectRoot,
                                    Env = options.Env,
                                    CancellationToken = signal,
                                    LaunchTimeout = options.Timeout ?? E2EDefaults.LaunchTimeout,
                                    Concurrent = true,
                                    Headed = options.Headed,
                                    Overrides = overrides,
                                    OnStartupCleanup = onStartupCleanup,
                                    Notice = onEvent is null
                                        ? null
                                        : (_, message) => onEvent(new SessionEvent.Notice(Secrecy.Redact(message))),
                                }
                            )
                            .ConfigureAwait(false);
                        return new LaunchFamily(worker, config, output, signal, hostId, onEvent, ownedSignal, shared);
                    }))
                .ConfigureAwait(false);
            return family;
        }
        catch
        {
            config.WithdrawSecrets();
            throw;
        }
    }

    /// <summary>What <see cref="ResolveLaunchConfig"/> resolved. Upstream's <c>LaunchConfig</c>.</summary>
    internal sealed record LaunchConfig(
        IEngine? Engine,
        EngineHandle? Handle,
        Engine<object>? Definition,
        PrepareOptions Options,
        string Target,
        string ProjectRoot,
        IReadOnlyDictionary<string, Secret> Secrets,
        CacheConfig Cache,
        ResolvedApp App,
        string AppIdentity,
        Func<object?, string> ReplayAppIdentity,
        string StorageIdentity,
        Action WithdrawSecrets,
        Secrecy.Sharing LaunchSharing,
        Func<IEngineSession, Context, object?>? Fixtures
    );

    /// <summary>
    /// The secrets a launch holds: a value given in code, a provider's function, or, for an entry left <see langword="null"/>, the
    /// <c>E2E_SECRET_&lt;NAME&gt;</c> variable. A given value or provider wins over the variable. Upstream's <c>resolveLaunchConfig</c> mapping of
    /// <c>options.secrets</c> and its <c>resolveSecrets</c> (<c>core/launch.ts</c>, <c>config/resolve.ts</c>).
    /// </summary>
    private static Dictionary<string, Secret> ResolveSecrets(PrepareOptions options)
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
/// A process-local owner of one engine runtime that independent clients share: <see cref="Launch.LaunchAsync(PreparedEngine, ContextOptions, CancellationToken)"/>
/// opens each context on it. Nothing starts before the first launch, and the runtime stays open between launches, even after all its contexts
/// close. If it fails to start, dispose of it and prepare another. Upstream's <c>PreparedEngine</c> (<c>core/launch.ts</c>).
/// </summary>
public sealed class PreparedEngine : IAsyncDisposable
{
    private readonly IEngine? _engine;
    private readonly EngineHandle? _handle;
    private readonly Engine<object>? _definition;
    private readonly PrepareOptions _options;
    private readonly Func<IEngineSession, Context, object?>? _fixtures;
    private readonly Lock _gate = new();

    /// <summary>Cancels a start still running when the owner is disposed of. Upstream's <c>startup</c>.</summary>
    private readonly CancellationTokenSource _startup = new();
    private Task<LaunchFamily>? _started;

    /// <summary>What closing after a failed start found, which disposing the owner reports. Upstream's <c>startupCleanup</c>.</summary>
    private readonly List<Exception> _startupCleanup = [];
    private Task? _closing;

    internal PreparedEngine(
        IEngine? engine,
        EngineHandle? handle,
        Engine<object>? definition,
        PrepareOptions options,
        Func<IEngineSession, Context, object?>? fixtures
    )
    {
        _engine = engine;
        _handle = handle;
        _definition = definition;
        _options = options;
        _fixtures = fixtures;
    }

    /// <summary>Closes the contexts still open, then the runtime. A second call returns the first one's outcome.</summary>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _closing ??= CloseAsync();
            return new ValueTask(_closing);
        }
    }

    /// <summary>Upstream's <c>open</c> (<c>prepare</c>, <c>core/launch.ts</c>).</summary>
    internal async Task<Context> OpenAsync(ContextOptions client, CancellationToken cancellationToken)
    {
        if (client.Target is not null || client.Session is not null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "launch on a prepared engine takes Name, Storage, Signal and Overrides: a target and a saved session belong to a test"
            );
        }

        var name = client.Name is null ? null : ContextOptionChecks.CheckContextName(client.Name, "launch()");
        // The context links both itself, so a cancel after this call returns still reaches it.
        var signal = client.Signal ?? default;
        if (signal.IsCancellationRequested || cancellationToken.IsCancellationRequested)
        {
            throw new InfrastructureException("CANCELLED", "launch was cancelled before it started");
        }

        var (storage, _) = ContextOptionChecks.ContextState("launch()", client);
        var overrides = ContextOptionChecks.CheckOverrides("launch", client.Overrides);

        Task<LaunchFamily> started;
        CancellationTokenSource waiting;
        lock (_gate)
        {
            if (_closing is not null)
            {
                throw Cancelled();
            }

            // What fails to resolve starts nothing, so the next launch resolves again.
            _started ??= StartAsync(
                Launch.ResolveLaunchConfig(_engine, _handle, _definition, _options, storage, overrides, _fixtures)
            );
            started = _started;
            waiting = CancellationTokenSource.CreateLinkedTokenSource(signal, cancellationToken, _startup.Token);
        }

        LaunchFamily family;
        using (waiting)
        {
            try
            {
                family = await started.WaitAsync(waiting.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw Cancelled();
            }
        }

        lock (_gate)
        {
            if (_closing is not null)
            {
                throw Cancelled();
            }
        }

        if (name is not null && !string.Equals(Secrecy.Redact(name), name, StringComparison.Ordinal))
        {
            throw new TestException("INVALID_ARGUMENT", "launch() name must not contain a secret");
        }

        return await family.OpenClientAsync(name, storage, overrides, signal, cancellationToken).ConfigureAwait(false);
    }

    private static InfrastructureException Cancelled() => new("CANCELLED", "launch was cancelled");

    private async Task<LaunchFamily> StartAsync(Launch.LaunchConfig config)
    {
        // Yields first: the engine prepares outside the lock the caller holds.
        await Task.Yield();
        return await Launch
            .StartFamilyAsync(config, _startup.Token, null, null, shared: true, onStartupCleanup: error =>
                _startupCleanup.Add(OpeningRedaction.Sanitize(error))
            )
            .ConfigureAwait(false);
    }

    private async Task CloseAsync()
    {
        await Task.Yield();
        var started = _started;
        if (started is not { IsCompletedSuccessfully: true })
        {
            await _startup.CancelAsync().ConfigureAwait(false);
        }

        LaunchFamily? family = null;
        if (started is not null)
        {
            try
            {
                family = await started.ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The launch that started the runtime met this failure, with what closing it found.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                _ = cause;
            }
        }

        try
        {
            if (family is not null)
            {
                await family.DisposeAllAsync().ConfigureAwait(false);
            }
            else
            {
                HostLifecycle.ThrowClosingErrors(_startupCleanup, "closing the prepared engine");
            }
        }
        finally
        {
            _startup.Dispose();
        }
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
    private readonly Launch.LaunchConfig _config;
    private readonly HostOutput _output;
    private readonly CancellationToken _signal;
    private readonly string _hostId;
    private readonly Action<SessionEvent>? _onEvent;

    /// <summary>Whether a <see cref="PreparedEngine"/> owns the worker, which then stays when the last context closes (upstream's <c>dedicated</c>, inverted).</summary>
    private readonly bool _shared;
    private readonly Lock _gate = new();
    private readonly HashSet<ContextLifetime> _open = [];

    /// <summary>What closing a context that failed to open found: its opener met the opening's failure, so the first context's close reports these. Upstream's <c>lostCleanups</c>.</summary>
    private readonly List<Exception> _lostCleanups = [];

    private readonly Lazy<Task> _disposing;

    /// <summary>Ends the worker, once, when the last open context closed; what that found. Upstream's <c>closeHost</c> call in <c>closeContext</c>.</summary>
    private Task<List<Exception>>? _hostClose;
    private readonly IDisposable? _ownedSignal;

    public LaunchFamily(
        StandaloneHost host,
        Launch.LaunchConfig config,
        HostOutput output,
        CancellationToken signal,
        string hostId,
        Action<SessionEvent>? onEvent,
        IDisposable? ownedSignal,
        bool shared
    )
    {
        _host = host;
        _config = config;
        _output = output;
        _signal = signal;
        _hostId = hostId;
        _onEvent = onEvent;
        _ownedSignal = ownedSignal;
        _shared = shared;
        _disposing = new Lazy<Task>(DisposeAllCoreAsync);
    }

    /// <summary>Set once the family is being closed as a whole (a test's end) or its worker is ending with the last context: no context opens after it.</summary>
    private bool Closing => _disposing.IsValueCreated || HostClosing;

    private string EngineName => _config.Definition?.Name ?? _config.Engine?.Name ?? _config.Handle!.Name;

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
    internal static CacheConfig ResolveCacheConfig(CacheConfig? cache, string projectRoot, PrepareOptions options)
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

    /// <summary>Opens a context a <see cref="PreparedEngine"/> was asked for. Upstream's <c>openClient</c> on a shared family.</summary>
    public Task<Context> OpenClientAsync(
        string? name,
        Blob? storage,
        object? overrides,
        CancellationToken signal,
        CancellationToken caller
    ) => OpenContextAsync(new ContextRequest("launch()", name, storage, signal, overrides, caller), first: false);

    /// <summary>Opens the first context.</summary>
    public async Task<Context> OpenFirstAsync(Blob? storage, object? overrides)
    {
        try
        {
            return await OpenContextAsync(
                    new ContextRequest("launch()", null, storage, default, overrides),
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
                StorageBlob.RestorableStorage(
                    "context.create()",
                    storage,
                    _config.StorageIdentity,
                    _config.Target,
                    _config.Options.Clock
                );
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
        var linked = CancellationTokenSource.CreateLinkedTokenSource(
            request.Signal,
            request.Caller,
            abandoned.Token,
            _signal
        );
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
                ? StorageBlob.RestoredStorage(
                    request.Api,
                    storage,
                    _config.StorageIdentity,
                    _config.Target,
                    _config.Options.Clock
                )
                : null;
            own.Cache =
                _config.Cache.Mode == CacheMode.Off
                    ? null
                    : CacheContexts.CreateAgentCacheContext(
                        _config.Cache,
                        _config.ProjectRoot,
                        0,
                        "@e2e-dev/core",
                        $"core:{request.Name ?? "default"}",
                        new CacheTargetIdentity(
                            _config.Target,
                            _config.Target,
                            EngineName,
                            _config.ReplayAppIdentity(request.Overrides)
                        )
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
            if (_config.Options.Timeout is { } timeout)
            {
                attempt.Session.SetDefaultTimeouts(timeout);
            }

            // What a program configured is known to the session from the start: the agent fills it by name, and every output redacts it.
            attempt.Session.Remember(_config.Secrets.Values);
            if (!ContextOwner.IsLaunchedContext(attempt.Session.Context.Context))
            {
                throw new InfrastructureException(
                    "WORKER_PROTOCOL",
                    "the context fixture of a launch() attempt is not a launched context"
                );
            }

            var built = attempt.Session.Context.Context!;
            built.SetStorage(new ContextStorage(attempt.Session, _config.StorageIdentity, _config.Target, EngineName));
            built.SetSecrets(_config.Secrets);
            if (_config.Fixtures is { } fixtures)
            {
                // A factory's failure can quote a configured secret, as an engine open's can: sanitize it the same way.
                built.FixturesSlot = await OpeningRedaction
                    .RedactOpening(() => Task.FromResult(fixtures(EngineSessionOf(attempt), built)))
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
                    : own.Failures.Settlement(opened.Session.Recorder, opened.Session.Screen.SoftFailures.Survived);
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
            last = !_shared && _open.Count == 0;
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
            _config.WithdrawSecrets();

            _ownedSignal?.Dispose();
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

        if (_shared || open.Length == 0)
        {
            // Every context closed before, and the last of them ended the worker: its errors are reported again, as a joined close does.
            errors.AddRange(await CloseHostOnceAsync().ConfigureAwait(false));
        }

        HostLifecycle.ThrowClosingErrors(errors, _shared ? "closing the prepared engine" : "disposing of the context");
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
        var agents = _config.Options.Agents;
        var options = _config.Options;
        var agent =
            agents is not null && agents.TryGetValue("default", out var configured) ? configured : new AgentOptions();
        var maker = new SiblingMaker(this, own);
        Func<Task> close = () => own.Closing.Value;
        return new E2ESessionOptions
        {
            Clock = options.Clock,
            Engine = _config.Engine,
            EngineHandle = _config.Handle,
            Definition = _config.Definition,
            WorkerData = _host.WorkerData,
            TargetName = _config.Target,
            ProjectRoot = _config.ProjectRoot,
            ResultsDirectory = _output.Dir,
            AppIdentity = _config.AppIdentity,
            TargetAppIdentity = _config.App.AppIdentity,
            ReplayAppIdentity = _config.ReplayAppIdentity(request.Overrides),
            BaseUrl = options.App?.Url,
            BasicAuth = options.App?.BasicAuth,
            BundleId = options.App?.BundleId,
            AppPath = options.App?.AppPath,
            LaunchArguments = options.App?.LaunchArguments,
            LaunchArgumentValues = LaunchArgumentsJson.WithoutNulls(options.App?.LaunchArgumentValues),
            Permissions = options.App?.Permissions,
            AllPermissions = options.App?.AllPermissions ?? false,
            TestTitle = $"core:{request.Name ?? Context.DefaultName}",
            Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Video = new ResolvedRecording(RecordingMode.Off, RecordingSource.Default),
            Model = agent.Model,
            Judge = agent.Judge,
            AgentExecutor = agent.Executor,
            AgentSystem = agent.System,
            AgentContext = agent.Context,
            MaxSteps = agent.MaxSteps ?? E2EDefaults.MaxSteps,
            MaxModelCalls = agent.MaxModelCalls ?? E2EDefaults.MaxModelCalls,
            JudgmentTimeout = agent.JudgmentTimeout,
            MaxObservationBytes = agent.MaxObservationBytes,
            MaxInputTokens = agent.MaxInputTokens,
            MaxContextBytes = agent.MaxContextBytes,
            ProviderOptions = agent.ProviderOptions,
            AgentTools = agent.Tools,
            AgentToolFactories = agent.ToolFactories,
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
            ActionTimeout = options.Timeout ?? E2EDefaults.ActionTimeout,
            AssertionTimeout = options.Timeout ?? E2EDefaults.AssertionTimeout,
            LaunchTimeout = options.Timeout ?? E2EDefaults.LaunchTimeout,
            Headed = options.Headed,
            Overrides = request.Overrides,
            HostId = _hostId,
            LaunchSharing = _config.LaunchSharing,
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
        object? Overrides = null,
        CancellationToken Caller = default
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
