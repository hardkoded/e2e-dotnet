// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('electron()')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ElectronTests
{
    private static readonly EngineValidateOptions s_info = new();

    [Fact]
    public void Declares_the_capabilities_of_a_Chromium_window_driven_over_the_DevTools_protocol()
    {
        var engine = ElectronEngine.Create();
        Assert.Equal("electron", engine.Name);
        Assert.Equal("electron", engine.Platform);
        foreach (
            var capability in new[]
            {
                "observation",
                "actions",
                "location",
                "pointer",
                "keyboard",
                "artifacts",
                "electron",
            }
        )
        {
            Assert.Contains(capability, engine.Capabilities);
        }

        Assert.Contains("setInputFiles", engine.Actions!);
        Assert.Contains("setInputFilePayloads", engine.Actions!);
        Assert.Contains("computed-style", engine.Capabilities);
        Assert.Contains("viewport-intersection", engine.Capabilities);
        Assert.NotNull(engine.Artifacts?.StartVideo);
        Assert.NotNull(engine.Artifacts?.StopVideo);
        Assert.NotNull(engine.Session?.Back);
        Assert.NotNull(engine.Session?.Restart);
        Assert.Null(engine.Session?.Open);
        // Its windows are screens a call can name; only the app opens one.
        Assert.Contains("screens", engine.Capabilities);
        Assert.NotNull(engine.Screens?.List);
        Assert.NotNull(engine.Screens?.Activate);
        Assert.NotNull(engine.Screens?.Close);
        Assert.Null(engine.Screens?.Open);
        Assert.NotNull(engine.Members?.Screen);
        Assert.Null(engine.Members?.Context);
    }

    [Fact]
    public void Needs_app_appPath_unless_a_packaged_app_names_its_own()
    {
        var needs = Assert.Throws<ConfigurationException>(() =>
            ElectronEngine.Create().Validate!(new EngineAppDeclaration(), s_info)
        );
        Assert.Contains("needs app.appPath", needs.Message, StringComparison.Ordinal);
        Assert.Equal(
            "app/",
            ElectronEngine.Create().Validate!(new EngineAppDeclaration { AppPath = "./app/" }, s_info)?.AppIdentity
        );
        Assert.Equal(
            "apps/desktop/main.js",
            ElectronEngine
                .Create()
                .Validate!(
                    new EngineAppDeclaration
                    {
                        AppPath =
                            $"apps{Path.DirectorySeparatorChar}desktop{Path.DirectorySeparatorChar}.{Path.DirectorySeparatorChar}main.js",
                    },
                    s_info
                )
                ?.AppIdentity
        );
        Assert.Equal(
            ".",
            ElectronEngine.Create().Validate!(new EngineAppDeclaration { AppPath = "." }, s_info)?.AppIdentity
        );
        ElectronEngine
            .Create(new ElectronOptions { ExecutablePath = "dist/My App" })
            .Validate!(new EngineAppDeclaration(), s_info);
    }

    [Fact]
    public void Refuses_app_fields_an_Electron_app_has_no_use_for()
    {
        void Refused(EngineAppDeclaration app, string message) =>
            Assert.Contains(
                message,
                Assert.Throws<ConfigurationException>(() => ElectronEngine.Create().Validate!(app, s_info)).Message,
                StringComparison.Ordinal
            );

        Refused(new EngineAppDeclaration { AppPath = ".", Url = "http://localhost:3000" }, "loads its own pages");
        Refused(
            new EngineAppDeclaration { AppPath = ".", BasicAuth = new EngineBasicAuth("user", "synthetic") },
            "app.basicAuth"
        );
        Refused(new EngineAppDeclaration { BundleId = "com.example.app" }, "app.bundleId");
        Refused(
            new EngineAppDeclaration
            {
                AppPath = ".",
                Permissions = new Dictionary<string, AppPermissionState> { ["camera"] = AppPermissionState.Grant },
            },
            "app.permissions"
        );
        Refused(
            new EngineAppDeclaration { AppPath = ".", LaunchArguments = ["--user-data-dir=/tmp/shared"] },
            "--user-data-dir"
        );
    }

    [Fact]
    public async Task Partial_adds_the_app_members_to_context_flat_its_versions_to_metadata_and_keeps_electron_as_the_deprecated_alias()
    {
        var engine = new ElectronEngineAdapter();
        var session = await engine.StartAsync(
            new EngineStartOptions { ProjectRoot = Directory.GetCurrentDirectory() },
            CancellationToken.None
        );
        await using var _ = session;
        var members = ((IEngine)engine).ContextMembers!;
        var electron = Assert.IsType<Electron>(members(session, new EngineFixtureContext(null!)));
        // The deprecated alias is the same object as the members.
        Assert.Same(electron, ((ElectronSession)session).Electron);
        Assert.NotNull(((IEngine)engine).ContextFactory);
        // Before the app first launched, only an installed binary's version is known, and the Chromium version is not.
        var metadata = new ElectronMetadata(electron.Surface.Info);
        Assert.Null(metadata.Chromium);
        Assert.Equal(["Chromium", "Version"], typeof(ElectronMetadata).GetProperties().Select(p => p.Name).Order());
    }
}
