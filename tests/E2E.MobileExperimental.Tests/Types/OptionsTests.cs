// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Types;

/// <summary>
/// Upstream's <c>tests/types/options.ts</c>, the compile-time assertions for <c>MobileOptions</c>, <c>MobileAppOpenOptions</c> and the raw
/// driver session. Upstream checks them with the type checker; here the accepted values are compiled and the refused ones are reflection
/// checks of the public API.
/// </summary>
public sealed class OptionsTests
{
    private static readonly MobileAppOptions Settings = new() { BundleId = "Settings" };

    // Never called: it compiles only while every accepted value below is accepted.
    private static async Task Accepted(DeviceSession raw)
    {
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Ios,
            Device = ["iPhone 16"],
        };
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Android,
            Device = ["Pixel_8", "Pixel_9"],
        };
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Ios,
            Settle = 200,
            Transition = 500,
            Snapshot = SnapshotMode.Interactive,
        };
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Ios,
            SkipSettle = true,
        };
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Android,
            Coordinates = AndroidCoordinates.Px,
        };
        _ = new MobileOptions
        {
            App = Settings,
            Platform = Platform.Android,
            Coordinates = AndroidCoordinates.Dp,
        };
        _ = new MobileAppOpenOptions { Restart = true, LaunchArguments = ["-reset", "YES"] };
        _ = new MobileAppOpenOptions
        {
            Restart = true,
            LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
            {
                ["AppleLanguages"] = new[] { "fr" },
                ["AppleLocale"] = "fr_FR",
                ["reset"] = true,
                ["retries"] = 3,
                ["token"] = null,
            },
        };

        var call = new DriverCall(1_000, CancellationToken.None);
        await raw.Driver.SetWifi(true, call);
        IOpenMobileDriver driver = raw.Driver;
        CoordinateUnit unit = driver.Session.Unit;
        Envelope<RawSnapshot> snapshot = await driver.Snapshot(new SnapshotParams { InteractiveOnly = false }, call);
        _ = (unit, snapshot.Ok, snapshot.Value);
    }

    [Fact]
    public void Takes_the_ios_and_android_platforms_the_dp_and_px_units_and_the_full_and_interactive_snapshots()
    {
        Assert.Equal([Platform.Ios, Platform.Android], Enum.GetValues<Platform>());
        Assert.Equal([AndroidCoordinates.Dp, AndroidCoordinates.Px], Enum.GetValues<AndroidCoordinates>());
        Assert.Equal([SnapshotMode.Full, SnapshotMode.Interactive], Enum.GetValues<SnapshotMode>());
        Assert.Equal(typeof(int?), typeof(MobileOptions).GetProperty(nameof(MobileOptions.Settle))!.PropertyType);
        Assert.Equal(typeof(int?), typeof(MobileOptions).GetProperty(nameof(MobileOptions.Transition))!.PropertyType);
    }

    [Fact]
    public void Takes_flat_launch_argument_values_whose_lists_hold_strings_only()
    {
        var conversions = typeof(LaunchArgumentValue)
            .GetMethods()
            .Where(method => method.Name == "op_Implicit")
            .Select(method => method.GetParameters()[0].ParameterType)
            .ToHashSet();
        Assert.Equal(
            [
                typeof(string),
                typeof(bool),
                typeof(int),
                typeof(long),
                typeof(double),
                typeof(string[]),
                typeof(List<string>),
            ],
            conversions
        );
    }

    [Fact]
    public void Refuses_coordinates_on_an_iOS_engine() =>
        Assert.Equal(
            "INVALID_CONFIG",
            Assert
                .ThrowsAny<E2EException>(() =>
                    MobileEngine.Create(
                        new MobileOptions
                        {
                            App = Settings,
                            Platform = Platform.Ios,
                            Coordinates = AndroidCoordinates.Px,
                        }
                    )
                )
                .Code
        );
}
