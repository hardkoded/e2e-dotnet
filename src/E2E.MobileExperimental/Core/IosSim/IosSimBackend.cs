// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.IosSim;

// iOS simulators, driven in process through CoreSimulator. Upstream's `ios_sim/mod.rs`.
//
// Nothing is installed on the simulator and no other process runs: input goes to the port the simulator reads it from,
// the screen is memory this process maps, and the accessibility tree comes from the bridge that Xcode itself uses.

internal sealed class IosSimBackend : IMobileBackend
{
    public DeviceList ListDevices(Call call) =>
        Worker.Apart(call, _ => new DeviceList
        {
            Devices = Simulators.Connect().Devices().Select(device => device.Info()).ToList(),
        });

    public DeviceInfo Boot(string deviceId, Call call) => Worker.Apart(call, budget => Session.Boot(deviceId, budget));

    public OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call) =>
        Session.Open(config.DeviceId, claim, call);

    public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call) =>
        Worker.Apart(call, budget => Probe.Run(deviceId, budget));
}
