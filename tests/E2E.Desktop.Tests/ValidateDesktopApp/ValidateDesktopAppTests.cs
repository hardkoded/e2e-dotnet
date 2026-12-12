// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop.Tests.ValidateDesktopApp;

/// <summary>Ported from <c>describe('validateDesktopApp')</c> in upstream's <c>packages/desktop/tests/unit/app.test.ts</c>.</summary>
public sealed class ValidateDesktopAppTests
{
    [Fact]
    public void Refuses_object_launch_arguments_on_Windows_at_config_load_and_takes_a_list_there()
    {
        var refused = Assert.Throws<ConfigurationException>(() =>
            DesktopEngine.Validate(
                new EngineAppDeclaration
                {
                    AppPath = "build/App.exe",
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue> { ["e2e"] = true },
                },
                new EngineValidateOptions(),
                "windows"
            )
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("a Windows desktop() target takes a list of command-line arguments", refused.Message);
        Assert.Equal(
            "build/App.exe",
            DesktopEngine
                .Validate(
                    new EngineAppDeclaration { AppPath = "build/App.exe", LaunchArguments = ["--profile", "test"] },
                    new EngineValidateOptions(),
                    "windows"
                )
                ?.AppIdentity
        );
        Assert.Equal(
            "build/App.app",
            DesktopEngine
                .Validate(
                    new EngineAppDeclaration
                    {
                        AppPath = "build/App.app",
                        LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue> { ["e2e"] = true },
                    },
                    new EngineValidateOptions(),
                    "macos"
                )
                ?.AppIdentity
        );
    }

    [Fact]
    public void Names_one_build_by_one_identity_however_its_relative_path_is_spelled()
    {
        static string? Identity(string appPath, string platform = "macos") =>
            DesktopEngine
                .Validate(new EngineAppDeclaration { AppPath = appPath }, new EngineValidateOptions(), platform)
                ?.AppIdentity;
        foreach (
            var spelled in new[]
            {
                "build/App.app",
                "./build/App.app",
                "build/App.app/",
                "build//App.app",
                "./build/./App.app/",
            }
        )
        {
            Assert.Equal("build/App.app", Identity(spelled));
        }

        Assert.Equal("build/App.exe", Identity(".\\build\\App.exe", "windows"));
        Assert.Equal("build/App.exe", Identity("build/App.exe", "windows"));
        // A bundle id names the app before any path does.
        Assert.Equal(
            "com.example.app",
            DesktopEngine
                .Validate(
                    new EngineAppDeclaration { BundleId = "com.example.app", AppPath = "./build/App.app" },
                    new EngineValidateOptions(),
                    "macos"
                )
                ?.AppIdentity
        );
    }
}
