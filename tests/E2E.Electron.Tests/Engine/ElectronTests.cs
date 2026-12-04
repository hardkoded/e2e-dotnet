// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('electron()')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ElectronTests
{
    private static readonly EngineAppCheckInfo Info = new() { TargetName = "desktop" };

    private static void Validate(ElectronEngine engine, EngineAppDeclaration app) =>
        ((IEngine)engine).ValidateApp(app, Info);

    // Partial: upstream also checks the `electron` fixture capability and that `engine.session.open` is undefined. The port declares fixtures
    // through IEngine<ElectronFixtures>, which its handle adapter does not list, and the adapter gives every handle an `open`; a pinned app is
    // the flag that stands for "no open".
    [Fact]
    public void Declares_the_capabilities_of_a_Chromium_window_driven_over_the_DevTools_protocol_without_the_fixture_capability()
    {
        var engine = new ElectronEngine();
        Assert.Equal("electron", engine.Name);
        Assert.Equal("electron", engine.Platform);
        var handle = EngineHandleAdapter.ToHandle(engine);
        Assert.Subset(
            handle.Capabilities.ToHashSet(),
            new HashSet<string>(["observation", "actions", "location", "pointer", "keyboard", "artifacts"])
        );
        Assert.Contains("setInputFiles", engine.ActionKinds);
        Assert.Contains("setInputFilePayloads", engine.ActionKinds);
        Assert.Contains("setInputFilePayloads", handle.Actions!);
        Assert.Subset(
            handle.Capabilities.ToHashSet(),
            new HashSet<string>(["computed-style", "viewport-intersection"])
        );
        Assert.NotNull(handle.Artifacts?.StartVideo);
        Assert.NotNull(handle.Artifacts?.StopVideo);
        Assert.NotNull(handle.Session?.Back);
        Assert.NotNull(handle.Session?.Restart);
        Assert.True(engine.Capabilities.HasFlag(EngineCapabilities.PinnedApp));
    }

    [Fact]
    public void Needs_app_appPath_unless_a_packaged_app_names_its_own()
    {
        var missing = Assert.Throws<ConfigurationException>(() =>
            Validate(new ElectronEngine(), new EngineAppDeclaration())
        );
        Assert.Matches(@"needs app\.appPath", missing.Message);
        Validate(new ElectronEngine(), new EngineAppDeclaration { AppPath = "." });
        Validate(
            new ElectronEngine(new ElectronOptions { ExecutablePath = "dist/My App" }),
            new EngineAppDeclaration()
        );
    }

    [Fact]
    public void Refuses_app_fields_an_Electron_app_has_no_use_for()
    {
        Assert.Matches(
            "loads its own pages",
            Assert
                .Throws<ConfigurationException>(() =>
                    Validate(
                        new ElectronEngine(),
                        new EngineAppDeclaration { AppPath = ".", Url = "http://localhost:3000" }
                    )
                )
                .Message
        );
        Assert.Matches(
            @"app\.bundleId",
            Assert
                .Throws<ConfigurationException>(() =>
                    Validate(new ElectronEngine(), new EngineAppDeclaration { BundleId = "com.example.app" })
                )
                .Message
        );
        Assert.Matches(
            @"app\.permissions",
            Assert
                .Throws<ConfigurationException>(() =>
                    Validate(
                        new ElectronEngine(),
                        new EngineAppDeclaration
                        {
                            AppPath = ".",
                            Permissions = new Dictionary<string, AppPermissionState>
                            {
                                ["camera"] = AppPermissionState.Grant,
                            },
                        }
                    )
                )
                .Message
        );
        Assert.Matches(
            "--user-data-dir",
            Assert
                .Throws<ConfigurationException>(() =>
                    Validate(
                        new ElectronEngine(),
                        new EngineAppDeclaration { AppPath = ".", LaunchArguments = ["--user-data-dir=/tmp/shared"] }
                    )
                )
                .Message
        );
    }
}
