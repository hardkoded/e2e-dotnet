// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('electron()')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ElectronTests
{
    private static readonly EngineAppCheckInfo s_info = new() { TargetName = "desktop" };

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
            ElectronEngine.Create().ValidateApp!(new EngineAppDeclaration(), s_info)
        );
        Assert.Contains("needs app.appPath", needs.Message, StringComparison.Ordinal);
        var validate = ElectronEngine.Create().ValidateApp!;
        Assert.Equal("app/", validate(new EngineAppDeclaration { AppPath = "./app/" }, s_info)?.AppIdentity);
        var sep = Path.DirectorySeparatorChar;
        Assert.Equal(
            "apps/desktop/main.js",
            validate(new EngineAppDeclaration { AppPath = $"apps{sep}desktop{sep}.{sep}main.js" }, s_info)?.AppIdentity
        );
        Assert.Equal(
            ".",
            validate(new EngineAppDeclaration { AppPath = ".", LaunchArguments = ["--lang=de"] }, s_info)?.AppIdentity
        );
        // A packaged app's executable path is where this machine installed it, not the app: it names no identity.
        Assert.Null(
            ElectronEngine
                .Create(new ElectronOptions { ExecutablePath = "/Applications/My App.app/Contents/MacOS/My App" })
                .ValidateApp!(new EngineAppDeclaration(), s_info)
                ?.AppIdentity
        );
    }

    [Fact]
    public void Refuses_app_fields_an_Electron_app_has_no_use_for()
    {
        void Refused(EngineAppDeclaration app, string message) =>
            Assert.Contains(
                message,
                Assert.Throws<ConfigurationException>(() => ElectronEngine.Create().ValidateApp!(app, s_info)).Message,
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
        Refused(new EngineAppDeclaration { AppPath = "" }, "app.appPath must be a path");
    }
}
