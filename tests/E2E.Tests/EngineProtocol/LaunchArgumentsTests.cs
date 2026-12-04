// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Engine.Protocol;
using static E2E.Tests.EngineProtocol.OverLoopback;

namespace E2E.Tests.EngineProtocol;

/// <summary>
/// Upstream's <c>describe('launch arguments')</c> of <c>describe('engine protocol')</c> (<c>packages/e2e/tests/unit/engine-protocol.test.ts</c>).
/// Not ported: <c>refuses a fileApps flag that is not a boolean</c> and <c>refuses a launchArgumentValues flag that is not a boolean</c>, whose flags are typed <c>bool?</c> so a string does not compile.
/// </summary>
public sealed class LaunchArgumentsTests
{
    private static TargetConfig Declared(EngineHandle engine, AppConfig app) =>
        new()
        {
            Name = "phone",
            Platform = "toy",
            App = app,
            EngineHandle = engine,
        };

    [Fact]
    public async Task Hands_an_engine_that_predates_the_object_form_a_list_it_can_spread_and_refuses_an_object_at_config_load()
    {
        var spread = new List<string[]>();
        var legacy = E2E.Engine.EngineManifest.DefineEngine(
            Toy(spec =>
                spec with
                {
                    ValidateApp = (app, _) => spread.Add([.. app.LaunchArguments ?? []]),
                    Prepare = info =>
                    {
                        spread.Add([.. info.App!.LaunchArguments ?? []]);
                        return Task.FromResult<EnginePrepareResult?>(null);
                    },
                }
            )
        );
        var declared = Declared(
            legacy,
            new AppConfig { BundleId = "dev.shop.app", LaunchArguments = ["-AppleLocale", "fr_FR"] }
        );
        var target = ResolvedConfig.ResolveTarget(declared);
        await target.EngineHandle!.Prepare!(
            PrepareInfo("phone") with
            {
                App = TargetApps.EngineAppInfoOf(
                    TargetApps.ResolveTargetApp("phone", declared.App, Directory.GetCurrentDirectory())
                ),
            }
        );
        Assert.Equal(2, spread.Count);
        Assert.All(spread, arguments => Assert.Equal(["-AppleLocale", "fr_FR"], arguments));

        var refused = Assert.Throws<ConfigurationException>(() =>
            ResolvedConfig.ResolveTarget(
                Declared(
                    legacy,
                    new AppConfig
                    {
                        BundleId = "dev.shop.app",
                        LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                        {
                            ["AppleLocale"] = "fr_FR",
                            ["AppleLanguages"] = new[] { "fr" },
                        },
                    }
                )
            )
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Equal(
            "target \"phone\" app.launchArguments is an object, and engine \"toy\" takes only a list of strings: write the arguments as a list, or use an engine version that supports the object syntax",
            refused.Message
        );
        Assert.Equal(2, spread.Count);
    }

    [Fact]
    public async Task Carries_the_object_form_to_an_engine_that_declares_launchArgumentValues()
    {
        var seen = new List<EngineAppDeclaration?>();
        var (local, remote) = Of(
            Toy(spec =>
                spec with
                {
                    LaunchArgumentValues = true,
                    Prepare = info =>
                    {
                        seen.Add(
                            new EngineAppDeclaration
                            {
                                BundleId = info.App!.BundleId,
                                LaunchArguments = info.App.LaunchArguments,
                                LaunchArgumentValues = info.App.LaunchArgumentValues,
                            }
                        );
                        return Task.FromResult<EnginePrepareResult?>(null);
                    },
                }
            ),
            options => options with { ValidateApp = (app, _) => seen.Add(app) }
        );
        Assert.True(ProtocolManifest.DescribeEngine(local).LaunchArgumentValues);
        Assert.True(remote.LaunchArgumentValues);

        async Task PrepareAsync(AppConfig app)
        {
            var declared = new TargetConfig
            {
                Name = "phone",
                Platform = "toy",
                App = app,
                EngineHandle = remote,
            };
            var target = ResolvedConfig.ResolveTarget(declared);
            await target.EngineHandle!.Prepare!(
                PrepareInfo("phone") with
                {
                    App = TargetApps.EngineAppInfoOf(
                        TargetApps.ResolveTargetApp("phone", declared.App, Directory.GetCurrentDirectory())
                    ),
                }
            );
        }

        await PrepareAsync(
            new AppConfig
            {
                BundleId = "dev.shop.app",
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["AppleLocale"] = "fr_FR",
                    ["AppleLanguages"] = new[] { "fr" },
                    ["e2e"] = true,
                    ["retries"] = 3,
                    ["token"] = null,
                },
            }
        );
        Assert.Equal(2, seen.Count);
        Assert.All(
            seen,
            declaration =>
            {
                Assert.Equal("dev.shop.app", declaration!.BundleId);
                Assert.Null(declaration.LaunchArguments);
                Assert.Equal(
                    ["AppleLocale", "AppleLanguages", "e2e", "retries"],
                    declaration.LaunchArgumentValues!.Keys
                );
                Assert.Equal("fr_FR", declaration.LaunchArgumentValues["AppleLocale"].Text);
                Assert.Equal(["fr"], declaration.LaunchArgumentValues["AppleLanguages"].Items);
                Assert.True(declaration.LaunchArgumentValues["e2e"].Flag);
                Assert.Equal(3, declaration.LaunchArgumentValues["retries"].Number);
            }
        );

        seen.Clear();
        await PrepareAsync(new AppConfig { BundleId = "dev.shop.app", LaunchArguments = ["-e2e", "YES"] });
        Assert.Equal(2, seen.Count);
        Assert.All(
            seen,
            declaration =>
            {
                Assert.Equal("dev.shop.app", declaration!.BundleId);
                Assert.Equal(["-e2e", "YES"], declaration.LaunchArguments);
                Assert.Null(declaration.LaunchArgumentValues);
            }
        );
    }

    [Fact]
    public void Carries_fileApps_in_the_manifest_so_a_served_engine_opens_a_file_app_and_one_that_does_not_declare_it_is_refused()
    {
        var (local, remote) = Of(Toy(toy => toy with { FileApps = true }));
        Assert.True(ProtocolManifest.DescribeEngine(local).FileApps);
        Assert.True(remote.FileApps);

        var plain = Of(Toy());

        Assert.Null(ProtocolManifest.DescribeEngine(plain.Local).FileApps);
        Assert.NotEqual(true, plain.Remote.FileApps);
    }

    [Fact]
    public async Task Refuses_a_server_that_does_not_declare_the_fileApps_its_manifest_promised()
    {
        var local = E2E.Engine.EngineManifest.DefineEngine(Toy());
        var remote = ProtocolClient.ConnectEngine(
            new ConnectEngineOptions
            {
                Manifest = ProtocolManifest.DescribeEngine(local) with { FileApps = true },
                Transport = new LoopbackTransport(local),
            }
        );

        var refused = await Assert.ThrowsAsync<EngineException>(() => remote.Init!(InitInfo()));

        Assert.Contains("fileApps is false, declared true", refused.Message, StringComparison.Ordinal);
    }
}
