// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Engine;

/// <summary>Ported from <c>describe('desktop()')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>.</summary>
public sealed class DesktopTests : SurfaceTestBase
{
    [Fact]
    public void Offers_keys_without_physicalInput_and_the_pointer_only_actions_with_physicalInput_alone()
    {
        var plain = DesktopEngine.Create();
        var physical = DesktopEngine.Create(new DesktopOptions { PhysicalInput = true });
        Assert.DoesNotContain("doubleTap", plain.Actions!);
        Assert.DoesNotContain("hover", plain.Actions!);
        // A key goes into the app's own event queue, which reaches its key window while it stays in the background.
        Assert.Contains("press", plain.Actions!);
        Assert.NotNull(plain.Keyboard);
        Assert.Null(plain.PointerActions);
        Assert.Subset(physical.Actions!.ToHashSet(), new HashSet<string> { "doubleTap", "hover", "press" });
        Assert.Subset(
            physical.PointerActions!.ToHashSet(),
            new HashSet<string> { "tap", "doubleTap", "secondaryTap", "hover" }
        );
        Assert.NotNull(physical.Keyboard);
        Assert.Equal(1, plain.Workers);
        Assert.True(plain.LaunchArgumentValues);
    }

    [Fact]
    public void Refuses_options_it_does_not_take()
    {
        static void Invalid(DesktopOptions options) =>
            Assert.Equal(
                "INVALID_CONFIG",
                Assert.Throws<ConfigurationException>(() => DesktopOptionsResolver.Resolve(options)).Code
            );
        Invalid(new DesktopOptions { SettleMilliseconds = -1 });
        // Upstream's `snapshot: 'all'`: an enum value no member names.
        Invalid(new DesktopOptions { Snapshot = (DesktopSnapshotMode)7 });
        var withoutSettle = DesktopOptionsResolver.Resolve(new DesktopOptions { Settle = false });
        Assert.Equal(
            (0, false, false),
            (withoutSettle.SettleMs, withoutSettle.PhysicalInput, withoutSettle.InteractiveOnly)
        );
        Assert.Equal(24, DesktopOptionsResolver.Resolve(new DesktopOptions()).MaxDepth);
        Assert.Equal(50, DesktopOptionsResolver.Resolve(new DesktopOptions { MaxDepth = 50 }).MaxDepth);
        foreach (var maxDepth in new[] { 0, 51 })
        {
            Invalid(new DesktopOptions { MaxDepth = maxDepth });
        }
    }

    /// <summary>Partial: upstream also passes <c>attach: 'yes'</c>, which a C# <c>bool?</c> cannot hold.</summary>
    [Fact]
    public void Attaches_to_a_running_copy_only_when_desktop_attach_says_so()
    {
        Assert.False(DesktopOptionsResolver.Resolve(new DesktopOptions()).Attach);
        Assert.True(DesktopOptionsResolver.Resolve(new DesktopOptions { Attach = true }).Attach);
    }

    [Fact]
    public async Task Attaches_to_a_running_copy_on_macOS_in_any_session_and_refuses_attach_on_Windows()
    {
        var (surface, _) = await Initialized(
            NewFake(),
            new LaunchOptions { Options = new DesktopOptions { Attach = true } }
        );
        Assert.NotNull(surface);
        var thrown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Initialized(
                NewFake(),
                new LaunchOptions
                {
                    Platform = "windows",
                    Options = new DesktopOptions { Attach = true },
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Matches("attaches on macOS only", thrown.Message);
    }

    [Fact]
    public void Refuses_an_app_it_cannot_launch_and_names_the_app_it_binds_saved_sessions_to()
    {
        var engine = DesktopEngine.Create();
        Func<EngineValidateResult?> Check(EngineAppDeclaration app) =>
            () => engine.ValidateApp!(app, new EngineAppCheckInfo { TargetName = "mac" });
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(Check(new EngineAppDeclaration { Url = "http://localhost:3000" }))
                .Code
        );
        Assert.Equal("INVALID_CONFIG", Assert.Throws<ConfigurationException>(Check(new EngineAppDeclaration())).Code);
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(
                    Check(
                        new EngineAppDeclaration
                        {
                            BundleId = "com.example.app",
                            Permissions = new Dictionary<string, AppPermissionState>
                            {
                                ["camera"] = AppPermissionState.Grant,
                            },
                        }
                    )
                )
                .Code
        );
        Assert.Equal(
            "com.example.app",
            Check(new EngineAppDeclaration { BundleId = "com.example.app" })()?.AppIdentity
        );
        Assert.Contains(
            "app.bundleId must be a non-empty string",
            Assert.Throws<ConfigurationException>(Check(new EngineAppDeclaration { BundleId = "" })).Message,
            StringComparison.Ordinal
        );
        Assert.Equal(
            "INVALID_CONFIG",
            Assert.Throws<ConfigurationException>(Check(new EngineAppDeclaration { AppPath = "build/App.zip" })).Code
        );
        Assert.Equal("build/App.app", Check(new EngineAppDeclaration { AppPath = "build/App.app" })()?.AppIdentity);
        // A config loads on any OS, so a Windows build passes here too; start refuses the other OS's.
        Assert.Equal("build/App.exe", Check(new EngineAppDeclaration { AppPath = "build/App.exe" })()?.AppIdentity);
        // One build by one identity, however its relative path is spelled; a bundle id names the app before any path does.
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
            Assert.Equal("build/App.app", Check(new EngineAppDeclaration { AppPath = spelled })()?.AppIdentity);
        }

        Assert.Equal("build/App.exe", Check(new EngineAppDeclaration { AppPath = @".\build\App.exe" })()?.AppIdentity);
        Assert.Equal(
            "com.example.app",
            Check(new EngineAppDeclaration { BundleId = "com.example.app", AppPath = "./build/App.app" })()?.AppIdentity
        );
    }

    [Theory]
    [InlineData("linux")]
    [InlineData("win32")]
    public async Task Loads_on_the_OS_and_reports_a_target_there_as_unsupported_before_it_starts(string platform)
    {
        var engine = DesktopEngine.Create(null, null, new DesktopHost(false, platform));
        Assert.Equal("macos", engine.Platform);
        var message = $"desktop() is not supported on {platform}: it drives macOS apps only";
        var prepare = await Assert.ThrowsAsync<ConfigurationException>(() =>
            engine.Prepare!(
                new EnginePrepareInfo
                {
                    RunId = "run",
                    TargetName = "mac",
                    Slots = 1,
                    Env = new Dictionary<string, string?>(),
                    Log = _ => { },
                }
            )
        );
        Assert.Equal(("UNSUPPORTED_CAPABILITY", message), (prepare.Code, prepare.Message));
        var init = await Assert.ThrowsAsync<ConfigurationException>(() =>
            engine.Init!(
                new EngineInitInfo
                {
                    RunId = "run",
                    TargetName = "mac",
                    WorkerSlot = 0,
                    Env = new Dictionary<string, string?>(),
                    Log = _ => { },
                }
            )
        );
        Assert.Equal(("UNSUPPORTED_CAPABILITY", message), (init.Code, init.Message));
        var doctor = await engine.Doctor!(
            new EngineDoctorInfo
            {
                TargetName = "mac",
                ProjectRoot = ".",
                App = new EngineAppInfo(),
                Env = new Dictionary<string, string?>(),
                Headed = false,
                Log = _ => { },
            }
        );
        Assert.Equal([new EngineDoctorCheck("platform", EngineDoctorStatus.Fail, message)], doctor);
    }
}
