// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.XUnit.V3;

namespace E2E.MobileExperimental.XUnit.V3;

/// <summary>
/// Base class for a test that drives an iOS simulator, an iPhone or iPad, or an Android emulator or phone through the experimental mobile
/// engine. The app and platform come from <c>targets[0]</c> of <c>e2e.config.json</c>:
/// <c>{ "platform": "ios", "app": { "bundleId": "..." } }</c>. A test launches the pinned app with <c>App.OpenAsync()</c> and manages
/// the device through <see cref="MobileContext"/>. <strong>Experimental</strong>: the engine's API and behavior can change in any release.
/// Upstream's <c>test</c> of <c>@e2e-dev/mobile-experimental</c>; the port's form is this base class.
/// </summary>
public abstract class MobileAppTest : E2ETest
{
    private Engine<MobileResource>? _engine;

    /// <summary>The platform the target drives: <c>ios</c> or <c>android</c>.</summary>
    protected virtual Platform Platform =>
        Target.Platform.ToLowerInvariant() switch
        {
            "ios" => Platform.Ios,
            "android" => Platform.Android,
            var other => throw new InvalidOperationException(
                $"The platform must be ios or android, not {other}. Set targets[0].platform in e2e.config.json."
            ),
        };

    /// <summary>
    /// The device members of the test's context, flat: <c>MobileContext.HomeAsync()</c>. Upstream's <c>MobileContextMembers</c>.
    /// .NET-only: upstream's <c>context</c> narrows to the engine's context type, which a C# base class cannot do through
    /// <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected Device MobileContext => FixtureContext.Members<Device>();

    private E2E.Context FixtureContext =>
        Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.");

    /// <summary>The options of the engine: the platform, the target's app and the other mobile options. Override to change them in code.</summary>
    protected virtual MobileOptions CreateMobileOptions() =>
        new() { Platform = Platform, App = MobileEngine.AppOptionsOf(DeclaredApp(), Platform) };

    /// <summary>The <see cref="MobileEngine"/> over the app the target names, one per run for each set of options.</summary>
    protected override IEngineDefinition? CreateEngineDefinition() =>
        _engine ??= MobileEngine.ForTests(CreateMobileOptions());

    /// <summary>A device is slower than a browser: each action waits for the screen to settle, and the model sees a new snapshot after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);

    private TargetConfig Target =>
        Config.Targets.FirstOrDefault(candidate => string.Equals(candidate.Name, TargetName, StringComparison.Ordinal))
        ?? throw new ConfigurationException(
            "UNKNOWN_TARGET",
            $"unknown target \"{TargetName}\"; the config declares {string.Join(", ", Config.Targets.Select(target => "\"" + target.Name + "\""))}"
        );

    private EngineAppDeclaration DeclaredApp()
    {
        var app = Target.App;
        return new EngineAppDeclaration
        {
            Url = app.Url,
            LinkBase = app.LinkBase,
            BundleId = app.BundleId,
            AppPath = app.AppPath,
            LaunchArguments = app.LaunchArguments,
            LaunchArgumentValues = app
                .LaunchArgumentValues?.Where(pair => pair.Value is not null)
                .ToDictionary<KeyValuePair<string, LaunchArgumentValue?>, string, LaunchArgumentValue>(
                    pair => pair.Key,
                    pair => pair.Value!.Value,
                    StringComparer.Ordinal
                ),
            Permissions = app.Permissions,
            AllPermissions = app.AllPermissions,
        };
    }
}
