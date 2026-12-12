// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;
using E2E.Bidi.Launch;
using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi;

/// <summary>
/// The experimental WebDriver BiDi engine for e2e: a browser driven through the W3C WebDriver BiDi protocol, built with the public
/// <see cref="EngineManifest.DefineEngine"/>, validated by the same rules and graded by the same capabilities as any other engine. Firefox
/// speaks BiDi itself; Chromium speaks it through the chromium-bidi mapper, which this package runs in a child process over the browser's
/// DevTools endpoint. Core imports nothing from here, and this package imports nothing from another engine and no automation library. It
/// adds browser members on <c>context</c>, a subset of the web engine's with the same names, and <c>Locator</c> and <c>FrameLocator</c> on
/// each screen. Port of upstream's <c>engine.ts</c> (<c>bidi()</c> and <c>BidiEngine</c>) and <c>engine-entry.ts</c>. .NET-only holder name:
/// C# has no free functions, and a method cannot take the name of its namespace.
/// </summary>
public static class BidiEngine
{
    /// <summary>The engine's name. Upstream's <c>name</c>.</summary>
    public const string Name = "bidi";

    /// <summary>The platform the engine drives. Upstream's <c>platform</c>.</summary>
    public const string Platform = "web";

    /// <summary>The version of this engine, as upstream reads its package's.</summary>
    public const string EngineVersion = "0.1.0";

    /// <summary>
    /// Creates one WebDriver BiDi engine: one browser per worker, launched from a pinned build the engine downloads (or
    /// <see cref="BidiOptions.ExecutablePath"/>), and one user context per attempt, so every context starts with no cookies, storage, or tabs of
    /// another and runs beside the others on the same browser. Experimental: its <c>context</c> members cover navigation, reads,
    /// <c>EvaluateAsync</c>, the keyboard and mouse, cookies, the viewport, dialogs, and tabs; routes, the clock, downloads, and video are not
    /// implemented yet. Upstream's <c>bidi()</c>.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(BidiOptions? options = null)
    {
        var resolved = BidiOptionsResolver.ResolveOptions(options);
        var handle = new BidiHandle(resolved);
        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                Version = EngineVersion,
                Platform = Platform,
                Validate = Validate,
                Doctor = info => DoctorAsync(resolved, info),
                Prepare = handle.PrepareAsync,
                Init = handle.InitAsync,
                StartAttempt = handle.StartAttemptAsync,
                SettleAttempt = handle.SettleAttemptAsync,
                EndAttempt = handle.EndAttemptAsync,
                Dispose = handle.DisposeAsync,
                Observe = handle.ObserveAsync,
                Locate = handle.LocateAsync,
                Perform = handle.PerformAsync,
                Actions = BidiHandle.ActionKinds,
                TapModifiers = true,
                PerformAt = handle.PerformAtAsync,
                PointerActions = EngineActionKinds.Pointer,
                ReadStyle = handle.ReadStyleAsync,
                ViewportIntersection = handle.ViewportIntersectionAsync,
                // Both browsers paint the whole page past the viewport, and the masks with it.
                FullPageScreenshots = true,
                Keyboard = new EngineKeyboardSpec { Type = handle.TypeAsync, Press = handle.PressAsync },
                Session = new EngineSessionSpec
                {
                    Open = (url, operation) => handle.NavigateAsync(url, operation),
                    Back = operation => handle.Surface.BackAsync(operation),
                    Resize = (size, operation) =>
                        handle.Surface.ResizeAsync(
                            new E2E.Reports.ViewportSize { Width = size.Width, Height = size.Height },
                            operation
                        ),
                    SwitchTab = handle.SwitchTabAsync,
                    CloseTab = handle.CloseTabAsync,
                    Restart = operation => handle.Surface.RestartAsync(operation),
                    Reset = operation => handle.Surface.ResetAsync(operation),
                },
                Screens = new EngineScreensSpec
                {
                    List = operation => handle.Surface.ListScreensAsync(operation),
                    Activate = (id, operation) => handle.Surface.FocusScreenAsync(id, operation),
                    Close = (id, operation) => handle.Surface.CloseScreenAsync(id, operation),
                    Open = operation => handle.Surface.OpenScreenAsync(operation),
                },
                State = new EngineStateSpec
                {
                    Capture = operation => handle.Surface.GetStorageAsync(operation),
                    Restore = (storage, operation) => handle.Surface.SetStorageAsync(storage, operation),
                },
                Artifacts = new EngineArtifactsSpec { Screenshot = handle.ScreenshotAsync },
                Members = new EngineMembersSpec
                {
                    Context = new Func<EngineFixtureContext, BidiBrowser>(context => new BidiBrowser(
                        handle.Surface,
                        new BidiSteps(() => context, E2EDefaults.ActionTimeout),
                        handle.ResolveUrl
                    )),
                    ContextFactory = BidiContext.Create,
                    Screen = new Func<EngineFixtureContext, BidiScreenMembers>(context => new BidiScreenMembers(
                        handle.Surface,
                        new BidiSteps(() => context, E2EDefaults.ActionTimeout),
                        handle.ResolveUrl
                    )),
                },
                // Each handle opens a user context of its own, so a second engine shares nothing with the first.
                Sibling = () => Create(options),
            }
        );
    }

    /// <summary>
    /// A bidi target opens its app at <c>app.url</c>, over http(s): it has no installed app, sets no permissions, and reads no local file yet.
    /// Upstream's <c>validate</c>. A key an app does not declare is the C# type's: <see cref="EngineAppDeclaration"/> has no unknown key to
    /// refuse.
    /// </summary>
    public static EngineValidateResult? Validate(EngineAppDeclaration app, EngineValidateOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);

        // App fields that describe an installed native app, which a browser target cannot open.
        foreach (
            var key in new[]
            {
                ("bundleId", app.BundleId),
                ("appPath", app.AppPath),
                ("launchArguments", app.LaunchArguments is null ? null : "set"),
            }
        )
        {
            if (key.Item2 is not null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"declares app.{key.Item1}, which describes an installed device app; a bidi() target opens app.url"
                );
            }
        }

        if (app.Permissions is not null || app.AllPermissions)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "declares app.permissions, which a bidi() target cannot set yet"
            );
        }

        if (app.LinkBase is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "declares app.linkBase, which opens links on a device; a bidi() target opens paths against app.url"
            );
        }

        if (app.Url is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "needs app.url: bidi() opens the app at a URL, such as app: { url: 'http://localhost:3000' }"
            );
        }

        if (options.FileApp)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "names a file for app.url, which a bidi() target cannot open yet: serve it over http(s)"
            );
        }

        if (app.BasicAuth is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "declares app.basicAuth, which a bidi() target cannot send yet"
            );
        }

        return null;
    }

    /// <summary>For <c>e2e doctor</c>: whether a run has a browser to start. Upstream's <c>doctor</c>.</summary>
    internal static Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        ResolvedBidiOptions options,
        EngineDoctorInfo info
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        var browser = options.Browser == BrowserName.Chromium ? "chromium" : "firefox";
        if (options.ExecutablePath is not null)
        {
            var executable = Path.GetFullPath(options.ExecutablePath, info.ProjectRoot);
            return Task.FromResult<IReadOnlyList<EngineDoctorCheck>>([
                Executable.IsExecutableFile(executable)
                    ? new EngineDoctorCheck("browser", EngineDoctorStatus.Pass, $"{browser} at {executable}")
                    : new EngineDoctorCheck(
                        "browser",
                        EngineDoctorStatus.Fail,
                        $"bidi({{ executablePath }}) names {executable}, which is not an executable file"
                    ),
            ]);
        }

        var found = BrowserInstall.DescribeBrowser(options.Browser, info.Headed, info.Env);
        return Task.FromResult<IReadOnlyList<EngineDoctorCheck>>([
            new EngineDoctorCheck(
                "browser",
                found.Status switch
                {
                    "pass" => EngineDoctorStatus.Pass,
                    "warn" => EngineDoctorStatus.Warn,
                    "skip" => EngineDoctorStatus.Skip,
                    _ => EngineDoctorStatus.Fail,
                },
                found.Message
            ),
        ]);
    }
}
