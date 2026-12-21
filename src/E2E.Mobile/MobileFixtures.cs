// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// What a context on a <see cref="MobileEngineAdapter"/> holds beside <c>App</c>: its <see cref="Context"/> (the app on the device, with the device's
/// members flat on it), its <see cref="Screen"/>, and the app's builds as <see cref="App"/>. Read it from <c>context.Members&lt;MobileFixtures&gt;()</c>
/// after a typed <see cref="Launch.LaunchAsync{TFixtures}(E2E.Engine.IEngine{TFixtures}, LaunchOptions, CancellationToken)"/>. Upstream's
/// <c>MobileFixtures</c> (<c>mobile/fixtures.ts</c>); the deprecated <c>device</c> alias is not exposed, since <c>Device</c> is internal here and
/// <see cref="MobileContext"/> carries the device's own members.
/// </summary>
public sealed class MobileFixtures
{
    internal MobileFixtures(MobileContext context, Screen screen, MobileApp app)
    {
        Context = context;
        Screen = screen;
        App = app;
    }

    /// <summary>The app of the device: its <c>InstallAsync</c>, <c>UninstallAsync</c>, and <c>IsInstalledAsync</c>, read through <c>app.Members&lt;MobileApp&gt;()</c>.</summary>
    public MobileApp App { get; }

    /// <summary>The app on the device, with the device management flat on it: <c>Context.SetLocaleAsync(...)</c>.</summary>
    public MobileContext Context { get; }

    /// <summary>The app's one screen: the same object as the context's <c>Screen</c>.</summary>
    public Screen Screen { get; }
}

/// <summary>
/// The app of a mobile target: what the engine adds to core's <c>App</c>, read as <c>app.Members&lt;MobileApp&gt;()</c>. Upstream's <c>MobileApp</c>
/// (<c>mobile/fixtures.ts</c>), which extends core's <c>App</c> with builds; a C# object takes no members at run time.
/// </summary>
public sealed class MobileApp
{
    private readonly Func<string?, InstallAppOptions?, Task<InstalledApp>> _install;
    private readonly Func<string?, Task<bool>> _uninstall;
    private readonly Func<string?, Task<bool>> _isInstalled;

    private MobileApp(
        Func<string?, InstallAppOptions?, Task<InstalledApp>> install,
        Func<string?, Task<bool>> uninstall,
        Func<string?, Task<bool>> isInstalled
    )
    {
        _install = install;
        _uninstall = uninstall;
        _isInstalled = isInstalled;
    }

    internal static MobileApp Create(EngineStepFactory step, Func<MobileSurface> live, Func<MobileSurface?> current)
    {
        var install = step.Step<string?, InstallAppOptions?, InstalledApp>(
            new EngineStepOptions
            {
                Name = "app.install",
                Label = args => args[0] as string ?? current()?.AppPath ?? "appPath",
            },
            (call, appPath, options) => live().InstallAppAsync(appPath, options, call.Signal)
        );
        var uninstall = step.Step<string?, bool>(
            new EngineStepOptions
            {
                Name = "app.uninstall",
                Label = args => DeviceLinks.AppLabel(args[0] as string ?? current()?.PinnedApp ?? "app"),
            },
            (call, app) => live().UninstallAppAsync(app, call.Signal)
        );
        var isInstalled = step.Step<string?, bool>(
            new EngineStepOptions
            {
                Name = "app.isInstalled",
                Label = args => DeviceLinks.AppLabel(args[0] as string ?? current()?.PinnedApp ?? "app"),
            },
            (call, app) => live().IsAppInstalledAsync(app, call.Signal)
        );
        return new MobileApp(
            (appPath, options) => install(appPath, options),
            app => uninstall(app),
            app => isInstalled(app)
        );
    }

    /// <summary>Installs a build on the device: <paramref name="appPath"/>, or the target's <c>app.appPath</c>. Upstream's <c>install</c>.</summary>
    public Task<InstalledApp> InstallAsync(string? appPath = null, InstallAppOptions? options = null) =>
        _install(appPath, options);

    /// <summary>Removes an app, by bundle id or package, from the device; without one, the pinned app. Resolves to whether it was installed. Upstream's <c>uninstall</c>.</summary>
    public Task<bool> UninstallAsync(string? app = null) => _uninstall(app);

    /// <summary>Whether an app, by bundle id or package, is on the device; without one, the pinned app. Upstream's <c>isInstalled</c>.</summary>
    public Task<bool> IsInstalledAsync(string? app = null) => _isInstalled(app);
}

/// <summary>
/// What a mobile target adds to <c>screen</c>, read as <c>screen.Members&lt;MobileScreenMembers&gt;()</c>: the screen's viewport and an agent-device selector.
/// Upstream's <c>MobileScreenMembers</c> (<c>mobile/fixtures.ts</c>); the other members of upstream's <c>MobileScreen</c> are core <c>Screen</c> members here
/// (<see cref="Screen.NavigateAsync(string, ActionOptions?, CancellationToken)"/>, <see cref="Screen.BackAsync(ActionOptions?, CancellationToken)"/>, and
/// <see cref="Screen.Keyboard"/>).
/// </summary>
public sealed class MobileScreenMembers
{
    private readonly Screen _screen;
    private readonly Func<Task<ViewportSize>> _viewport;

    private MobileScreenMembers(Screen screen, Func<Task<ViewportSize>> viewport)
    {
        _screen = screen;
        _viewport = viewport;
    }

    internal static MobileScreenMembers Create(Screen screen, EngineStepFactory step, Func<MobileSurface> live)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(live);
        var viewport = step.Step<ViewportSize>(new EngineStepOptions { Name = "screen.viewport" }, call =>
        {
            var surface = live();
            return surface.ViewportAsync(call.Timeout, call.Signal);
        });
        return new MobileScreenMembers(screen, () => viewport());
    }

    /// <summary>Reads the screen size in the coordinate space of screen taps. Upstream's <c>viewport</c>.</summary>
    public Task<ViewportSize> ViewportAsync() => _viewport();

    /// <summary>
    /// A locator from an agent-device selector (<c>"id=SW_VERSION_SPECIFIER"</c>, <c>"role=text label="26.2""</c>), for nodes the closed
    /// <c>Screen</c> query vocabulary cannot name. Same polling and strictness as any locator. Upstream's <c>locator</c>.
    /// </summary>
    public Locator Locator(string selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        return EngineExtend.CustomLocator(_screen, DeviceLocator.SelectorExpression(selector));
    }
}

/// <summary>
/// The keyboard of a phone's screen: core's keyboard with <see cref="IsShownAsync"/> beside it. Upstream's <c>MobileKeyboard</c> (<c>mobile/fixtures.ts</c>).
/// </summary>
public sealed class MobileKeyboard : E2E.Keyboard
{
    private readonly Func<Task<bool>> _isShown;

    private MobileKeyboard(E2E.Keyboard core, Func<Task<bool>> isShown)
        : base(core) => _isShown = isShown;

    internal static MobileKeyboard Create(E2E.Keyboard core, EngineStepFactory step, Func<MobileSurface> live)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(live);
        var isShown = step.Step<bool>(new EngineStepOptions { Name = "screen.keyboard.isShown" }, call =>
        {
            var surface = live();
            var input = surface.InputBudget("screen.keyboard.isShown", call.Timeout, call.Signal, call.TimeoutSignal);
            return surface.KeyboardShownAsync(call.Signal, input);
        });
        return new MobileKeyboard(core, () => isShown());
    }

    /// <summary>
    /// Whether the soft keyboard is on screen, from a capture (taken again, within the action timeout, while the keyboard is still moving). It reads the
    /// screen as it is now, so right after an action that opens or closes the keyboard, poll it with <c>Expect.Poll</c>. Changes nothing on the device.
    /// Upstream's <c>isShown</c>.
    /// </summary>
    public Task<bool> IsShownAsync() => _isShown();
}

/// <summary>
/// What <c>App.OpenAsync(options)</c> takes on a device. A fresh launch of the pinned app carries the target's
/// <c>app.launchArguments</c> and <c>app.permissions</c> unless these replace them. Upstream's <c>MobileAppOpenOptions</c> (<c>mobile/fixtures.ts</c>).
/// </summary>
public record MobileAppOpenOptions : AppOpenOptions
{
    /// <summary>Open this installed app by bundle id, package, or display name for this call only.</summary>
    public string? App { get; init; }

    /// <summary>Arguments a fresh launch hands the app: its process arguments on iOS, <c>am start</c> arguments on Android.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Arguments a fresh launch hands the app, as an object of argument name to value. Upstream's <c>launchArguments</c> object form.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    /// <summary>Permissions the app holds before a fresh launch, each granted, denied, or reset.</summary>
    public IReadOnlyDictionary<DevicePermission, PermissionState>? Permissions { get; init; }

    /// <summary>Grants every permission before a fresh launch, in one agent-device <c>all</c> grant.</summary>
    public bool AllPermissions { get; init; }
}

/// <summary>
/// What <c>Screen.NavigateAsync(url, options)</c> takes on a device. Upstream's <c>MobileNavigateOptions</c> (<c>mobile/fixtures.ts</c>).
/// </summary>
public sealed class MobileNavigateOptions : ActionOptions
{
    /// <summary>The app the link opens into, by bundle id, package, or display name; default the pinned app. On Android without one, the OS routes the link.</summary>
    public string? App { get; init; }
}
