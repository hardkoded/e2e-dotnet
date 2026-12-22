// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Desktop;

/// <summary>
/// The desktop engine for e2e: a desktop app's body built with the public <see cref="EngineManifest.DefineEngine"/>, validated by the same rules
/// and graded by the same capabilities as any other engine. It drives the target's macOS or Windows app on this machine, one worker at a time. A test
/// launches the app with <c>app.open()</c>; every test ends with the app quit. A run that includes this target stops before any test starts on
/// any OS but macOS and Windows. Port of upstream's <c>desktop()</c> in <c>@e2e-dev/desktop</c> (<c>engine.ts</c>). .NET-only holder name: C# has no free
/// functions, and a method cannot take the name of its namespace.
/// </summary>
public static partial class DesktopEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "desktop";

    /// <summary>The name of the fixture the engine contributes, <see cref="Desktop"/>. Upstream's <c>fixtures: { desktop }</c>.</summary>
    public const string FixtureName = "desktop";

    /// <summary>The version of the engine. Upstream's <c>version</c>, read from its <c>package.json</c>.</summary>
    public const string EngineVersion = "0.0.1";

    /// <summary>
    /// What <c>perform</c> honors without physical input: the accessibility API (UI Automation on Windows), and keys sent into the app's own event queue
    /// (its window's message queue on Windows), which reach its key window while it stays in the background. On Windows a key combo with a modifier
    /// (other than Shift with a letter) needs the real keyboard, so the driver refuses it without physical input.
    /// </summary>
    private static readonly string[] s_actions =
    [
        "tap",
        "secondaryTap",
        "fill",
        "clear",
        "check",
        "uncheck",
        "focus",
        "scrollIntoView",
        "selectOption",
        "swipe",
        "press",
    ];

    /// <summary>What physical input adds: a double click and the pointer over a control, which need the real pointer, and taps at a point.</summary>
    private static readonly string[] s_physicalActions = [.. s_actions, "doubleTap", "hover"];

    private static readonly string[] s_physicalPointerActions = ["tap", "doubleTap", "secondaryTap", "hover"];

    /// <summary>
    /// Creates one desktop engine. Its platform label is the OS it runs on (<c>macos</c> or <c>windows</c>). A test launches the app with
    /// <c>app.open()</c>; every test ends with the app quit. Upstream's <c>desktop()</c>.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(DesktopOptions? options = null) => Create(options, null, DesktopHost.Current);

    /// <summary>The engine over a driver of the caller's making and a host of the caller's naming: the seam unit tests script. Upstream's <c>loadDriver</c> parameter of <c>DesktopSurface</c>.</summary>
    internal static EngineHandle Create(DesktopOptions? options, Func<IDesktopDriver>? loadDriver, DesktopHost host)
    {
        var resolved = DesktopOptionsResolver.Resolve(options);
        // Off macOS and Windows the label is never used: the run stops in `prepare`.
        var platform = DesktopOptionsResolver.HostPlatform(host.Description) ?? "macos";
        var surface = new DesktopSurface(resolved, platform, loadDriver);
        // One init's disposal, memoized: a repeated dispose reports the original result, even after the driver shut down. Upstream's `disposal ??=`.
        // The surface is kept and re-inited for the next host, so the memo lives for one init and is cleared when the next one starts.
        var disposalGate = new object();
        Task? disposal = null;
        var physical = resolved.PhysicalInput;
        var cleanup = (int)Math.Min(E2EDefaults.CleanupTimeout.TotalMilliseconds, int.MaxValue);
        DesktopOperation Operation(OperationContext context) =>
            DesktopOperation.Of(context, E2EDefaults.ActionTimeout, context.Signal);
        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = platform,
                // One worker per target: two would share one screen and one app.
                Workers = 1,
                Validate = (app, options) => Validate(app, options, platform),
                Prepare = info =>
                {
                    ArgumentNullException.ThrowIfNull(info);
                    DesktopOptionsResolver.RequireSupportedOS(host.Description);
                    return Task.FromResult<EnginePrepareResult?>(
                        new EnginePrepareResult { Workers = surface.Prepare() }
                    );
                },
                Doctor = async info =>
                {
                    ArgumentNullException.ThrowIfNull(info);
                    return DesktopOptionsResolver.HostPlatform(host.Description) is not null
                        ? await surface.DoctorAsync(info).ConfigureAwait(false)
                        :
                        [
                            new EngineDoctorCheck(
                                "platform",
                                EngineDoctorStatus.Fail,
                                DesktopOptionsResolver.UnsupportedPlatform(host.Description)
                            ),
                        ];
                },
                Init = info =>
                {
                    ArgumentNullException.ThrowIfNull(info);
                    lock (disposalGate)
                    {
                        disposal = null;
                    }

                    DesktopOptionsResolver.RequireSupportedOS(host.Description);
                    return surface.InitAsync(
                        new DesktopInitInfo
                        {
                            ProjectRoot = info.ProjectRoot ?? Directory.GetCurrentDirectory(),
                            App = info.App ?? new EngineAppInfo(),
                            Headed = info.Headed,
                            Env = info.Env,
                            Signal = info.Signal,
                            Log = info.Log,
                        }
                    );
                },
                StartAttempt = context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    try
                    {
                        // Desktop takes no launch settings: any override is refused (upstream's `rejectUnknownOptions('desktop launch', overrides, [])`).
                        Internal.Options.RejectUnknownOptions("desktop launch", context.Overrides);
                    }
                    catch (TestException refused)
                    {
                        return Task.FromException(refused);
                    }

                    lock (disposalGate)
                    {
                        if (disposal is not null)
                        {
                            return Task.FromException(
                                new EngineException(
                                    "INVALID_STATE",
                                    "cannot open a context on a disposed desktop runtime",
                                    retryable: false
                                )
                            );
                        }
                    }

                    surface.StartAttempt(
                        new DesktopAttemptContext
                        {
                            ArtifactsDir = context.ArtifactsDir
                                ?? Path.Combine(Path.GetTempPath(), "e2e-desktop-artifacts"),
                            Screen = context.Screen is { } sink ? observation => sink(ToSnapshot(observation)) : null,
                            Environment = context.Environment,
                        }
                    );
                    return Task.CompletedTask;
                },
                EndAttempt = context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    return surface.EndAttemptAsync(context.Signal, TimeoutMs(context.Timeout));
                },
                Dispose = context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    lock (disposalGate)
                    {
                        return disposal ??= surface.DisposeAsync(context.Signal, TimeoutMs(context.CleanupTimeout));
                    }
                },
                Observe = async (context, options) =>
                    ToSnapshot(await surface.ObserveAsync(Operation(context), options).ConfigureAwait(false)),
                Locate = (expression, context) => surface.LocateAsync(expression, Operation(context)),
                Perform = (nodeRef, action, context) => surface.PerformAsync(nodeRef.Id, action, Operation(context)),
                Actions = ActionKinds(physical),
                PerformAt = physical
                    ? (point, action, context) => surface.PerformAtAsync(point, action, Operation(context))
                    : null,
                PointerActions = physical ? PointerActionKinds(physical) : null,
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) => surface.TypeTextAsync(text, replace, Operation(context)),
                    Press = (key, context) => surface.PressKeyAsync(key, Operation(context)),
                },
                // No `Open`: a desktop app loads its own windows, so the runner serves `app.open()` with `Restart`, a fresh launch.
                Session = new EngineSessionSpec { Restart = context => surface.RestartAsync(Operation(context)) },
                // No `Open`: only the app opens a window.
                Screens = new EngineScreensSpec
                {
                    List = async context => await surface.ScreensAsync(Operation(context)).ConfigureAwait(false),
                    Activate = (id, context) => surface.ActivateScreenAsync(id, Operation(context)),
                    Close = (id, context) => surface.CloseScreenAsync(id, Operation(context)),
                },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (options, context) =>
                        options?.FullPage == true
                            ? Task.FromException<Blob>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "a desktop screenshot captures the window; there is no page beyond it to capture"
                                )
                            )
                            : surface.ScreenshotAsync(Operation(context), options?.Clip),
                },
                Fixtures = new Dictionary<string, Delegate>
                {
                    [FixtureName] = new Func<EngineFixtureContext, Desktop>(context => new Desktop(
                        surface,
                        () => context,
                        E2EDefaults.ActionTimeout
                    )),
                },
            }
        );

        int TimeoutMs(TimeSpan timeout) =>
            timeout == TimeSpan.Zero ? cleanup : (int)Math.Min(timeout.TotalMilliseconds, int.MaxValue);
    }

    /// <summary>The locator action kinds a desktop engine declares, with physical input or without it. Upstream's <c>actions</c>.</summary>
    internal static IReadOnlyList<string> ActionKinds(bool physicalInput) =>
        physicalInput ? s_physicalActions : s_actions;

    /// <summary>The pointer action kinds a desktop engine declares: only with physical input. Upstream's <c>pointerActions</c>.</summary>
    internal static IReadOnlyList<string> PointerActionKinds(bool physicalInput) =>
        physicalInput ? s_physicalPointerActions : [];

    /// <summary>
    /// A desktop target launches an app: <c>bundleId</c> names an installed one (a bundle id or an app name on macOS, an executable's name on
    /// Windows), or <c>appPath</c> names a built <c>.app</c> bundle or <c>.exe</c>. Either extension passes here, since a config loads on any OS;
    /// <c>init</c> refuses the other OS's. The identity that binds saved sessions is the bundle id, else the build path. Upstream's
    /// <c>validateDesktopApp</c> in <c>app.ts</c>.
    /// </summary>
    /// <param name="app">The target's declared <c>app</c>.</param>
    /// <param name="options">The engine contract's validate options.</param>
    /// <param name="platform">The OS the engine drives: <c>macos</c> or <c>windows</c>.</param>
    public static EngineValidateResult? Validate(
        EngineAppDeclaration app,
        EngineValidateOptions options,
        string platform
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url names a file, but a desktop() target drives an installed app; name it with app.bundleId or app.appPath"
            );
        }

        if (app.Url is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.url is declared, but a desktop() target drives an installed app; name it with app.bundleId or app.appPath"
            );
        }

        if (app.LinkBase is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.linkBase is declared, but a desktop() target opens no links; app.open() launches the app"
            );
        }

        if (app.Permissions is not null || app.AllPermissions)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.permissions is declared, which a desktop() target cannot set"
            );
        }

        var launchArguments = DesktopLaunchArguments.CheckLaunchArguments(
            "app.launchArguments",
            app.LaunchArguments,
            app.LaunchArgumentValues?.ToDictionary(
                pair => pair.Key,
                pair => (LaunchArgumentValue?)pair.Value,
                StringComparer.Ordinal
            )
        );

        if (app.BundleId is not null && app.BundleId.Length == 0)
        {
            throw new ConfigurationException("INVALID_CONFIG", "app.bundleId must be a non-empty string");
        }

        if (app.BundleId is null && app.AppPath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "a desktop() target needs app.bundleId or app.appPath: it launches an installed app, such as app: { bundleId: 'com.example.app' } or app: { appPath: 'build/Example.app' }"
            );
        }

        if (app.AppPath is not null && !AppPathKind().IsMatch(app.AppPath))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"app.appPath must name a macOS .app bundle or a Windows .exe, got {System.Text.Json.JsonSerializer.Serialize(app.AppPath)}"
            );
        }

        if (platform == "windows" && launchArguments?.Values is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.launchArguments is an object, which only a macOS app reads, as user defaults; a Windows desktop() target takes a list of command-line arguments, such as ['--profile', 'test']"
            );
        }

        if (app.BundleId is not null)
        {
            return new EngineValidateResult { AppIdentity = app.BundleId };
        }

        // The declared build path, relative and with `/`, names the same app on every machine and OS: `./build/App.app/` is `build/App.app`.
        var identity = TargetApps.PortableAppPath(app.AppPath, null)!;
        return new EngineValidateResult
        {
            AppIdentity = identity.Length > 1 && identity[^1] == '/' ? identity[..^1] : identity,
        };
    }

    /// <summary>
    /// The snapshot of an observation: the one window root, its viewport, and the pixels the engine took. .NET-only: the surface reads the
    /// observation the port's session returns, and upstream's returns the snapshot.
    /// </summary>
    private static EngineSnapshot ToSnapshot(Observation observation) =>
        new(
            observation.Roots.Count > 0
                ? observation.Roots[0]
                : new SemanticNode(new NodeRef(DesktopNodes.RootId, ""), Role: "window"),
            new ViewportSize { Width = observation.Viewport?.Width ?? 0, Height = observation.Viewport?.Height ?? 0 }
        )
        {
            Location = observation.Location,
            Tabs = observation.Tabs,
            Truncated = observation.Truncated,
            KeyboardVisible = observation.KeyboardVisible,
            Pixels = observation.Pixels is { } pixels
                ? new ObservationPixels(
                    pixels.Png,
                    "image/png",
                    PngDimension(pixels.Png, 16),
                    PngDimension(pixels.Png, 20),
                    pixels.Scale,
                    pixels.Scroll
                )
                : null,
            MaskedRegionCount = observation.Pixels?.MaskedRegionCount ?? observation.MaskedRegionCount,
        };

    /// <summary>One big-endian dimension of a PNG's header: width at offset 16, height at 20. 0 for bytes too short to hold one.</summary>
    private static int PngDimension(byte[] png, int offset) =>
        png.Length < offset + 4
            ? 0
            : (png[offset] << 24) | (png[offset + 1] << 16) | (png[offset + 2] << 8) | png[offset + 3];

    [GeneratedRegex(
        @"(\.app[/\\]?|\.exe)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AppPathKind();
}
