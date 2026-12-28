// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreControl = E2E.MobileExperimental.Core.Android.Control;

namespace E2E.MobileExperimental.Tests.Core.Control;

/// <summary>Upstream's <c>android/control/tests.rs</c>.</summary>
public sealed class ControlTests
{
    [Fact]
    public void A_permission_covers_what_old_and_new_apps_declare()
    {
        var photos = CoreControl.AndroidPermissions(Permission.Photos)!;
        Assert.Contains("android.permission.READ_MEDIA_IMAGES", photos);
        Assert.Contains("android.permission.READ_EXTERNAL_STORAGE", photos);
        Assert.Equal(
            CoreControl.AndroidPermissions(Permission.Calendar),
            CoreControl.AndroidPermissions(Permission.Reminders)
        );
        Assert.Null(CoreControl.AndroidPermissions(Permission.Siri));
    }

    /// <summary>What Android 16 prints.</summary>
    [Fact]
    public void A_command_that_failed_is_told_from_one_that_worked()
    {
        foreach (
            var complaint in (string[])
                [
                    "Security exception: Permission android.permission.CAMERA requested by dev.app is not a changeable permission type",
                    "\nException occurred while executing 'grant':\njava.lang.IllegalArgumentException: Unknown package: no.such.app",
                    "Unknown command: set-wifi",
                    "Error: Unknown package",
                    "cmd: Can't find service: fingerprint",
                ]
        )
        {
            Assert.True(CoreControl.IsComplaint(complaint), complaint);
        }

        foreach (var fine in (string[])["", "Night mode: yes", "Success", "No errors"])
        {
            Assert.False(CoreControl.IsComplaint(fine), fine);
        }
    }

    [Fact]
    public void The_app_that_opened_is_read_from_what_start_activity_prints()
    {
        const string Opened =
            "Starting: Intent { act=android.intent.action.VIEW dat=https://example.com/... }\nStatus: ok\nLaunchState: COLD\n"
            + "Activity: com.android.chrome/com.google.android.apps.chrome.Main\nTotalTime: 312\nComplete";
        Assert.Equal(("com.android.chrome", null), CoreControl.StartedPackage(Opened));
        Assert.Equal(
            (null, null),
            CoreControl.StartedPackage("Starting: Intent { dat=error://x }\nStatus: ok\nComplete")
        );
        const string Named =
            "Starting: Intent { cmp=dev.app/.ExceptionListActivity }\nStatus: ok\nActivity: dev.app/.ExceptionListActivity\nComplete";
        Assert.Equal(("dev.app", null), CoreControl.StartedPackage(Named));
        const string Refused =
            "Starting: Intent { act=android.intent.action.VIEW }\nError: Activity not started, unable to resolve Intent { act=android.intent.action.VIEW }";
        Assert.Equal(
            (null, "Error: Activity not started, unable to resolve Intent { act=android.intent.action.VIEW }"),
            CoreControl.StartedPackage(Refused)
        );
    }

    [Fact]
    public void A_posture_is_found_by_its_whole_name()
    {
        const string States =
            "Supported states: [\n  DeviceState{identifier=0, name='CLOSED', app_accessible=true},\n  DeviceState{identifier=1, name='HALF_OPENED'},\n  DeviceState{identifier=2, name='OPENED'},\n]";
        string[] names = ["CLOSED", "HALF_OPENED", "OPENED", "DEFAULT"];
        Assert.Equal(["0", "1", "2", null], names.Select(name => CoreControl.DeviceState(States, name)));
    }
}
