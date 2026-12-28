// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Engine;

/// <summary>Ported from <c>describe('desktop()')</c> in upstream's <c>packages/desktop/tests/unit/engine.test.ts</c>.</summary>
public sealed class DesktopTests : EngineTestBase
{
    [Fact]
    public async Task Offers_keys_without_physicalInput_and_the_pointer_only_actions_with_physicalInput_alone()
    {
        var (plainWorker, _, _) = await Started();
        var plain = await Open(plainWorker);
        Assert.DoesNotContain("doubleTap", plain.Actions!.Kinds);
        Assert.DoesNotContain("hover", plain.Actions!.Kinds);
        // A key goes into the app's own event queue, which reaches its key window while it stays in the background.
        Assert.Contains("press", plain.Actions!.Kinds);
        Assert.NotNull(plain.Keyboard);
        Assert.Null(plain.PointerActions);
        Assert.Null(plain.PerformAt);
        await plain.Dispose!(Disposing());
        var (physicalWorker, _, _) = await Started(
            options: new DesktopOptions { Settle = false, PhysicalInput = true }
        );
        var physical = await Open(physicalWorker);
        Assert.Subset(physical.Actions!.Kinds.ToHashSet(), new HashSet<string> { "doubleTap", "hover", "press" });
        Assert.Subset(
            physical.PointerActions!.Kinds.ToHashSet(),
            new HashSet<string> { "tap", "doubleTap", "secondaryTap", "hover" }
        );
        Assert.NotNull(physical.Keyboard);
        await physical.Dispose!(Disposing());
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
    public void Refuses_an_app_it_cannot_launch()
    {
        var engine = DesktopEngine.Create();
        Action Check(EngineAppDeclaration app) => () => engine.Validate!(app, new EngineValidateOptions());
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
        Check(new EngineAppDeclaration { BundleId = "com.example.app" })();
        Assert.Equal(
            "INVALID_CONFIG",
            Assert.Throws<ConfigurationException>(Check(new EngineAppDeclaration { AppPath = "build/App.zip" })).Code
        );
        Check(new EngineAppDeclaration { AppPath = "build/App.app" })();
        // A config loads on any OS, so a Windows build passes here too; start refuses the other OS's.
        Check(new EngineAppDeclaration { AppPath = "build\\App.exe" })();
        Check(new EngineAppDeclaration { AppPath = "build/APP.EXE" })();
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .Throws<ConfigurationException>(Check(new EngineAppDeclaration { AppPath = "build/App.exe.zip" }))
                .Code
        );
    }

    [Fact]
    public void Labels_its_platform_with_the_OS_the_config_loads_on()
    {
        Assert.Equal("macos", DesktopEngine.Create(null, null, new DesktopHost("darwin")).Platform);
        Assert.Equal("windows", DesktopEngine.Create(null, null, new DesktopHost("win32")).Platform);
    }

    /// <summary>Upstream's <c>provision</c> is the port's <c>prepare</c>.</summary>
    [Fact]
    public async Task Limits_the_target_to_one_runtime_reserves_the_desktop_and_checks_the_driver()
    {
        var loads = 0;
        var engine = DesktopEngine.Create(
            new DesktopOptions(),
            () =>
            {
                loads += 1;
                return NewFake();
            },
            new DesktopHost("darwin")
        );
        var prepared = await engine.Prepare!(Preparing(4));
        Assert.Equal(1, prepared.Limit);
        Assert.Equal(["desktop"], prepared.ReservedResources);
        Assert.Single(prepared.Workers!);
        Assert.Equal(1, loads);
    }

    [Theory]
    [InlineData("linux")]
    [InlineData("freebsd")]
    public async Task Loads_on_the_OS_and_reports_a_target_there_as_unsupported_before_it_starts(string platform)
    {
        var engine = DesktopEngine.Create(null, null, new DesktopHost(platform));
        var message = $"desktop() is not supported on {platform}: it drives macOS and Windows apps only";
        var prepare = await Assert.ThrowsAsync<ConfigurationException>(() => engine.Prepare!(Preparing(1)));
        Assert.Equal(("UNSUPPORTED_CAPABILITY", message), (prepare.Code, prepare.Message));
        var start = await Assert.ThrowsAsync<ConfigurationException>(() => engine.Start!(Starting([])));
        Assert.Equal(("UNSUPPORTED_CAPABILITY", message), (start.Code, start.Message));
        var doctor = await engine.Doctor!(
            new EngineDoctorInfo
            {
                TargetName = "mac",
                ProjectRoot = ".",
                App = new EngineAppInfo(),
                Env = new Dictionary<string, string?>(),
                Headed = false,
                OnEvent = _ => { },
            }
        );
        Assert.Equal([new EngineDoctorCheck("platform", EngineDoctorStatus.Fail, message)], doctor);
    }

    [Fact]
    public async Task Refuses_an_open_once_its_dispose_began_so_no_context_drives_the_app_it_quits()
    {
        var (worker, _, _) = await Started();
        var disposing = worker.Dispose(Disposing());
        await Rejects(Open(worker), "INVALID_STATE", "cannot open a context on a disposed desktop runtime");
        await disposing;
    }

    private static EnginePrepareOptions Preparing(int workers) =>
        new()
        {
            RunId = "run",
            TargetName = "mac",
            MaxWorkers = workers,
            OnEvent = _ => { },
        };

    [Fact]
    public void Identifies_an_app_by_its_bundle_id_else_by_its_path_relative_to_the_project()
    {
        var first = Path.GetFullPath("/runner/a/repo");
        var second = Path.GetFullPath("/runner/b/repo");
        var engine = DesktopEngine.Create();
        string Identity(string projectRoot, string? appPath, string? bundleId = null) =>
            engine.AppIdentity(new EngineAppDeclaration { AppPath = appPath, BundleId = bundleId }, projectRoot);

        foreach (var appPath in new[] { "./build/../Example.app", Path.Combine(first, "Example.app") })
        {
            Assert.Equal("Example.app", Identity(first, appPath));
        }

        Assert.Equal("Example.app", Identity(second, Path.Combine(second, "Example.app")));
        Assert.Equal("//buildhost/share/App.exe", Identity(first, "\\\\buildhost\\share\\App.exe"));
        Assert.Equal("/buildhost/share/App.exe", Identity(first, "\\buildhost\\share\\App.exe"));
        Assert.Equal("com.example.app", Identity(first, "Example.app", "com.example.app"));
    }

    /// <summary>.NET-only (no upstream <c>it</c>): a framework builds a test class instance per test, and upstream's config holds one engine.</summary>
    [Fact]
    public async Task Gives_the_test_base_classes_one_engine_per_set_of_options_which_reserves_no_resource()
    {
        var engine = DesktopEngine.ForTests(new DesktopOptions { Settle = false });
        Assert.Same(engine, DesktopEngine.ForTests(new DesktopOptions { Settle = false }));
        Assert.NotSame(engine, DesktopEngine.ForTests(new DesktopOptions { Settle = false, PhysicalInput = true }));
        var scripted = DesktopEngine.WithoutReservation(
            DesktopEngine.Create(null, () => NewFake(), new DesktopHost("darwin"))
        );
        var prepared = await scripted.Prepare!(Preparing(1));
        Assert.Null(prepared.ReservedResources);
        Assert.Equal(1, prepared.Limit);
    }
}
