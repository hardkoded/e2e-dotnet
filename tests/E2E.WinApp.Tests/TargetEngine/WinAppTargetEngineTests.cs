// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.WinApp;
using E2E.WinApp.Tests.Helpers;

namespace E2E.WinApp.Tests.TargetEngine;

/// <summary>.NET-only: upstream's config holds a live engine handle, so it has no code that builds one from a target.</summary>
public sealed class WinAppTargetEngineTests
{
    private static Func<string, string?> Environment(params (string Name, string Value)[] variables) =>
        name => variables.Where(variable => variable.Name == name).Select(variable => variable.Value).FirstOrDefault();

    [Fact]
    public void Builds_the_engine_of_a_windows_target_from_its_app()
    {
        var target = new TargetConfig
        {
            Name = "desk",
            Platform = "windows",
            App = new AppConfig { AppPath = "bin/Desk.exe", BundleId = "Desk" },
        };
        var engine = WinAppTargetEngine.Create(target, Environment());
        Assert.Equal("desk", engine.Options.TargetName);
        Assert.Equal("bin/Desk.exe", engine.Options.App.AppPath);
        Assert.Equal("Desk", engine.Options.App.BundleId);
    }

    [Fact]
    public void Hands_the_targets_launch_arguments_to_the_app()
    {
        var target = new TargetConfig
        {
            Name = "desk",
            Platform = "windows",
            App = new AppConfig { AppPath = "bin/Desk.exe", LaunchArguments = ["--e2e"] },
        };
        Assert.Equal(["--e2e"], WinAppTargetEngine.Create(target, Environment()).Options.App.LaunchArguments);
    }

    [Fact]
    public void The_environment_names_the_executable_over_the_config()
    {
        var target = new TargetConfig
        {
            Name = "desk",
            Platform = "windows",
            App = new AppConfig { BundleId = "Desk" },
        };
        var engine = WinAppTargetEngine.Create(
            target,
            Environment((WinAppTargetEngine.AppPathVariable, "out/Desk.exe"))
        );
        Assert.Equal("out/Desk.exe", engine.Options.App.AppPath);
        Assert.Null(
            WinAppTargetEngine.Create(target, Environment((WinAppTargetEngine.AppPathVariable, ""))).Options.App.AppPath
        );
    }

    [Fact]
    public void Refuses_another_platform_a_url_and_a_target_without_an_app()
    {
        var ios = Assert.Throws<ConfigurationException>(() =>
            WinAppTargetEngine.Create(
                new TargetConfig
                {
                    Name = "t",
                    Platform = "ios",
                    App = new AppConfig { BundleId = "x" },
                },
                Environment()
            )
        );
        Assert.Contains("not windows", ios.Message, StringComparison.Ordinal);
        var url = Assert.Throws<ConfigurationException>(() =>
            WinAppTargetEngine.Create(
                new TargetConfig
                {
                    Name = "t",
                    Platform = "windows",
                    App = new AppConfig { Url = "https://x.test", BundleId = "x" },
                },
                Environment()
            )
        );
        Assert.Contains("app.url", url.Message, StringComparison.Ordinal);
        var none = Assert.Throws<ConfigurationException>(() =>
            WinAppTargetEngine.Create(
                new TargetConfig
                {
                    Name = "t",
                    Platform = "windows",
                    App = new AppConfig(),
                },
                Environment()
            )
        );
        Assert.Equal("INVALID_CONFIG", none.Code);
        Assert.Contains("needs app.appPath or app.bundleId", none.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_environment_executable_reaches_the_session_the_worker_opens()
    {
        var target = new TargetConfig
        {
            Name = "desk",
            Platform = "windows",
            App = new AppConfig { AppPath = "bin/Desk.exe", BundleId = "Desk" },
        };
        var built = WinAppTargetEngine.Create(target, Environment(("E2E_WINAPP_APP_PATH", "out/Desk.exe")));
        var driver = new FakeWindowDriver();
        // The runner hands the worker the app the config declares; the environment's build still wins, as it does for the CLI and the fixtures.
        var worker = await WinAppEngine
            .Create(new WinAppEngineAdapter(built.Options, () => driver))
            .Start!(
                new EngineStartOptions<WinAppWorkerData>
                {
                    ProjectRoot = Harness.Root,
                    OnNotice = _ => { },
                    App = new EngineAppInfo { AppPath = "bin/Desk.exe", BundleId = "Desk" },
                }
            );
        var handle = await worker.Open(new EngineOpenOptions { AttemptId = "a1" });
        try
        {
            var session = ((Window)handle.Extend!(null!, null!).Context!).Session;
            Assert.Equal(Path.GetFullPath("out/Desk.exe", Harness.Root), session.AppPath);
        }
        finally
        {
            try
            {
                await handle.Dispose!(new EngineDisposeOptions());
            }
            finally
            {
                await worker.Dispose(new EngineDisposeOptions());
            }
        }
    }
}
