// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// .NET-only (removed with <see cref="IEngine"/>, #2341 and #2790): the Electron engine as the in-tree <see cref="IEngine"/> contract the test
/// base classes (<c>ElectronTest</c>) run, over the same <see cref="ElectronSurface"/> that <see cref="ElectronEngine.Create"/> hands to the
/// handle. Upstream has the handle only: its harness calls the surface's methods and the <c>electron</c> fixture factory itself. It contributes
/// the <see cref="Electron"/> fixture the way the web engine contributes <c>Browser</c>. A test launches the app with <c>app.open()</c>, on an
/// empty user-data directory of its attempt's own; <c>app.restart()</c> relaunches it on the same data, <c>context.storage.clear()</c> quits it and empties the data, leaving it closed until the next <c>app.open()</c>,
/// and every test ends with the app quit. Its windows are the tabs the agent and a window's <see cref="ElectronWindow.ActivateAsync"/> switch
/// between. The session each attempt gets is <see cref="ElectronSession"/>.
/// </summary>
public sealed class ElectronEngineAdapter : IEngine<ElectronFixtures>, IDoctorEngine, IPreparableEngine
{
    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = ElectronEngine.EngineVersion;

    /// <summary>The platform the engine declares. Upstream's <c>platform: 'electron'</c>.</summary>
    public const string PlatformName = ElectronEngine.Platform;

    private static readonly string[] s_actions =
    [
        .. EngineActionKinds.Locator,
        "blur",
        "multiTap",
        "setInputFilePayloads",
    ];

    private readonly List<ElectronSession> _sessions = [];

    /// <summary>Creates the engine. Upstream's <c>electron(options)</c>, which is <see cref="ElectronEngine.Create"/> here.</summary>
    public ElectronEngineAdapter(ElectronOptions? options = null)
    {
        Options = ElectronOptionsResolver.Resolve(options);
    }

    /// <summary>The options with defaults applied.</summary>
    public ResolvedElectronOptions Options { get; }

    /// <summary>The sessions this engine started that have not ended: the attempts running on it right now. The framework adapters read the test's from it.</summary>
    public IReadOnlyList<ElectronSession> ActiveSessions
    {
        get
        {
            lock (_sessions)
            {
                return [.. _sessions];
            }
        }
    }

    /// <summary>Upstream's <c>openApp</c> of the surface: launches the app, or keeps the one that runs once a quit it started has ended or been cancelled; with <c>restart</c> it launches it again.</summary>
    Func<IEngineSession, object?, OperationContext, Task>? IEngine.OpenApp =>
        (session, options, operation) =>
            ((ElectronSession)EngineSession.Unwrap(session)).OpenAppAsync(options, operation, operation.Signal);

    /// <inheritdoc />
    public string Name => ElectronEngine.Name;

    /// <inheritdoc/>
    public string? FixtureName => ElectronEngine.FixtureName;

    /// <inheritdoc />
    public string Platform => PlatformName;

    /// <inheritdoc />
    public string Version => EngineVersion;

    /// <summary>
    /// The capabilities of a Chromium window driven over the DevTools protocol: observation, actions, location, a keyboard, the window swipe,
    /// history, screenshots and video, tap modifiers, a pinned app (a launch, no URL), upload, viewport intersection, windows
    /// as tabs, and the logs and errors of the windows and the main process.
    /// </summary>
    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | EngineCapabilities.Scroll
        | EngineCapabilities.History
        | EngineCapabilities.Screenshot
        | EngineCapabilities.TapModifiers
        | EngineCapabilities.Video
        // No `open`: an Electron app loads its own pages, so the runner serves `app.open()` with `restart`, a fresh launch.
        | EngineCapabilities.PinnedApp
        | EngineCapabilities.Upload
        | EngineCapabilities.ViewportIntersection
        | EngineCapabilities.SwitchTab
        | EngineCapabilities.CloseTab
        // Each window's console calls and uncaught errors, and the main process's console.
        | EngineCapabilities.Logs
        | EngineCapabilities.Errors
        | EngineCapabilities.DomClasses;

    /// <summary>Each window is a screen: <c>screens.list</c>, <c>activate</c>, and <c>close</c> (no <c>open</c>: only the app opens a window). Upstream's <c>screens</c>.</summary>
    bool IEngine.AddressesScreens => true;

    /// <summary>What each screen adds: the window's URL, a CSS locator, code run in its page, and its reload. Upstream's <c>members.screen</c>.</summary>
    Func<IEngineSession, EngineFixtureContext, object>? IEngine.ScreenMembers =>
        (session, context) =>
            ElectronScreenMembers.Create(
                (
                    session as ElectronSession
                    ?? throw new EngineException(
                        "WORKER_PROTOCOL",
                        "an electron engine builds its screen members from the electron session it started"
                    )
                ).Surface,
                context
            );

    /// <summary>What the <c>context</c> of an Electron session adds: the members of its <see cref="Electron"/>, flat. Upstream's <c>members.context</c>.</summary>
    Func<IEngineSession, EngineFixtureContext, object>? IEngine.ContextMembers =>
        (session, context) =>
        {
            var electron =
                session as ElectronSession
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "an electron engine builds its context members from the electron session it started"
                );
            ((IEngineFixtureHost)electron).CreateFixtures(context);
            return electron.Electron;
        };

    /// <inheritdoc/>
    Func<ContextInit, Context>? IEngine.ContextFactory => ElectronContext.Create;

    /// <summary>The locator action kinds this engine declares. Upstream's <c>actions</c>.</summary>
    public IReadOnlyCollection<string> ActionKinds => s_actions;

    /// <summary>The pointer action kinds this engine declares. Upstream's <c>pointerActions</c>.</summary>
    public IReadOnlyCollection<string> PointerActionKinds => EngineActionKinds.Pointer;

    /// <summary>
    /// An Electron target names the app the Electron binary runs, <c>app.appPath</c> (its directory or main script), unless
    /// <c>ExecutablePath</c> names a packaged app that knows its own. It has no URL: the app loads its own pages. Upstream's <c>validate</c>.
    /// </summary>
    void IEngine.Validate(EngineAppDeclaration app, EngineValidateOptions options) =>
        ElectronEngine.Validate(app, options, Options.ExecutablePath);

    string IEngine.AppIdentity(EngineAppDeclaration app, string projectRoot) =>
        ElectronEngine.AppIdentityOf(app, projectRoot, Options.ExecutablePath);

    /// <summary>Only a touchscreen changes what the agent sees, so only it joins the profile. Upstream's <c>replayProfile</c>.</summary>
    JsonObject? IEngine.ReplayProfile(object? overrides) =>
        Options.Touchscreen ? new JsonObject { ["touchscreen"] = true } : null;

    /// <summary>Downloads the project's Electron binary once in the runner, so a missing one fails before any test starts. Upstream's <c>prepare</c>.</summary>
    public async Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        var result = await NewSurface().PrepareAsync(info with { Signal = cancellationToken }).ConfigureAwait(false);
        return result ?? new EnginePrepareResult();
    }

    /// <summary>Nothing outlives an attempt on this engine: each session quits its app and removes its data directory. .NET-only: upstream's engine has no <c>finish</c>, and <see cref="IPreparableEngine"/> declares it.</summary>
    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The doctor of the Electron engine. Upstream's <c>doctor</c>.</summary>
    public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        return NewSurface().DoctorAsync(info);
    }

    /// <summary>Starts one attempt: a session over a surface of its own. The app is launched by <c>app.open()</c>. Upstream's <c>init</c> and <c>startAttempt</c>.</summary>
    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var surface = NewSurface();
        var cleanup = new EngineCleanupContext(CancellationToken.None, E2EDefaults.CleanupTimeout);
        try
        {
            await surface
                .InitAsync(
                    new EngineInitInfo
                    {
                        RunId = options.RunId ?? "",
                        TargetName = options.TargetName ?? "",
                        WorkerSlot = 0,
                        Env = options.Env ?? EnvironmentVariables(),
                        Headed = options.Headed,
                        ProjectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        App = new EngineAppInfo
                        {
                            AppPath = options.AppPath,
                            LaunchArguments = options.LaunchArguments,
                            LaunchArgumentValues = options.LaunchArgumentValues,
                        },
                        Log = _ => { },
                        Signal = cancellationToken,
                    }
                )
                .ConfigureAwait(false);
            await surface.StartAttemptAsync(AttemptOf(options, out var ownedDirectory)).ConfigureAwait(false);
            var session = new ElectronSession(this, surface, options.ActionTimeout, ownedDirectory);
            lock (_sessions)
            {
                _sessions.Add(session);
            }

            return session;
        }
        catch
        {
            await surface
                .DisposeAsync(new EngineDisposeContext { CleanupTimeout = cleanup.Timeout })
                .ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// The attempt the surface runs, from the start options. .NET-only: the start options may name no artifacts directory, so the attempt then
    /// gets one of its own, which its session removes; the screen sink hands the trace a <see cref="Observation"/> where upstream's is the snapshot.
    /// </summary>
    private static EngineAttemptContext AttemptOf(EngineStartOptions options, out string? ownedDirectory)
    {
        ownedDirectory = options.ArtifactsDir is null
            ? Directory.CreateTempSubdirectory("e2e-electron-artifacts-").FullName
            : null;
        return new EngineAttemptContext
        {
            AttemptId = options.AttemptId ?? "",
            ArtifactsDir = options.ArtifactsDir ?? ownedDirectory!,
            ResolveSecret = options.ResolveSecret
                ?? ((_, _) => throw new ConfigurationException("POLICY_DENIED", "an electron engine holds no secrets")),
            AppLog = options.AppLog ?? (_ => { }),
            Navigation = options.Navigation ?? (_ => { }),
            Environment = options.Environment ?? (_ => { }),
            Download = options.Download,
            Overrides = options.Overrides,
            Screen = options.Screen is { } sink ? snapshot => sink(ElectronSession.ToObservation(snapshot)) : null,
        };
    }

    /// <summary>The fixtures of a session on this engine: nothing of its own. A session no Electron engine started is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public ElectronFixtures CreateFixtures(IEngineSession session, Context context) =>
        session is ElectronSession
            ? new ElectronFixtures()
            : throw new EngineException(
                "WORKER_PROTOCOL",
                "an electron engine builds its fixtures from the electron session it started"
            );

    internal void Unregister(ElectronSession session)
    {
        lock (_sessions)
        {
            _sessions.Remove(session);
        }
    }

    internal ElectronSurface NewSurface() => new(Options);

    private static Dictionary<string, string?> EnvironmentVariables()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }
}
