// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreCommand = E2E.MobileExperimental.Core.IosXctest.Command;
using CoreTool = E2E.MobileExperimental.Core.IosXctest.Tool;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Tool;

/// <summary>Upstream's <c>ios_xctest/tool.rs</c> tests.</summary>
public sealed class ToolTests
{
    [Fact]
    public void A_failed_install_is_delivered_once_the_old_app_is_gone()
    {
        static void Failed() => throw new DriverFailureException(DriverFailure.Engine("no space").AsRetryable());
        var gone = Fakes.Fails(() => CoreTool.Reinstall(() => true, Failed));
        Assert.Equal((true, false), (gone.Delivered, gone.Retryable));
        // There was no app to remove.
        Assert.False(Fakes.Fails(() => CoreTool.Reinstall(() => false, Failed)).Delivered);
        Assert.Throws<DriverFailureException>(() =>
            CoreTool.Reinstall(
                () => throw new DriverFailureException(DriverFailure.Engine("busy")),
                () => Assert.Fail("nothing was removed")
            )
        );
    }

    [FactUnix]
    public void A_tool_that_outlives_the_call_is_ended_with_its_children()
    {
        var call = Fakes.Call("openApp", 200);
        var marker = Path.Combine(Path.GetTempPath(), $"e2e-tool-{Environment.ProcessId}");
        const string Script = "(sleep 1; touch \"$1\") & wait";
        var failure = Fakes.Fails(() =>
            CoreTool.Act(new CoreCommand("/bin/sh").Args("-c", Script, "sh", marker), call)
        );
        Assert.Equal((DriverErrorCode.Timeout, true), (failure.Code, failure.Delivered));
        Thread.Sleep(1200);
        Assert.False(File.Exists(marker));
    }

    [FactUnix]
    public void A_tool_that_ended_is_not_waited_for_while_its_child_holds_the_output()
    {
        var started = Stopwatch.StartNew();
        var call = Fakes.Call("openApp", 20_000);
        // The second one also leaves the tool's process group, so ending that does not reach it.
        foreach (var child in (string[])["sleep 30 &", "perl -MPOSIX -e 'POSIX::setsid(); sleep 30' &"])
        {
            var output = CoreTool.Run(new CoreCommand("/bin/sh").Args("-c", $"echo done; {child}"), call);
            Assert.Equal((true, "done"), (output.Ok, output.Text()));
        }

        var brief = Fakes.Call("openApp", 200);
        var failure = Fakes.Fails(() => CoreTool.Run(new CoreCommand("/bin/sh").Args("-c", "sleep 30 &"), brief));
        Assert.Equal(DriverErrorCode.Timeout, failure.Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(15));
    }
}
