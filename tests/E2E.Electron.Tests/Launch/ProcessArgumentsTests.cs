// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Launch;

/// <summary>Ported from <c>describe('processArguments')</c> in upstream's <c>packages/electron/tests/unit/launch.test.ts</c>.</summary>
public sealed class ProcessArgumentsTests
{
    [Fact]
    public void Opens_the_main_processs_inspector_and_the_DevTools_pipe_and_no_port_before_the_callers_arguments()
    {
        string[] drawing =
        [
            "--disable-backgrounding-occluded-windows",
            "--disable-renderer-backgrounding",
            "--disable-background-timer-throttling",
        ];
        Assert.Equal(
            [
                "--inspect=0",
                "--remote-debugging-pipe",
                "--force-color-profile=srgb",
                .. drawing,
                "--disable-features=CalculateNativeWinOcclusion",
                "/app",
            ],
            ElectronProcess.ProcessArguments(["/app"], "win32")
        );
        Assert.Equal(
            [
                "--inspect=0",
                "--remote-debugging-pipe",
                .. drawing,
                "--force-color-profile=display-p3-d65",
                "--disable-features=Other",
            ],
            ElectronProcess.ProcessArguments(
                ["--force-color-profile=display-p3-d65", "--disable-features=Other"],
                "win32"
            )
        );
    }

    [Fact]
    public void Treats_switches_after_dashdash_as_positional_arguments()
    {
        var args = ElectronProcess.ProcessArguments(["/app", "--", "--no-sandbox"], "linux");
        Assert.Contains("--no-sandbox", args.Take(args.IndexOf("--")));
        Assert.Equal(["/app", "--", "--no-sandbox"], args.TakeLast(3));
    }

    [Fact]
    public void Turns_Chromiums_sandbox_off_on_Linux_once()
    {
        Assert.Contains("--no-sandbox", ElectronProcess.ProcessArguments([], "linux"));
        Assert.Single(ElectronProcess.ProcessArguments(["--no-sandbox"], "linux"), argument =>
            argument == "--no-sandbox"
        );
        Assert.DoesNotContain("--no-sandbox", ElectronProcess.ProcessArguments([], "win32"));
    }

    [Fact]
    public void Keeps_macOS_from_asking_to_reopen_the_windows_of_an_app_that_quit_uncleanly_after_the_apps_path_and_arguments()
    {
        Assert.Equal(
            ["/app", "--greeting=hi", "-ApplePersistenceIgnoreState", "YES"],
            ElectronProcess.ProcessArguments(["/app", "--greeting=hi"], "darwin").TakeLast(4)
        );
        Assert.DoesNotContain("-ApplePersistenceIgnoreState", ElectronProcess.ProcessArguments(["/app"], "linux"));
    }
}
