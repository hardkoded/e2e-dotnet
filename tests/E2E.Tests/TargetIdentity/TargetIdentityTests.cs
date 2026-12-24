// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.TargetIdentity;

/// <summary>
/// <c>describe('target identity')</c> of <c>target-identity.test.ts</c>: the identity replay cache and session entries key on, pinned
/// byte for byte. The digests were computed before the app moved from the engine's options to the target's <c>app</c>, so the same app
/// declared the new way must keep every recording it made.
/// </summary>
public sealed class TargetIdentityTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-target-identity");

    /// <summary>An engine standing in for web() or mobile(): its name, version, platform, and app identity reach the key.</summary>
    private static EngineHandle IdentityEngine(string name, string platform, string? appIdentity = null) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = name,
                Version = "1.2.3",
                Platform = platform,
                AppIdentity = (_, _) => appIdentity ?? name,
            }
        );

    private static SessionIdentity IdentityOf(string targetJson, EngineHandle engine)
    {
        var target = E2EConfig.Parse($$"""{ "targets": [{{targetJson}}] }""", Root).Target;
        TargetApps.CheckTargetApp(target, engine);
        var resolved = TargetApps.ResolveTargetApp(
            target.Name,
            target.App,
            appIdentity: TargetApps.ResolveTargetIdentity(target.Name, engine, Root, target.AppIdentity, target.App),
            environment: target.Environment
        );
        return Sessions.TargetIdentity(target.Name, target.Platform, engine, resolved);
    }

    public static TheoryData<string, string, string, string?, string> Targets =>
        new()
        {
            {
                "a staging web app",
                """{ "name": "staging", "platform": "web", "environment": "staging", "app": { "url": "https://staging.shop.dev" } }""",
                "web",
                "https://staging.shop.dev/",
                "899e517e7f0e747facda088c5a45964dc5548314f50680d4095e6f74eb299157"
            },
            {
                "a preview with an explicit identity",
                """{ "name": "preview", "platform": "web", "appIdentity": "shop", "environment": "production", "app": { "url": "https://pr-1.preview.dev" } }""",
                "web",
                "https://pr-1.preview.dev/",
                "564358d83d8dcd7955d6793d5872f8c2f0830ef5ca03ebf343970456e2d59e54"
            },
            {
                "a device app by bundle id, beside its build",
                """{ "name": "ios", "platform": "ios", "appIdentity": "dev.shop.app", "app": { "bundleId": "dev.shop.app", "appPath": "./build/Shop.app" } }""",
                "mobile",
                null,
                "b5bc6a10395c7172343172f0b5ed1fab7dcb73c839c7a7756d339d02f7dafcb0"
            },
            {
                "a device app by its build alone",
                """{ "name": "android", "platform": "android", "app": { "appPath": "./build/shop.apk" } }""",
                "mobile",
                "./build/shop.apk",
                "a7df5f55b4b581f3f8c97ff111f527376a6093f8e24f98badfa8f23faf5d03d8"
            },
            {
                "a device app with an explicit identity and environment",
                """{ "name": "ios2", "platform": "ios", "appIdentity": "shop-ios", "environment": "staging", "app": { "bundleId": "dev.shop.app" } }""",
                "mobile",
                null,
                "3e1a4768138dcfb789a335b5cd12e679c7c0818d71dea9d2a85c996e63b95616"
            },
        };

    [Theory]
    [MemberData(nameof(Targets))]
    public void Keys_a_target_as_it_did_before_the_move(
        string label,
        string targetJson,
        string engineName,
        string? engineIdentity,
        string appIdentity
    )
    {
        Assert.NotEmpty(label);
        var target = E2EConfig.Parse($$"""{ "targets": [{{targetJson}}] }""", Root).Target;

        var identity = IdentityOf(targetJson, IdentityEngine(engineName, target.Platform, engineIdentity));

        Assert.Equal(new SessionIdentity(target.Name, engineName, "1.2.3", target.Platform, appIdentity), identity);
    }

    [Fact]
    public void Keys_an_explicit_identity_alike_whatever_the_engines_default_is_and_the_default_by_its_value()
    {
        const string Preview = """{ "name": "preview", "platform": "web", "appIdentity": "shop" }""";
        Assert.Equal(
            IdentityOf(Preview, IdentityEngine("web", "web", "https://pr-1.preview.dev/")),
            IdentityOf(Preview, IdentityEngine("web", "web", "https://pr-2.preview.dev/"))
        );

        const string Shop = """{ "name": "web", "platform": "web" }""";
        var shop = IdentityOf(Shop, IdentityEngine("web", "web", "https://shop.dev/a/"));
        Assert.NotEqual(shop, IdentityOf(Shop, IdentityEngine("web", "web", "https://shop.dev/b/")));
        Assert.NotEqual(
            shop,
            IdentityOf(
                """{ "name": "web", "platform": "web", "environment": "staging" }""",
                IdentityEngine("web", "web", "https://shop.dev/a/")
            )
        );
    }

    /// <summary>
    /// Partial: the blank <c>appIdentity()</c> rows of upstream's "rejects an engine with a blank platform, no app identity, or a start that is
    /// not a function, naming the engine" (<c>engine.test.ts</c>). A missing one does not compile in C#.
    /// </summary>
    [Theory]
    [InlineData("  ")]
    [InlineData(null)]
    public void Partial_rejects_an_engine_whose_appIdentity_returns_no_non_empty_string(string? identity)
    {
        var engine = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "x",
                Version = "1",
                Platform = "toy",
                AppIdentity = (_, _) => identity!,
            }
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            TargetApps.ResolveTargetIdentity("x", engine, Root, null, new AppConfig())
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("target \"x\" engine \"x\": AppIdentity() must return a non-empty string", error.Message);
    }
}
