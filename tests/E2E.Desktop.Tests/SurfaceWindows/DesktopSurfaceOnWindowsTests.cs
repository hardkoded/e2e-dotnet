// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Desktop.Tests.SurfaceWindows;

/// <summary>
/// Ported from <c>describe('DesktopSurface on Windows')</c> in upstream's <c>packages/desktop/tests/unit/surface-windows.test.ts</c> (all five
/// <c>it</c>s), from hardkoded/e2e-dotnet#3266. Decision (#3266): <c>E2E.Desktop</c>'s surface carries the Windows paths of upstream's surface
/// (environment cut, key combos, <c>.exe</c> <c>appPath</c> check, doctor without macOS permissions), exercised here on a fake driver as upstream's
/// tests exercise them. #3323 then ported the <c>windows</c> host platform and native driver; <c>E2E.WinApp</c> stays a separate engine.
/// </summary>
public sealed class DesktopSurfaceOnWindowsTests : SurfaceTestBase
{
    private static readonly Dictionary<string, string?> WindowsEnv = new()
    {
        ["SystemRoot"] = "C:\\Windows",
        ["windir"] = "C:\\Windows",
        ["Path"] = "C:\\Windows\\system32",
        ["TEMP"] = "C:\\Temp",
        ["USERPROFILE"] = "C:\\Users\\ada",
        ["HOME"] = "C:\\Users\\ada",
        ["LC_ALL"] = "C",
        ["E2E_PROBE_SECRET"] = "hunter2",
    };

    private static LaunchOptions OnWindows(string? projectRoot = null, DesktopOptions? options = null) =>
        new()
        {
            Platform = "windows",
            Env = WindowsEnv,
            ProjectRoot = projectRoot,
            Options = options,
        };

    [Fact]
    public async Task Refuses_desktop_attach_before_it_touches_anything()
    {
        var fake = NewFake();
        var thrown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Initialized(fake, OnWindows(options: new DesktopOptions { Attach = true }))
        );
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Matches("attaches on macOS only; on Windows the session launches its own copy", thrown.Message);
        Assert.Empty(fake.Calls);
    }

    [Fact]
    public async Task Launches_with_the_targets_arguments_alone_and_only_the_systems_variables_of_the_runs_environment_in_any_case()
    {
        var (_, fake, _) = await Launched(
            launch: new LaunchOptions
            {
                Platform = "windows",
                Env = WindowsEnv,
                Observe = false,
                App = new EngineAppInfo { BundleId = "notepad", LaunchArguments = ["--e2e", "on"] },
            }
        );
        var launch = Last<LaunchRequest>(fake, "launch");
        Assert.NotNull(launch);
        Assert.Equal(["--e2e", "on"], launch.Arguments);
        Assert.Equal(5, launch.Environment.Count);
        Assert.Equal("C:\\Windows", launch.Environment["SystemRoot"]);
        Assert.Equal("C:\\Windows", launch.Environment["windir"]);
        Assert.Equal("C:\\Windows\\system32", launch.Environment["Path"]);
        Assert.Equal("C:\\Temp", launch.Environment["TEMP"]);
        Assert.Equal("C:\\Users\\ada", launch.Environment["USERPROFILE"]);
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(launch));
    }

    [Fact]
    public async Task Presses_ControlOrMeta_as_Control_and_refuses_Alt_F4()
    {
        var (surface, fake, _) = await Launched(launch: new LaunchOptions { Platform = "windows", Env = WindowsEnv });
        await surface.PressKeyAsync("ControlOrMeta+a", Operation());
        Assert.Equal("ctrl+a", Last<PressRequest>(fake, "press")?.Combo);
        var refused = await Assert.ThrowsAsync<EngineException>(() => surface.PressKeyAsync("Alt+F4", Operation()));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }

    [Fact]
    public async Task Launches_an_appPath_exe_by_its_path_and_refuses_a_bundleId_that_is_not_its_name_or_a_app_bundle()
    {
        var directory = Artifacts();
        var exe = Path.Combine(directory, "SignIn.exe");
        File.WriteAllText(exe, "");
        LaunchOptions OnWindowsApp(string appPath, string? bundleId = null) =>
            new()
            {
                Platform = "windows",
                Env = WindowsEnv,
                ProjectRoot = directory,
                App = new EngineAppInfo { AppPath = appPath, BundleId = bundleId },
            };
        var (surface, fake) = await Initialized(launch: OnWindowsApp("SignIn.exe", "signin"));
        await surface.OpenAppAsync(Operation(), restart: true);
        Assert.Equal(LaunchOwnership.RealPath(exe), Last<LaunchRequest>(fake, "launch")?.Path);

        var other = await Assert.ThrowsAsync<EngineException>(() =>
            Initialized(launch: OnWindowsApp("SignIn.exe", "Other.exe"))
        );
        Assert.Matches("is not the executable \"SignIn.exe\"", other.Message);

        var missing = await Assert.ThrowsAsync<EngineException>(() => Initialized(launch: OnWindowsApp("Missing.exe")));
        Assert.Matches("is not a file", missing.Message);

        Directory.CreateDirectory(Path.Combine(directory, "Built.app"));
        var bundle = await Assert.ThrowsAsync<EngineException>(() => Initialized(launch: OnWindowsApp("Built.app")));
        Assert.Matches("runs on macOS only", bundle.Message);

        var windowsExe = await Assert.ThrowsAsync<EngineException>(() =>
            Initialized(
                launch: new LaunchOptions
                {
                    ProjectRoot = directory,
                    App = new EngineAppInfo { AppPath = "SignIn.exe" },
                }
            )
        );
        Assert.Matches(@"is a Windows \.exe", windowsExe.Message);
    }

    [Fact]
    public async Task Checks_no_macOS_permission_in_doctor()
    {
        var fake = NewFake();
        var surface = new DesktopSurface(DesktopOptionsResolver.Resolve(new DesktopOptions()), "windows", () => fake);
        var checks = await surface.DoctorAsync(
            new EngineDoctorInfo
            {
                TargetName = "windows",
                ProjectRoot = Directory.GetCurrentDirectory(),
                App = new EngineAppInfo { BundleId = "notepad" },
                Env = new Dictionary<string, string?>(),
                Headed = false,
                OnEvent = _ => { },
            }
        );
        Assert.Equal(["desktop-driver"], checks.Select(check => check.Id).ToArray());
    }
}
