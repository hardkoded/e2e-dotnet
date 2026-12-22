// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// The Electron engine for e2e: an Electron app's body built with the public <see cref="EngineManifest.DefineEngine"/>, validated by the
/// same rules and graded by the same capabilities as any other engine. Core imports nothing from here, and this package imports nothing from
/// another engine and no automation library: it speaks the DevTools protocol itself. Port of upstream's <c>engine.ts</c> (<c>electron()</c>
/// and <c>ElectronEngine</c>) and <c>engine-entry.ts</c>. .NET-only holder name: C# has no free functions, and a method cannot take the
/// name of its namespace.
/// </summary>
public static class ElectronEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "electron";

    /// <summary>The name of the fixture the engine contributes, <see cref="Electron"/>. Upstream's <c>fixtures: { electron }</c>.</summary>
    public const string FixtureName = "electron";

    /// <summary>The platform the engine drives. Upstream's <c>platform</c>.</summary>
    public const string Platform = "electron";

    /// <summary>The version of this engine, as upstream reads its package's.</summary>
    public const string EngineVersion = "0.1.0";

    /// <summary>
    /// Creates one Electron engine. A test launches the app with <c>app.open()</c>, on an empty user-data directory of its attempt's own;
    /// <c>app.restart()</c> relaunches it on the same data, <c>context.storage.clear()</c> quits it and empties the data, leaving it closed until the next <c>app.open()</c>, and every test ends with the app quit.
    /// Its windows are the tabs the agent and a window's <c>activate()</c> switch between, and the screens of a test's <c>context</c>: <c>screen</c> stays
    /// on the first, whichever one is active. Upstream's <c>electron()</c>.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(ElectronOptions? options = null)
    {
        var resolved = ElectronOptionsResolver.Resolve(options);
        var surface = new ElectronSurface(resolved);
        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = Platform,
                Prepare = surface.PrepareAsync,
                Doctor = surface.DoctorAsync,
                Init = surface.InitAsync,
                StartAttempt = surface.StartAttemptAsync,
                SettleAttempt = surface.SettleAttemptAsync,
                EndAttempt = surface.EndAttemptAsync,
                Dispose = surface.DisposeAsync,
                Observe = surface.ObserveAsync,
                Locate = surface.LocateAsync,
                ViewportIntersection = surface.ViewportIntersectionAsync,
                Perform = surface.PerformAsync,
                Actions = [.. EngineActionKinds.Locator, "blur", "multiTap", "setInputFilePayloads"],
                TapModifiers = true,
                // Chromium paints the whole page past the viewport, and the masks with it.
                PerformAt = surface.PerformAtAsync,
                PointerActions = EngineActionKinds.Pointer,
                // Each window's console calls and uncaught errors, and the main process's console.
                Logs = true,
                Errors = true,
                DomClasses = true,
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, operation) => surface.TypeTextAsync(text, replace, operation),
                    Press = (key, operation) => surface.PressKeyAsync(key, operation),
                },
                Validate = (app, info) => Validate(app, info, resolved.ExecutablePath),
                ReplayProfile = _ => resolved.Touchscreen ? new JsonObject { ["touchscreen"] = true } : null,
                // No `Open`: an Electron app loads its own pages, so the runner serves `app.open()` with `Restart`, a fresh launch.
                Session = new EngineSessionSpec
                {
                    Back = surface.BackAsync,
                    OpenApp = (options, operation) => surface.OpenAppAsync(options, operation),
                    Restart = surface.RestartAsync,
                    Reset = surface.ResetAsync,
                    Close = surface.CloseAppAsync,
                    SwitchTab = surface.SwitchTabAsync,
                    CloseTab = surface.CloseTabAsync,
                },
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (screenshotOptions, operation) =>
                        surface.ScreenshotAsync(operation, screenshotOptions),
                    StartVideo = surface.StartVideoAsync,
                    StopVideo = _ => surface.StopVideoAsync(),
                },
                // No `Open`: only the app opens a window.
                Screens = new EngineScreensSpec
                {
                    List = surface.ScreensAsync,
                    Activate = (id, operation) => surface.ActivateWindowAsync(surface.ScreenWindow(id), operation),
                    Close = (id, operation) =>
                        surface.CloseWindowAsync(surface.ScreenWindow(id, allowFailedTouch: true), operation),
                },
                Members = new EngineMembersSpec
                {
                    Screen = new Func<EngineFixtureContext, ElectronScreenMembers>(context =>
                        ElectronScreenMembers.Create(surface, context)
                    ),
                },
                // Each launch gets a user-data directory of its attempt's own, so a second app process shares nothing with the first.
                Sibling = () => Create(options),
                Fixtures = new Dictionary<string, Delegate>
                {
                    [FixtureName] = new Func<EngineFixtureContext, Electron>(context => new Electron(
                        surface,
                        () => context,
                        E2EDefaults.ActionTimeout
                    )),
                },
            }
        );
    }

    /// <summary>
    /// An Electron target names the app the Electron binary runs, <c>app.appPath</c> (its directory or main script), unless
    /// <paramref name="executablePath"/> names a packaged app that knows its own. It has no URL: the app loads its own pages. The identity
    /// is the declared <c>appPath</c>, relative and with <c>/</c> separators; a packaged app gets none, so declare <c>identity</c> to tell
    /// two packaged apps of one target apart. Upstream's <c>validate</c>.
    /// </summary>
    public static EngineValidateResult? Validate(
        EngineAppDeclaration app,
        EngineValidateOptions options,
        string? executablePath
    )
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);
        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "declares app.url, but an electron() target launches an app that loads its own pages; name the app with app.appPath, its directory or main script"
            );
        }

        (string Key, string? Value, string Message)[] refused =
        [
            (
                "url",
                app.Url,
                "declares app.url, but an electron() target launches an app that loads its own pages; name the app with app.appPath, its directory or main script"
            ),
            (
                "basicAuth",
                app.BasicAuth is null ? null : "set",
                "declares app.basicAuth, but an electron() target has no URL to send it to"
            ),
            (
                "linkBase",
                app.LinkBase,
                "declares app.linkBase, but an electron() target opens no links; the app loads its own pages"
            ),
            (
                "bundleId",
                app.BundleId,
                "declares app.bundleId, which an electron() target cannot launch; name the app with app.appPath"
            ),
            (
                "permissions",
                app.Permissions is null && !app.AllPermissions ? null : "set",
                "declares app.permissions, which an electron() target cannot set"
            ),
        ];
        foreach (var entry in refused)
        {
            if (entry.Value is not null)
            {
                throw new ConfigurationException("INVALID_CONFIG", entry.Message);
            }
        }

        if (app.AppPath is not null && string.IsNullOrWhiteSpace(app.AppPath))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "app.appPath must be a path, the app's directory or main script"
            );
        }

        ElectronOptionsResolver.CheckLaunchArguments(app.LaunchArguments);

        if (app.AppPath is null && executablePath is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "needs app.appPath, the Electron app's directory or main script, such as app: { appPath: '.' }; or name a packaged app with electron({ executablePath })"
            );
        }

        // The declared path, relative and with `/`, names the same app on every machine and OS. A packaged app's executablePath is this
        // machine's install location, so it names none.
        return app.AppPath is null
            ? null
            : new EngineValidateResult { AppIdentity = TargetApps.PortableAppPath(app.AppPath, null)! };
    }
}
