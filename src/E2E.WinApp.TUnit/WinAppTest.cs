// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.TUnit;
using global::TUnit.Core;

namespace E2E.WinApp.TUnit;

/// <summary>
/// Base class for a TUnit test that drives a Windows desktop app. It launches the app fresh before each test and ends it after.
/// The app comes from <c>targets[0]</c> of <c>e2e.config.json</c>: <c>{ "platform": "windows", "app": { "appPath": "...", "bundleId": "..." } }</c>,
/// where <c>appPath</c> is the executable to launch and <c>bundleId</c> its process name. Override <see cref="AppId"/> or <see cref="AppPath"/>
/// to set them in code. The tests need an unlocked interactive desktop: keys and clicks go to the window in the foreground.
/// <para><c>E2E_WINAPP_APP_PATH</c> names the executable over the config, so one config serves a build in another place.</para>
/// </summary>
public abstract class WinAppTest : E2ETest
{
    private E2EConfig? _config;

    /// <summary>The app's process name: <c>targets[0].app.bundleId</c>. Null when the target names the executable alone.</summary>
    protected virtual string? AppId => WinAppHost.AppId(base.Config);

    /// <summary>The executable the run launches, relative to the folder of <c>e2e.config.json</c>: <c>E2E_WINAPP_APP_PATH</c>, else <c>targets[0].app.appPath</c>. Null attaches to the running app <see cref="AppId"/> names.</summary>
    protected virtual string? AppPath => WinAppHost.AppPath(base.Config);

    /// <summary>The window fixture of the test's session: open and close the app, resize and maximize its window, answer a dialog.</summary>
    protected Window Window =>
        (
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        ).Members<Window>();

    /// <summary>The test's window session: the pointer and scroll actions the locator API does not carry (<c>SwipeAsync</c>, <c>LongPressAsync</c>, <c>HoverAsync</c>, <c>DragToAsync</c>).</summary>
    protected WindowSession Session => Window.Session;

    /// <summary>The options of the engine.</summary>
    protected virtual WinAppOptions CreateWinAppOptions() => WinAppHost.Options(base.Config, AppId, AppPath);

    /// <summary>The config with the target's engine set to the <see cref="WinAppEngine"/> over the app the target names.</summary>
    protected override E2EConfig Config =>
        _config ??= base.Config.WithTarget(base.Config.Target.Name, WinAppEngine.Create(CreateWinAppOptions()));

    /// <summary>A desktop app is slower than a browser: each action waits for the window to settle, and the model sees a new tree after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);

    /// <summary>Relaunches the app. It runs after the base hook that starts the session.</summary>
    [Before(HookType.Test)]
    public async Task OpenAppAsync(CancellationToken cancellationToken) =>
        await WinAppHost.OpenAsync(Window, cancellationToken);
}
