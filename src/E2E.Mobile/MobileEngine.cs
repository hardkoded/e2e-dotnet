// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// The agent-device engine for e2e: a mobile body built as <see cref="Engine{TWorkerData}"/> (<see cref="MobileResource"/>), validated by the
/// same rules and graded by the same capabilities as any other engine. Upstream's <c>mobile()</c> in <c>@e2e-dev/mobile</c> <c>engine.ts</c>; it
/// contributes the <see cref="Device"/> members on <c>context</c> and as the deprecated <c>device</c> alias, the way the browser engine
/// contributes <c>browser</c>. .NET-only holder name: C# has no free functions. A worker owns one <see cref="MobileSurface"/> per worker
/// (<see cref="MobileWorkerScope"/>) over the <see cref="MobileRuntime"/> every worker shares, as upstream's <c>buildEngine</c> assembles
/// its engine over a <c>MobileRuntime</c> (<c>worker.ts</c>) whose <c>startWorker</c> drives an <c>AgentDeviceSurface</c> (<c>surface.ts</c>).
/// </summary>
public static class MobileEngine
{
    /// <summary>The engine's name, <c>mobile</c>.</summary>
    public const string Name = "mobile";

    /// <summary>The name of the deprecated fixture alias the engine adds beside <c>context</c>, <see cref="Device"/>: the same members as <c>context</c>.</summary>
    public const string FixtureName = "device";

    /// <summary>The version of the engine, as upstream's <c>@e2e-dev/mobile</c> numbers the surface this one follows.</summary>
    public const string EngineVersion = "0.11.0";

    // Upstream's `runtimes`: what the device tools read an engine's running surface from.
    private static readonly ConditionalWeakTable<IEngineDefinition, MobileRuntime> Runtimes = new();

    private static readonly Dictionary<MobilePlatform, string> LoopbackNotes = new()
    {
        [MobilePlatform.Ios] = "a simulator shares this machine's loopback, and a hosted device cannot reach it at all",
        [MobilePlatform.Android] =
            "127.0.0.1 on an Android emulator is the emulator itself (this machine is 10.0.2.2), and a hosted device cannot reach this machine's loopback at all",
    };

    /// <summary>
    /// Creates one agent-device engine: one device per worker; a test launches the pinned app with <c>app.open()</c>. Upstream's
    /// <c>mobile(options)</c>. Core opens it through <c>Prepare</c>, which binds one device per worker slot and hands each worker its
    /// <see cref="MobileResource"/>, and <c>Start</c>, whose <c>EngineWorker.Open</c> returns one attempt's <c>EngineSessionHandle</c>. Its
    /// <c>Extend</c> adds the device members on <c>context</c> (and the deprecated <c>device</c> alias), the metadata naming the device, the app's
    /// builds, the screen's viewport and selector, and the keyboard's <c>IsShownAsync</c>. A device keeps permissions, keychain, and installed apps
    /// from one attempt to the next. Contract v2 has no manifest <c>selectsDevice</c>, <c>grantsAllPermissions</c>, <c>isolation</c>, or
    /// <c>workers</c> fact: <c>Prepare</c> reports the workers it bound and their limit, the pool reads <c>E2E_DEVICE</c> itself, and the app's
    /// permissions (<c>all</c> included) are read as declared.
    /// </summary>
    /// <param name="options">The engine's options. Needs a platform.</param>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c>: the options are invalid.</exception>
    public static Engine<MobileResource> Create(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return BuildEngine(new MobileRuntime(options));
    }

    /// <summary>
    /// Assembles the v2 engine for one runtime, which <see cref="Create"/> returns: the seam unit tests script. Upstream's <c>buildEngine</c>:
    /// <c>Prepare</c> binds a device per worker slot and hands each worker its <see cref="MobileResource"/>, <c>Start</c> starts one worker
    /// scope on it, and each <c>Open</c> of that worker is one attempt's handle (the first on the worker's own device, a further one, as
    /// upstream's <c>openAnother</c>, on another free device).
    /// </summary>
    internal static Engine<MobileResource> BuildEngine(MobileRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        var platform = runtime.Options.Platform.WireName();
        var engine = new Engine<MobileResource>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = platform,
            AppIdentity = (app, projectRoot) => AppIdentityOf(runtime.Options.App, app, projectRoot),
            Validate = (app, info) =>
            {
                runtime.Pool.LaunchDevice(info.Overrides);
                Validate(app, info, runtime.Options.Platform);
            },
            // A device picks where the app runs, not what the agent sees, so launches on different devices share recordings.
            ReplayProfile = _ => null,
            Doctor = info => runtime.DoctorAsync(info, info.Signal),
            Prepare = options => MobileWorker.PrepareAsync(runtime, options),
            Start = options => MobileWorker.StartAsync(runtime, options),
        };
        Runtimes.Add(engine, runtime);
        return engine;
    }

    /// <summary>The runtime <paramref name="engine"/> was built over, or null for an engine <see cref="Create"/> did not make. Upstream's <c>runtimeOf</c>.</summary>
    internal static MobileRuntime? RuntimeOf(IEngineDefinition engine) =>
        Runtimes.TryGetValue(engine, out var runtime) ? runtime : null;

    /// <summary>
    /// The engine's <c>appIdentity</c> over the app its options carry (an engine built in code), else the target's declaration: the bundle id, else the build path from the project root (upstream's <c>appIdentity</c>).
    /// </summary>
    internal static string AppIdentityOf(MobileAppDeclaration? own, EngineAppDeclaration app, string projectRoot)
    {
        ArgumentNullException.ThrowIfNull(app);
        var bundleId = own?.BundleId ?? app.BundleId;
        var appPath = own?.AppPath ?? app.AppPath;
        return bundleId ?? (appPath is null ? MobileEngine.Name : Paths.PortableAppPath(appPath, projectRoot));
    }

    /// <summary>The device-app checks over the declaration the harness checked and this platform: the engine's <c>validate</c>.</summary>
    internal static void Validate(EngineAppDeclaration app, EngineValidateOptions options, MobilePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        Validate(
            new MobileAppDeclaration
            {
                BundleId = app.BundleId,
                AppPath = app.AppPath,
                LaunchArguments = app.LaunchArguments,
                LaunchArgumentValues = app.LaunchArgumentValues?.ToDictionary(
                    pair => pair.Key,
                    pair => (LaunchArgumentValue?)pair.Value,
                    StringComparer.Ordinal
                ),
                AllPermissions = app.AllPermissions,
                LinkBase = app.LinkBase,
            },
            app.Url,
            options.FileApp,
            platform
        );
        Permissions.AssertPermissions("app.permissions", app.Permissions, "INVALID_CONFIG");
    }

    /// <summary>
    /// The device-app checks over the target's app and URL. Upstream's <c>validateApp</c> in <c>mobile/src/app.ts</c>.
    /// </summary>
    internal static void Validate(MobileAppDeclaration app, string? url, bool fileApp, MobilePlatform platform)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.BundleId is not null && string.IsNullOrWhiteSpace(app.BundleId))
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.bundleId must be a non-empty string");
        }

        if (app.AppPath is not null && string.IsNullOrWhiteSpace(app.AppPath))
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.appPath must be a non-empty string");
        }

        if (fileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url names a file on this machine, and a mobile() target drives an installed app, not a local file; test the app with app.bundleId or app.appPath"
            );
        }

        if (url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.url is declared, but a mobile() target cannot open a website in the device's browser yet; test the installed app with app.bundleId or app.appPath. When it lands, note that {LoopbackNotes[platform]}"
            );
        }

        if (app.BundleId is null && app.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile() needs app.bundleId or app.appPath: it launches an installed app, such as app: { bundleId: 'com.example.app' }"
            );
        }

        if (app.BundleId is not null && DeviceLinks.IsLink(app.BundleId))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.bundleId names an app by bundle id, package, or display name, not a link; a test opens a deep link or web link with screen.navigate"
            );
        }

        DeviceLinks.CheckLinkBase(app.LinkBase);
        DeviceLaunchArguments.AssertLaunchArgumentsFor(
            platform,
            "app.launchArguments",
            DeviceLaunchArguments.CheckLaunchArguments(
                "app.launchArguments",
                app.LaunchArguments,
                app.LaunchArgumentValues
            )
        );
        Permissions.AssertPermissions("app.permissions", app.Permissions, "INVALID_CONFIG");
    }
}
