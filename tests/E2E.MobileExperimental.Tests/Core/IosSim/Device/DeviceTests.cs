// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.Adb;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreDevice = E2E.MobileExperimental.Core.IosSim.Device;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Device;

/// <summary>Upstream's <c>ios_sim/device.rs</c> tests.</summary>
public sealed class DeviceTests
{
    private const string Automated = "AutomationEnabled";
    private const string Accessible = "ApplicationAccessibilityEnabled";

    private static CoreCall Call(string label, int seconds, CancelToken? token = null) =>
        new(label, TimeSpan.FromSeconds(seconds), token ?? new CancelToken());

    [FactMac]
    public void a_process_that_ends_a_moment_later_is_waited_for_and_one_that_stays_is_not()
    {
        using var app = Process.Start(new ProcessStartInfo("/bin/cat") { RedirectStandardInput = true })!;
        var call = Call("setPermission", 60);
        Assert.False(CoreDevice.EndsWithin(app.Id, CoreDevice.Tick, call));
        var ending = Task.Run(() =>
        {
            app.StandardInput.Close();
            app.WaitForExit();
        });
        Assert.True(CoreDevice.EndsWithin(app.Id, TimeSpan.FromSeconds(30), call));
        Assert.True(ending.Wait(TimeSpan.FromSeconds(30)), "its end");
    }

    [FactMac]
    public void a_call_that_ended_or_another_process_gets_no_signal()
    {
        using var sleeper = Process.Start("/bin/sleep", "60");
        var cancelled = new CancelToken();
        cancelled.Cancel();
        try
        {
            var refused = Fakes.Fails(() => CoreDevice.EndProcess(sleeper.Id, "sleep", Call("openApp", 60, cancelled)));
            var other = CoreDevice.EndProcess(sleeper.Id, "CoreSimulatorBridge", Call("openApp", 60));
            var spared = !sleeper.HasExited;
            var ended = CoreDevice.EndProcess(sleeper.Id, "sleep", Call("openApp", 60));
            Assert.True(sleeper.WaitForExit(TimeSpan.FromSeconds(30)), "it ends");
            Assert.Equal(DriverErrorCode.Cancelled, refused.Code);
            Assert.Equal((false, true, true), (other, spared, ended));
            // Ended by `SIGKILL`.
            Assert.Equal(128 + 9, sleeper.ExitCode);
        }
        finally
        {
            if (!sleeper.HasExited)
            {
                sleeper.Kill();
            }
        }
    }

    [Fact]
    public void accessibility_that_could_not_be_read_is_turned_on_where_it_is_off_by_default()
    {
        static IReadOnlyList<string> On(params bool?[] set) => CoreDevice.AccessibilityToTurnOn(set);
        Assert.Equal([Automated], On()); // the read failed
        Assert.Equal([Automated], On(null, null));
        Assert.Equal([Accessible, Automated], On(false, false));
        Assert.Empty(On(true, true));
    }

    [Fact]
    public void a_setting_is_missing_only_when_the_tool_says_so()
    {
        const string Missing =
            "usr/bin/defaults failed with status 1: defaults[37127:2130783] \n"
            + "The domain/default pair of (kCFPreferencesAnyApplication, AppleKeyboards) does not exist";
        const string MissingOn27 =
            "usr/bin/defaults failed with status 1: Error: Could not find key 'AppleKeyboards' in domain 'kCFPreferencesAnyApplication'.";
        static string? Read(DriverFailure failure) =>
            CoreDevice.SettingRead(() => throw new DriverFailureException(failure));
        foreach (var missing in (string[])[Missing, MissingOn27])
        {
            Assert.Null(Read(DriverFailure.Engine(missing)));
        }

        Assert.Equal("(\n    emoji\n)", CoreDevice.SettingRead(() => "(\n    emoji\n)\n"));
        foreach (
            var failure in (DriverFailure[])
                [
                    DriverFailure.Engine("usr/bin/defaults failed with status 1: "),
                    new(DriverErrorCode.Timeout, "tap ran out of time"),
                ]
        )
        {
            Assert.Equal(failure, Fakes.Fails(() => Read(failure)));
        }
    }

    [Fact]
    public void a_locale_tag_splits_into_a_language_and_a_region()
    {
        static string Region(string tag) => LocaleSetting.FromTag(tag).Region!;
        Assert.Equal("fr_FR", Region("fr-FR"));
        Assert.Equal("zh-Hans_CN", Region("zh-Hans-CN"));
        Assert.Equal("es_419", Region("es-419"));
        // A script is no region.
        Assert.Equal("zh-Hant", Region("zh-Hant"));
        Assert.Equal("ja", Region("ja"));
        foreach (var bad in (string[])["", "fr_FR", "fr-", "\"; rm", "a-b-c-d"])
        {
            Assert.Equal(DriverErrorCode.InvalidArgument, Fakes.Fails(() => LocaleSetting.FromTag(bad)).Code);
        }
    }

    [Fact]
    public void every_keyboard_gets_us_keys_and_none_that_composes_stays()
    {
        static string Us(string list) => CoreDevice.WithUsKeys(CoreDevice.Listed(list));
        const string Set = "(\n    \"de_DE@sw=QWERTZ-German;hw=Automatic\",\n    \"hi_Latn@ml=103\",\n    emoji\n)";
        Assert.Equal("(\"de_DE@sw=QWERTZ-German;hw=US\",\"hi_Latn@ml=103;hw=US\",\"emoji\")", Us(Set));
        Assert.Equal(Us(Set), Us(Us(Set)));
        Assert.Equal("(\"en_US@hw=US\",\"emoji\")", Us("(\"ja_JP-Kana\",\"ko_KR@sw=Korean\",\"th_TH\",emoji,en_US)"));
        // A language with no keyboard of its own.
        Assert.Equal("(\"en_US@hw=US\",\"emoji\")", Us("(emoji)"));
        Assert.Equal(["zh_Hans_CN", "zh_Hans", "zh"], CoreDevice.Broader("zh_Hans_CN"));
    }

    [Fact]
    public void the_previous_locale_is_a_tag_that_can_be_set_again()
    {
        static string? Set(string region) => new LocaleSetting(Region: region).Tag();
        Assert.Equal("en-US", Set("en_US@rg=plzzzz"));
        Assert.Equal("zh-Hans-CN", Set("zh-Hans_CN"));
        Assert.Null(new LocaleSetting().Tag());
    }

    [Fact]
    public void every_permission_but_notifications_has_a_full_service_name()
    {
        Permission[] settable =
        [
            Permission.Camera,
            Permission.Microphone,
            Permission.Photos,
            Permission.Contacts,
            Permission.Calendar,
            Permission.Location,
            Permission.Reminders,
            Permission.Motion,
            Permission.Siri,
            Permission.MediaLibrary,
        ];
        foreach (var permission in settable.Prepend(Permission.All))
        {
            Assert.All(CoreDevice.PrivacyServices(permission), name =>
                Assert.True(
                    name.StartsWith("kTCCService", StringComparison.Ordinal)
                        || name.StartsWith("__CoreLocation", StringComparison.Ordinal),
                    $"{permission}: {name}"
                )
            );
        }

        var all = CoreDevice.PrivacyServices(Permission.All);
        foreach (var permission in settable)
        {
            Assert.All(CoreDevice.PrivacyServices(permission), name =>
                Assert.True(all.Contains(name), $"all leaves out {permission}")
            );
        }

        var refused = Fakes.Fails(() => CoreDevice.PrivacyServices(Permission.Notifications));
        Assert.Equal(DriverErrorCode.UnsupportedCapability, refused.Code);
        Assert.Contains("alert", refused.Hint, StringComparison.Ordinal);
    }

    [Fact]
    public void a_rotation_is_the_event_springboard_reads()
    {
        var message = CoreDevice.RotationMessage(0x1234, Orientation.LandscapeRight);
        Assert.Equal((0x6cu, 0x1234u, 0x7bu), (message[1], message[2], message[5]));
        Assert.Equal((0x2_0032u, 4u, 4u), (message[6], message[18], message[19]));
    }

    [Fact]
    public void a_build_that_no_simulator_runs_is_refused_before_it_is_sent()
    {
        var call = Call("installApp", 5);
        DriverFailure Refused(string path) => Fakes.Fails(() => Build.Open(path, call));
        Assert.Contains("absolute", Refused("App.app").Message, StringComparison.Ordinal);
        Assert.Contains(
            "no build",
            Refused(Path.Combine(Path.GetTempPath(), "nowhere", "App.app")).Message,
            StringComparison.Ordinal
        );
        var directory = Directory.CreateTempSubdirectory("e2e-build-");
        try
        {
            var bundle = directory.CreateSubdirectory("Phone.app");
            File.WriteAllText(
                Path.Combine(bundle.FullName, "Info.plist"),
                "<plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>com.example</string>"
                    + "<key>CFBundleSupportedPlatforms</key><array><string>iPhoneOS</string></array></dict></plist>"
            );
            var failure = Refused(bundle.FullName);
            Assert.Equal(DriverErrorCode.InvalidArgument, failure.Code);
            Assert.Contains("built for iPhoneOS", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [FactMac]
    public void an_archive_that_cannot_be_unpacked_says_why()
    {
        var archive = Path.Combine(Path.GetTempPath(), $"e2e-cut-off-{Guid.NewGuid():N}.ipa");
        File.WriteAllText(archive, "PK, and then nothing");
        try
        {
            var failure = Fakes.Fails(() => Build.Open(archive, Call("installApp", 60)));
            Assert.Equal(DriverErrorCode.InvalidArgument, failure.Code);
            Assert.Contains("could not unpack", failure.Message, StringComparison.Ordinal);
            Assert.Contains("ditto", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(archive);
        }
    }

    [FactUnix]
    public void a_link_in_a_container_is_removed_and_what_it_points_at_stays()
    {
        var root = Directory.CreateTempSubdirectory("e2e-container-");
        try
        {
            var container = root.CreateSubdirectory("container");
            var outside = root.CreateSubdirectory("outside");
            File.WriteAllText(Path.Combine(outside.FullName, "kept"), "");
            var link = Path.Combine(container.FullName, "Library");
            Directory.CreateSymbolicLink(link, outside.FullName);
            Assert.Empty(CoreDevice.Children(link));
            CoreDevice.Remove(link);
            Assert.False(Directory.Exists(link));
            Assert.True(File.Exists(Path.Combine(outside.FullName, "kept")));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
