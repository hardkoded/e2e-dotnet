// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using static E2E.MobileExperimental.Tests.Core.Android.Apksim.ApksimFakes;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>tests</c> of <c>android/apksim/launch.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class LaunchTests
{
    [FactUnix]
    public void A_launch_takes_whole_extras_and_nothing_else()
    {
        var call = new CoreCall("openApp", TimeSpan.FromSeconds(5), new CancelToken());
        ApksimSession.CheckExtras(["--es", "mode", "--fresh", "--ez", "on", "true"], call);
        string[][] refused =
        [
            ["--fresh"],
            ["--es", "mode"],
            ["--es", "mode", "a", "--instance", "other", "b"],
        ];
        foreach (var words in refused)
        {
            var failure = Assert.Throws<DriverFailureException>(() => ApksimSession.CheckExtras(words, call)).Failure;
            Assert.Equal(DriverErrorCode.UnsupportedCapability, failure.Code);
        }
    }

    [FactUnix]
    public void An_app_is_up_once_its_window_is_drawn_and_its_activity_idles()
    {
        var call = new CoreCall("openApp", TimeSpan.FromSeconds(5), new CancelToken());
        var activities = Encoding.UTF8.GetString(Fixture("comp-dumpsys_activity_activities"));
        Assert.Equal("dev.e2e.examples.compose", ApksimSession.Resumed(activities));
        Assert.True(ApksimSession.IsIdle(activities));
        Assert.False(ApksimSession.IsIdle(activities.Replace("idle=true", "idle=false", StringComparison.Ordinal)));
        var reply = Encoding.UTF8.GetString(Fixture("comp-windows"));
        var windows = reply[(reply.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        bool IsUp(string answer, string package) =>
            ViewTree.Listed(Encoding.UTF8.GetBytes(answer), call).Any(window => window.IsUp(package));
        Assert.True(IsUp(windows, "dev.e2e.examples.compose"));
        Assert.False(IsUp(windows, "dev.e2e.examples"));
        var undrawn = windows.Replace("\"drawsFinished\": 1", "\"drawsFinished\": 0", StringComparison.Ordinal);
        Assert.False(IsUp(undrawn, "dev.e2e.examples.compose"));
    }
}
