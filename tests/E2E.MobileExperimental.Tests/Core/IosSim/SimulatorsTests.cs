// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreWorker = E2E.MobileExperimental.Core.IosSim.Worker;

namespace E2E.MobileExperimental.Tests.Core.IosSim;

/// <summary>
/// .NET-only, with no upstream test: the messages to CoreSimulator, its tools, and its blocks are bound by hand here, so they
/// are tried against the Mac's own.
/// </summary>
public sealed class SimulatorsTests
{
    [FactSimulator]
    public void the_simulators_of_this_mac_are_listed_and_answer()
    {
        var call = new CoreCall("doctor", TimeSpan.FromMinutes(5), new CancelToken());
        CoreWorker.Apart(call, _ =>
        {
            var checks = Probe.Run(null, call);
            Assert.All(checks, check =>
                Assert.True(check.Status == DoctorStatus.Pass, $"{check.Name}: {check.Detail}")
            );
            var simulators = Simulators.Connect();
            var device = simulators.Devices().First(found => found.Family() == Family.Phone);
            Assert.Equal(device.Udid(), simulators.Find(device.Udid().ToLowerInvariant()).Udid());
            Assert.True(device.Screen().Size.Width > 0);
            Assert.NotEmpty(device.LinkPrompts());

            device.Boot(call);
            Assert.True(device.IsBooted());
            Assert.NotNull(device.BootId());
            Assert.NotEmpty(device.IoDescriptors());
            Assert.Contains(device.Apps(), app => app.Info.BundleId == "com.apple.mobilesafari");
            Assert.True(device.App("com.apple.mobilesafari").Info.System);
            Assert.Equal(DriverErrorCode.AppNotInstalled, Fakes.Fails(() => device.App("com.example.none")).Code);
            Assert.True(device.Launch("com.apple.mobilesafari", [], new Dictionary<string, string>(), true) > 0);
            Assert.NotNull(device.AppPid("com.apple.mobilesafari", call));
            device.Terminate("com.apple.mobilesafari");
            device.Terminate("com.apple.mobilesafari");
            var locale = device.Locale(call);
            device.SetLocale(LocaleSetting.FromTag("fr-FR"), call);
            Assert.Equal("fr-FR", device.Locale(call).Tag());
            device.SetLocale(locale, call);
            return true;
        });
    }
}

/// <summary>A test that boots a simulator of this Mac and changes it, so it runs only where asked for.</summary>
internal sealed class FactSimulatorAttribute : FactAttribute
{
    public FactSimulatorAttribute()
    {
        if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("E2E_IOS_SIMULATOR_TESTS") != "1")
        {
            Skip = "It boots a simulator: set E2E_IOS_SIMULATOR_TESTS=1 on a Mac.";
        }
    }
}
