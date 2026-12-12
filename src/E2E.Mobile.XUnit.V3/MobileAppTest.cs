// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.XUnit.V3;

namespace E2E.Mobile.XUnit.V3;

/// <summary>
/// Base class for an xUnit v3 test that drives a mobile app. It installs the build on a device once per run and launches the
/// app fresh before each test. The app comes from <c>targets[0]</c> of <c>e2e.config.json</c>:
/// <c>{ "platform": "ios", "app": { "bundleId": "...", "appPath": "..." } }</c>. Override <see cref="AppId"/>,
/// <see cref="AppPath"/>, or <see cref="Platform"/> to set them in code. The tests need a booted simulator or emulator,
/// Node 22.12 or newer for agent-device, and a build of the app.
/// <para>
/// Environment variables pick the device: <c>E2E_MOBILE_PLATFORM</c> (<c>ios</c> or <c>android</c>), <c>E2E_MOBILE_DEVICE</c>,
/// <c>E2E_MOBILE_APP_PATH</c>, and <c>E2E_MOBILE_PROVIDER</c> (<c>local</c>, <c>limrun</c>, or <c>devflow</c>). A hosted run
/// leases one device for all tests and releases it when the process ends.
/// </para>
/// </summary>
public abstract class MobileAppTest : E2ETest
{
    private MobileEngineAdapter? _engine;
    private MobileEngineAdapter? _pending;

    /// <summary>The bundle id on iOS and the package on Android: <c>targets[0].app.bundleId</c>.</summary>
    protected virtual string AppId => MobileAppHost.AppId(Config);

    /// <summary>The build the run installs, relative to the folder of <c>e2e.config.json</c>: <c>E2E_MOBILE_APP_PATH</c>, else <c>targets[0].app.appPath</c>. Null launches an installed app.</summary>
    protected virtual string? AppPath => MobileAppHost.AppPath(Config);

    /// <summary><c>E2E_MOBILE_PLATFORM</c>, else <c>targets[0].platform</c>.</summary>
    protected virtual MobilePlatform Platform => MobileAppHost.Platform(Config);

    /// <summary>True when the run attaches to an app that is already running (<c>E2E_MOBILE_PROVIDER=devflow</c>), which cannot be installed or relaunched.</summary>
    protected static bool AttachesToRunningApp => MobileAppHost.AttachesToRunningApp;

    /// <summary>
    /// The test's context on this engine's target, with the members of the deprecated <c>device</c> fixture flat on it. .NET-only: upstream's <c>context</c>
    /// narrows to the engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected MobileContext MobileContext =>
        (MobileContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>The deprecated <c>device</c> fixture of the test's session. Use <see cref="E2EFixture.Context"/>, which has the same members flat on it.</summary>
    [Obsolete("Use Context, which has the same members flat on it.")]
    protected Device Device =>
        (_engine ?? throw new InvalidOperationException("The engine starts with the test session."))
            .ActiveSessions.Single()
            .Device;

    /// <summary>The options of the engine: the local device, or the provider's hosted device.</summary>
    protected virtual MobileOptions CreateMobileOptions(IDeviceProvider? provider) =>
        MobileAppHost.Options(Config, Platform, AppId, AppPath, MobileAppHost.DeviceName(), provider);

    /// <summary>The hosted device the run leased, or a <see cref="MobileEngineAdapter"/> for the local device.</summary>
    protected override IEngine CreateEngine()
    {
        // The tools of the session may already have built the adapter they bind to; the session runs that same one.
        var engine = _pending ?? NewEngine();
        _pending = null;
        return _engine = engine;
    }

    /// <summary>The agent can open another app, swipe from point to point, and answer a system alert.</summary>
    protected override IReadOnlyDictionary<string, AgentTool>? AgentTools =>
        MobileTools.Create(_pending ??= NewEngine());

    private MobileEngineAdapter NewEngine() =>
        MobileAppHost.Engine ?? new MobileEngineAdapter(CreateMobileOptions(provider: null));

    /// <summary>A device is slower than a browser: each action waits for the screen to settle, and the model sees a new snapshot after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);

    public override async ValueTask InitializeAsync()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        // A test the filters left out must not make the shared engine: the base class skips it, but only after this call.
        RunSelection.SkipIfLeftOut(
            GetType(),
            (
                Xunit.TestContext.Current.Test
                ?? throw new InvalidOperationException("The E2E session starts inside a running xUnit test.")
            )
                .TestCase
                .TestMethodName
        );
        MobileAppHost.ShareEngine(CreateMobileOptions);
        await base.InitializeAsync();
#pragma warning disable CS0618 // The host installs through the device the alias names.
        await MobileAppHost.InstallAndOpenAsync(Device, AppId, AppPath, cancellationToken);
#pragma warning restore CS0618
    }
}
