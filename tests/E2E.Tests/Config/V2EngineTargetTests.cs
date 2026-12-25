// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Config;

/// <summary>A target whose engine is set in code with the E2EConfig.WithTarget overload that takes an Engine record, not a handle.</summary>
public sealed class V2EngineTargetTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-v2-engine-config");

    [Fact]
    public void WithTarget_holds_the_engine_record_on_the_target()
    {
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "web",
        };
        var config = E2EConfig.Parse("{}", Root).WithTarget("web", engine);

        Assert.Same(engine, config.Targets.Single(target => target.Name == "web").Engine);
    }

    [Fact]
    public void ResolveTarget_checks_the_engine_validate_and_carries_it()
    {
        var validated = false;
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "identity",
            Name = "fake",
            Version = "1.0.0",
            Platform = "web",
            Validate = (_, _) => validated = true,
        };
        var config = E2EConfig.Parse("{}", Root).WithTarget("web", engine);
        var target = config.Targets.Single(target => target.Name == "web");

        var resolved = ResolvedConfig.ResolveTarget(target, Root);

        Assert.Same(engine, resolved.EngineDefinition);
        Assert.True(validated);
        Assert.Equal("identity", resolved.AppIdentity);
    }

    [Fact]
    public void TargetEngines_Create_refuses_a_target_that_holds_a_v2_engine()
    {
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "web",
        };
        var target = new TargetConfig
        {
            Name = "web",
            Platform = engine.Platform,
            App = new AppConfig(),
            Engine = engine,
        };

        var error = Assert.Throws<ConfigurationException>(() =>
            TargetEngines.Create(target, headless: null, mobile: null)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public void CheckTargetApp_leaves_app_permissions_all_to_the_v2_engine_validate()
    {
        var declared = new List<EngineAppDeclaration>();
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "identity",
            Name = "fake",
            Version = "1.0.0",
            Platform = "ios",
            Validate = (app, _) => declared.Add(app),
        };
        var target = new TargetConfig
        {
            Name = "ios",
            Platform = engine.Platform,
            App = new AppConfig { BundleId = "com.example.app", AllPermissions = true },
            Engine = engine,
        };

        TargetApps.CheckTargetApp(target, engine);

        var app = Assert.Single(declared);
        Assert.True(app.AllPermissions);
        Assert.Null(app.Permissions);
    }

    [Fact]
    public void ResolveTarget_reads_the_engine_secrets_from_the_definition()
    {
        var secret = Secret.Create("token", "token-value");
        var engine = new Engine<object?>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "web",
            Secrets = [secret],
        };
        var config = E2EConfig.Parse("{}", Root).WithTarget("web", engine);
        var target = config.Targets.Single(target => target.Name == "web");

        var resolved = ResolvedConfig.ResolveTarget(target, Root);

        Assert.Equal([secret], resolved.Engine?.Secrets);
    }
}
