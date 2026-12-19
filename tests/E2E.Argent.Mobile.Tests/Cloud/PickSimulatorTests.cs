// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile.Tests.Cloud;

/// <summary>Ports <c>describe('pickSimulator')</c> of <c>packages/argent-cloud/tests/unit/cloud.test.ts</c>.</summary>
public sealed class PickSimulatorTests
{
    private static string Ios(string version) => $"com.apple.CoreSimulator.SimRuntime.iOS-{version}";

    private static Simulator Device(string name, string state, string runtime) =>
        new($"{name}-{runtime}", name, state, runtime);

    private static readonly Simulator[] Available =
    [
        Device("iPad Air 11-inch (M3)", "Booted", Ios("26-5")),
        Device("iPhone SE (3rd generation)", "Shutdown", Ios("26-5")),
        Device("iPhone 17 Pro", "Shutdown", Ios("26-5")),
        Device("iPhone 17 Pro", "Shutdown", Ios("26-10")),
    ];

    [Fact]
    public void TakesABootedIPhoneOverAShutDownOneAndNeverABootedIPad()
    {
        var booted = Available.Append(Device("iPhone 17 Pro (Slimmed)", "Booted", Ios("26-5"))).ToList();

        Assert.Equal("iPhone 17 Pro (Slimmed)", ArgentCloudClient.PickSimulator(booted, null)?.Name);
    }

    [Fact]
    public void ComparesRuntimesNumericallySoIos2610IsNewerThan265()
    {
        Assert.Equal(Ios("26-10"), ArgentCloudClient.PickSimulator(Available, "iPhone 17 Pro")?.Runtime);
    }

    [Fact]
    public void TakesAnIPhoneOfAGeneralRuntimeOverABootedOneOfARuntimeMadeForASingleDevice()
    {
        Simulator[] machine =
        [
            Device("iPhone Duo", "Booted", Ios("27-2-iPhone19-4")),
            Device("iPhone 18 Pro", "Shutdown", Ios("27-2")),
        ];

        Assert.Equal("iPhone 18 Pro", ArgentCloudClient.PickSimulator(machine, null)?.Name);
        Assert.Equal("iPhone Duo", ArgentCloudClient.PickSimulator(machine[..1], null)?.Name);
        Assert.Equal("iPhone Duo", ArgentCloudClient.PickSimulator(machine, "iPhone Duo")?.Name);
    }

    [Fact]
    public void FindsNothingForANameTheMachineDoesNotHave()
    {
        Assert.Null(ArgentCloudClient.PickSimulator(Available, "iPhone 99"));
    }
}
