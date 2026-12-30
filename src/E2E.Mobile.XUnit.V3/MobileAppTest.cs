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
    private Engine<MobileResource>? _engine;
    private Engine<MobileResource>? _pending;

    /// <summary>The bundle id on iOS and the package on Android: <c>targets[0].app.bundleId</c>.</summary>
    protected virtual string AppId => MobileAppHost.AppId(Config);

    /// <summary>The build the run installs, relative to the folder of <c>e2e.config.json</c>: <c>E2E_MOBILE_APP_PATH</c>, else <c>targets[0].app.appPath</c>. Null launches an installed app.</summary>
    protected virtual string? AppPath => MobileAppHost.AppPath(Config);

    /// <summary><c>E2E_MOBILE_PLATFORM</c>, else <c>targets[0].platform</c>.</summary>
    protected virtual MobilePlatform Platform => MobileAppHost.Platform(Config);

    /// <summary>True when the run attaches to an app that is already running (<c>E2E_MOBILE_PROVIDER=devflow</c>), which cannot be installed or relaunched.</summary>
    protected static bool AttachesToRunningApp => MobileAppHost.AttachesToRunningApp;

    /// <summary>
    /// The device members of the test's context, flat: <c>MobileContext.HomeAsync()</c>. Upstream's <c>MobileContextMembers</c>. .NET-only:
    /// upstream's <c>context</c> narrows to the engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected Device MobileContext => FixtureContext.Members<Device>();

    private E2E.Context FixtureContext =>
        Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.");

    /// <summary>The options of the engine: the local device, or the provider's hosted device.</summary>
    protected virtual MobileOptions CreateMobileOptions(IDeviceProvider? provider) =>
        MobileAppHost.Options(Config, Platform, AppId, AppPath, MobileAppHost.DeviceName(), provider);

    /// <summary>The <see cref="MobileEngine"/> over the hosted device the run leased, or over the local device.</summary>
    protected override IEngineDefinition? CreateEngineDefinition()
    {
        // The tools of the session may already have built the engine they bind to; the session runs that same one.
        var engine = _pending ?? NewEngine();
        _pending = null;
        MobileAppHost.Validate(engine, BaseUrl);
        return _engine = engine;
    }

    /// <summary>Not used: a mobile test runs the v2 engine of <see cref="CreateEngineDefinition"/>, which is what to override.</summary>
    protected sealed override IEngine CreateEngine() =>
        throw new NotSupportedException("A MobileAppTest runs the engine of CreateEngineDefinition; override that.");

    /// <summary>The agent can open another app, swipe from point to point, and answer a system alert.</summary>
    protected override IReadOnlyDictionary<string, AgentTool>? AgentTools =>
        MobileTools.Create(_pending ??= NewEngine());

    private Engine<MobileResource> NewEngine() =>
        MobileAppHost.SharedEngine ?? MobileAppHost.CreateLocalEngine(CreateMobileOptions);

    // The hosted device's engine is the run's: its worker keeps the device from test to test.
    internal override bool RunsWorkerPerTest =>
        _engine is not null && !ReferenceEquals(_engine, MobileAppHost.SharedEngine);

    internal override Task ReleaseUnstartedAttemptAsync() => MobileAppHost.ReleaseUnstartedAttemptAsync(_engine);

    /// <summary>A device is slower than a browser: each action waits for the screen to settle, and the model sees a new snapshot after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);

    public override async ValueTask InitializeAsync()
    {
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        // A test the filters left out must not make the shared engine: the base class titles its report row and skips it.
        var method = (
            Xunit.TestContext.Current.Test
            ?? throw new InvalidOperationException("The E2E session starts inside a running xUnit test.")
        )
            .TestCase
            .TestMethodName;
        if (RunSelection.ReasonFor(GetType(), method, () => DeclaredTarget.Name) is not null)
        {
            await base.InitializeAsync();
            return;
        }

        MobileAppHost.ShareEngine(CreateMobileOptions);
        await base.InitializeAsync();
        await MobileAppHost.InstallAndOpenAsync(FixtureContext, AppId, AppPath, cancellationToken);
    }
}
