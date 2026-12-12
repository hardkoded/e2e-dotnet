// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// The desktop engine for e2e: a desktop body that implements the core engine contract, validated by the same rules and graded by the same
/// capabilities as any other engine. It drives the target's macOS or Windows app on this machine, one worker at a time. A test launches the app with
/// <c>app.open()</c>; every test ends with the app quit. A run that includes this target stops before any test starts on any OS but macOS and Windows.
/// Port of upstream's <c>desktop()</c> in <c>@e2e-dev/desktop</c> (<c>engine.ts</c>); the session each attempt gets is <see cref="DesktopSession"/>.
/// </summary>
public sealed class DesktopEngineAdapter : IEngine<DesktopFixtures>, IDoctorEngine, IPreparableEngine
{
    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = "0.0.1";

    private readonly Func<IDesktopDriver>? _loadDriver;
    private readonly List<DesktopSession> _sessions = [];

    /// <summary>Creates the engine. Upstream's <c>desktop(options)</c>.</summary>
    public DesktopEngineAdapter(DesktopOptions? options = null)
        : this(options, null) { }

    /// <summary>Creates the engine over a driver of the caller's making: the seam unit tests script. Upstream's <c>loadDriver</c> parameter of <c>DesktopSurface</c>.</summary>
    internal DesktopEngineAdapter(DesktopOptions? options, Func<IDesktopDriver>? loadDriver)
    {
        Options = DesktopOptionsResolver.Resolve(options);
        _loadDriver = loadDriver;
    }

    /// <summary>The options with defaults applied.</summary>
    public ResolvedDesktopOptions Options { get; }

    /// <summary>The host the engine asks which OS it is. .NET-only: upstream's tests replace <c>process.platform</c>.</summary>
    internal DesktopHost Host { get; init; } = DesktopHost.Current;

    /// <summary>The sessions this engine started that have not ended: the attempts running on it right now. The framework adapters read the test's from it.</summary>
    public IReadOnlyList<DesktopSession> ActiveSessions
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
    public string Name => "desktop";

    /// <inheritdoc/>
    public string? FixtureName => "desktop";

    /// <inheritdoc />
    /// <remarks>The OS the engine drives, <c>macos</c> or <c>windows</c>. Off both, the label is never used: the run stops in <c>prepare</c>.</remarks>
    public string Platform => DesktopOptionsResolver.HostPlatform(Host.Description) ?? "macos";

    /// <inheritdoc />
    public string Version => EngineVersion;

    /// <summary>
    /// Observation, actions, location, a keyboard, the window swipe, screenshots, and the pinned app. No history: a desktop app has no back stack the
    /// engine can see. No video. No tap modifiers: an accessibility press holds no keys.
    /// </summary>
    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | EngineCapabilities.Scroll
        | EngineCapabilities.Screenshot
        | EngineCapabilities.PinnedApp;

    /// <summary>The desktop engine reads the object form of <c>app.launchArguments</c>, spelling it as Apple user defaults.</summary>
    bool IEngine.LaunchArgumentValues => true;

    /// <summary>Every window of the app is a screen: listed, activated, and closed through the session, never opened (only the app opens a window). Upstream's <c>screens</c>.</summary>
    bool IEngine.AddressesScreens => true;

    /// <summary>The locator action kinds this engine declares. Upstream's <c>actions</c>.</summary>
    public IReadOnlyCollection<string> ActionKinds => DesktopEngine.ActionKinds(Options.PhysicalInput);

    /// <summary>The pointer action kinds this engine declares: only with <c>PhysicalInput</c>. Upstream's <c>pointerActions</c>.</summary>
    public IReadOnlyCollection<string> PointerActionKinds => DesktopEngine.PointerActionKinds(Options.PhysicalInput);

    /// <summary>A desktop target launches an app. Upstream's <c>validate</c>, <see cref="DesktopEngine.Validate"/> here.</summary>
    EngineValidateResult? IEngine.Validate(EngineAppDeclaration app, EngineValidateOptions options) =>
        DesktopEngine.Validate(app, options, Platform);

    /// <summary>Loads the native driver once in the runner, so a machine without it fails before any test starts. Upstream's <c>prepare</c>.</summary>
    public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        DesktopOptionsResolver.RequireSupportedOS(Host.Description);
        var surface = NewSurface();
        return Task.FromResult(new EnginePrepareResult { Workers = surface.Prepare() });
    }

    /// <summary>Nothing outlives an attempt on this engine: each session quits its app and removes its state directory. .NET-only: upstream's engine has no <c>finish</c>, and <see cref="IPreparableEngine"/> declares it.</summary>
    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The doctor of the desktop engine. Upstream's <c>doctor</c>.</summary>
    public async Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        return DesktopOptionsResolver.HostPlatform(Host.Description) is not null
            ? await NewSurface().DoctorAsync(info).ConfigureAwait(false)
            :
            [
                new EngineDoctorCheck(
                    "platform",
                    EngineDoctorStatus.Fail,
                    DesktopOptionsResolver.UnsupportedPlatform(Host.Description)
                ),
            ];
    }

    /// <summary>Starts one attempt: a session over a surface of its own. The app is launched by <c>app.open()</c>, as on a device. Upstream's <c>init</c> and <c>startAttempt</c>.</summary>
    public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        DesktopOptionsResolver.RequireSupportedOS(Host.Description);
        var surface = NewSurface();
        var cleanup = (int)Math.Min(E2EDefaults.CleanupTimeout.TotalMilliseconds, int.MaxValue);
        try
        {
            await surface
                .InitAsync(
                    new DesktopInitInfo
                    {
                        ProjectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory(),
                        App = new EngineAppInfo
                        {
                            BundleId = options.BundleId,
                            AppPath = options.AppPath,
                            LaunchArguments = options.LaunchArguments,
                            LaunchArgumentValues = options.LaunchArgumentValues,
                        },
                        Headed = options.Headed,
                        LiveSession = options.LiveSession,
                        Env = options.Env ?? EnvironmentVariables(),
                        Signal = cancellationToken,
                        Log = options.Log ?? (static _ => { }),
                    }
                )
                .ConfigureAwait(false);
            surface.StartAttempt(
                new DesktopAttemptContext
                {
                    ArtifactsDir = options.ArtifactsDir ?? Path.Combine(Path.GetTempPath(), "e2e-desktop-artifacts"),
                    Screen = options.Screen,
                    Environment = options.Environment,
                }
            );
        }
        catch
        {
            await surface.DisposeAsync(CancellationToken.None, cleanup).ConfigureAwait(false);
            throw;
        }

        var session = new DesktopSession(this, surface, options.ActionTimeout);
        lock (_sessions)
        {
            _sessions.Add(session);
        }

        return session;
    }

    internal void Unregister(DesktopSession session)
    {
        lock (_sessions)
        {
            _sessions.Remove(session);
        }
    }

    /// <summary>What the <c>context</c> of a desktop session adds: the members of its <see cref="Desktop"/>, flat. Upstream's <c>members.context</c>.</summary>
    Func<IEngineSession, EngineFixtureContext, object>? IEngine.ContextMembers =>
        (session, context) =>
        {
            var desktop =
                session as DesktopSession
                ?? throw new EngineException(
                    "WORKER_PROTOCOL",
                    "a desktop engine builds its context members from the desktop session it started"
                );
            ((IEngineFixtureHost)desktop).CreateFixtures(context);
            return desktop.Desktop;
        };

    /// <inheritdoc/>
    Func<ContextInit, Context>? IEngine.ContextFactory => DesktopContext.Create;

    /// <summary>The fixtures of a session on this engine: its <c>Desktop</c>. A session no desktop engine started is a <c>WORKER_PROTOCOL</c> failure.</summary>
    public DesktopFixtures CreateFixtures(IEngineSession session, Session controls) =>
        session is DesktopSession desktop
            ? new DesktopFixtures(desktop.Desktop)
            : throw new EngineException(
                "WORKER_PROTOCOL",
                "a desktop engine builds its fixtures from the desktop session it started"
            );

    internal DesktopSurface NewSurface() => new(Options, Platform, _loadDriver);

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

/// <summary>The machine's OS, by Node's <c>process.platform</c> name. .NET-only: upstream reads <c>process.platform</c>, which its tests replace.</summary>
internal sealed record DesktopHost(string Description)
{
    public static DesktopHost Current { get; } = new(DesktopOptionsResolver.ProcessPlatform());
}
