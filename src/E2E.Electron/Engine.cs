// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// The Electron engine for e2e: an Electron app's body that implements the core engine contract, validated by the same rules and graded by the
/// same capabilities as any other engine. It speaks the DevTools protocol itself: the engine starts the binary and drives its windows with no
/// automation library between. It contributes the <see cref="Electron"/> fixture the way the web engine contributes <c>Browser</c>. A test
/// launches the app with <c>app.open()</c>, on an empty user-data directory of its attempt's own; <c>app.restart()</c> relaunches it on the same
/// data, <c>app.clearState()</c> on empty data, and every test ends with the app quit. Its windows are the tabs the agent and a window's
/// <see cref="ElectronWindow.ActivateAsync"/> switch between. Port of upstream's <c>electron()</c> in <c>@e2e-dev/electron</c> (<c>engine.ts</c>);
/// the session each attempt gets is <see cref="ElectronSession"/>.
/// </summary>
public sealed class ElectronEngine : IEngine<ElectronFixtures>, IDoctorEngine, IPreparableEngine
{
    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = "0.0.1";

    /// <summary>The platform the engine declares. Upstream's <c>platform: 'electron'</c>.</summary>
    public const string PlatformName = "electron";

    private static readonly string[] s_actions =
    [
        .. EngineActionKinds.Locator,
        "blur",
        "multiTap",
        "setInputFilePayloads",
    ];

    private readonly List<ElectronSession> _sessions = [];

    /// <summary>Creates the engine. Upstream's <c>electron(options)</c>.</summary>
    public ElectronEngine(ElectronOptions? options = null)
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

    /// <inheritdoc />
    public string Name => "electron";

    /// <inheritdoc />
    public string Platform => PlatformName;

    /// <inheritdoc />
    public string Version => EngineVersion;

    /// <summary>
    /// The capabilities of a Chromium window driven over the DevTools protocol: observation, actions, location, a keyboard, the window swipe,
    /// history, screenshots and video, tap modifiers, a pinned app (a launch, no URL), upload, computed styles, viewport intersection, and windows
    /// as tabs.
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
        | EngineCapabilities.ComputedStyle
        | EngineCapabilities.ViewportIntersection
        | EngineCapabilities.SwitchTab
        | EngineCapabilities.CloseTab;

    /// <summary>Chromium paints the whole page past the viewport, and the masks with it. Upstream's <c>fullPageScreenshots</c>.</summary>
    bool IEngine.FullPageScreenshots => true;

    /// <summary>The locator action kinds this engine declares. Upstream's <c>actions</c>.</summary>
    public IReadOnlyCollection<string> ActionKinds => s_actions;

    /// <summary>The pointer action kinds this engine declares. Upstream's <c>pointerActions</c>.</summary>
    public IReadOnlyCollection<string> PointerActionKinds => EngineActionKinds.Pointer;

    /// <summary>
    /// An Electron target names the app the Electron binary runs, <c>app.appPath</c> (its directory or main script), unless
    /// <c>ExecutablePath</c> names a packaged app that knows its own. It has no URL: the app loads its own pages. Upstream's <c>validateApp</c>.
    /// </summary>
    void IEngine.ValidateApp(EngineAppDeclaration app, EngineAppCheckInfo info)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(info);
        var where = $"target \"{info.TargetName}\"";
        if (app.Url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} declares app.url, but an electron() target launches an app that loads its own pages; name the app with app.appPath, its directory or main script"
            );
        }

        if (app.BundleId is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} declares app.bundleId, which an electron() target cannot launch; name the app with app.appPath"
            );
        }

        if (app.Permissions is not null || app.AllPermissions)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} declares app.permissions, which an electron() target cannot set"
            );
        }

        var owned = app
            .LaunchArguments?.Select(argument => ElectronOptionsResolver.OwnedArgument(argument))
            .FirstOrDefault(reason => reason is not null);
        if (owned is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", $"{where} app.launchArguments {owned}");
        }

        if (app.AppPath is null && Options.ExecutablePath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"{where} needs app.appPath, the Electron app's directory or main script, such as app: {{ appPath: '.' }}; or name a packaged app with electron({{ executablePath }})"
            );
        }
    }

    /// <summary>Downloads the project's Electron binary once in the runner, so a missing one fails before any test starts. Upstream's <c>prepare</c>.</summary>
    public async Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        await NewSurface().PrepareAsync(info, cancellationToken).ConfigureAwait(false);
        return new EnginePrepareResult();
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
        return Task.FromResult(NewSurface().Doctor(info));
    }

    /// <summary>Starts one attempt: a session over a surface of its own. The app is launched by <c>app.open()</c>. Upstream's <c>init</c> and <c>startAttempt</c>.</summary>
    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var surface = NewSurface();
        var cleanup = E2EDefaults.CleanupTimeout;
        try
        {
            surface.Init(
                options.ProjectRoot ?? Directory.GetCurrentDirectory(),
                new EngineAppInfo
                {
                    AppPath = options.AppPath,
                    LaunchArguments = options.LaunchArguments,
                    LaunchArgumentValues = options.LaunchArgumentValues,
                },
                options.Env ?? EnvironmentVariables()
            );
            surface.StartAttempt(options);
        }
        catch
        {
            await surface.DisposeAsync(cleanup, CancellationToken.None).ConfigureAwait(false);
            throw;
        }

        var session = new ElectronSession(this, surface, options.ActionTimeout);
        lock (_sessions)
        {
            _sessions.Add(session);
        }

        return session;
    }

    /// <summary>The fixtures of a session on this engine: its <see cref="Electron"/>. A session no Electron engine started is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public ElectronFixtures CreateFixtures(IEngineSession session, Session controls) =>
        session is ElectronSession electron
            ? new ElectronFixtures(electron.Electron)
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
