// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreSimctl = E2E.MobileExperimental.Core.IosXctest.Simctl;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Simctl;

/// <summary>Upstream's <c>ios_xctest/simctl.rs</c> tests.</summary>
public sealed class SimctlTests
{
    private static DriverFailureException Failure(DriverFailure failure) => new(failure);

    [FactUnix]
    public void An_archive_is_the_app_it_installs_and_none_inside_it()
    {
        var root = Directory.CreateTempSubdirectory("e2e-ipa-").FullName;
        try
        {
            foreach (
                var (app, id) in new[]
                {
                    ("Payload/Shop [1].app/Watch/W.app", "dev.shop.watch"),
                    ("Payload/Shop [1].app/AppClips/C.app", "dev.shop.clip"),
                    ("Payload/Shop [1].app", "dev.shop"),
                }
            )
            {
                Directory.CreateDirectory(Path.Combine(root, app));
                File.WriteAllText(
                    Path.Combine(root, app, "Info.plist"),
                    $"<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>{id}</string></dict></plist>"
                );
            }

            using (
                var zip = Process.Start(
                    new ProcessStartInfo("/usr/bin/zip", ["-qr", "shop.ipa", "Payload"]) { WorkingDirectory = root }
                )!
            )
            {
                if (!zip.WaitForExit(TimeSpan.FromMinutes(1)))
                {
                    zip.Kill(entireProcessTree: true);
                    Assert.Fail("zip did not end in time");
                }

                Assert.Equal(0, zip.ExitCode);
            }

            var read = CoreSimctl.Inspect(Path.Combine(root, "shop.ipa"), Fakes.Call("installApp", 60_000));
            Assert.Equal("dev.shop", read.BundleId);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_simulator_is_found_under_its_runtime()
    {
        using var listed = JsonDocument.Parse(
            """
            { "devices": {
              "com.apple.CoreSimulator.SimRuntime.iOS-26-2": [],
              "com.apple.CoreSimulator.SimRuntime.iOS-27-0": [{ "udid": "AA", "name": "iPhone 18 Pro", "state": "Booted", "isAvailable": true }]
            } }
            """
        );
        var found = CoreSimctl.FindIn(listed.RootElement, "aa")!;
        Assert.Equal(("iPhone 18 Pro", "27.0", true), (found.Name, found.OsVersion, found.Booted));
        Assert.Null(CoreSimctl.FindIn(listed.RootElement, "BB"));
    }

    [Fact]
    public void A_permission_that_fails_after_another_was_set_is_delivered()
    {
        static Action<string> Failing(string at, DriverFailure failure) =>
            service =>
            {
                if (service == at)
                {
                    throw Failure(failure);
                }
            };
        var photos = CoreSimctl.Services(Permission.Photos);
        DriverFailure[] failures =
        [
            DriverFailure.Engine("Invalid service"),
            new DriverFailure(DriverErrorCode.Cancelled, "cancelled"),
        ];
        foreach (var failure in failures)
        {
            Assert.True(
                Fakes.Fails(() => CoreSimctl.ChangeEach(photos, false, Failing("photos-add", failure))).Delivered
            );
            Assert.False(Fakes.Fails(() => CoreSimctl.ChangeEach(photos, false, Failing("photos", failure))).Delivered);
        }
    }

    [Fact]
    public void An_app_comes_back_after_a_removal_that_was_cut_short()
    {
        var refused = DriverFailure.Engine("simctl said no");
        var stopped = new DriverFailure(DriverErrorCode.Cancelled, "cancelled").AsDelivered();
        foreach (
            var (removed, comesBack) in new (DriverFailure?, bool)[] { (null, true), (stopped, true), (refused, false) }
        )
        {
            var restored = false;
            DriverFailure? outcome = null;
            try
            {
                CoreSimctl.RemoveAndRestore(
                    () =>
                    {
                        if (removed is not null)
                        {
                            throw Failure(removed);
                        }
                    },
                    () => restored = true
                );
            }
            catch (DriverFailureException failure)
            {
                outcome = failure.Failure;
            }

            Assert.Equal((removed, comesBack), (outcome, restored));
        }

        var lost = Fakes.Fails(() =>
            CoreSimctl.RemoveAndRestore(() => { }, () => throw Failure(DriverFailure.Engine("no space")))
        );
        Assert.True(lost.Delivered);
    }

    [Fact]
    public void All_permissions_do_without_a_camera_that_simctl_does_not_know()
    {
        var asked = new List<string>();
        (DriverErrorCode?, int) Refuse(DriverFailure failure, Permission permission)
        {
            asked.Clear();
            DriverErrorCode? outcome = null;
            try
            {
                CoreSimctl.ChangeEach(CoreSimctl.Services(permission), permission == Permission.All, service =>
                {
                    asked.Add(service);
                    if (service == "camera")
                    {
                        throw Failure(failure);
                    }
                });
            }
            catch (DriverFailureException error)
            {
                outcome = error.Failure.Code;
            }

            return (outcome, asked.Count);
        }

        var refused = DriverFailure.Engine("Invalid service");
        Assert.Equal((null, CoreSimctl.Services(Permission.All).Length), Refuse(refused, Permission.All));
        Assert.Equal((DriverErrorCode.EngineFailure, 1), Refuse(refused, Permission.Camera));
        // simctl did not run to its end.
        Assert.Equal(1, Refuse(refused.AsDelivered(), Permission.All).Item2);
        Assert.Equal(1, Refuse(new DriverFailure(DriverErrorCode.Timeout, "no time"), Permission.All).Item2);
    }
}
