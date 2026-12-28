// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.IosXctest;

// iPhones and iPads, and simulators on request, driven through a persistent XCTest runner. Upstream's
// `ios_xctest/mod.rs`.
//
// The runner, `IosRunner/`, is a small server inside an XCTest bundle. It carries out one request at a time and decides
// nothing. This namespace builds, signs, starts, and finds it: a simulator's is on loopback, and a phone's is behind
// `usbmuxd` or in CoreDevice's tunnel.

internal sealed class IosXctestBackend : IMobileBackend
{
    private readonly Launcher _launcher = new();

    /// <summary>Phones alone: <c>ios_sim</c> lists the simulators, which this backend drives when a session names it.</summary>
    public DeviceList ListDevices(Call call) =>
        new() { Devices = Devicectl.List(call).Select(phone => phone.Info()).ToList() };

    public DeviceInfo Boot(string deviceId, Call call)
    {
        var phone = Devicectl.Find(deviceId, call);
        if (phone.Obstacle() is { } obstacle)
        {
            throw new DriverFailureException(obstacle);
        }

        // Its first build takes minutes, and the runner outlives this call for the sessions to come.
        _launcher.Open(Place.New(deviceId, new ThisMac(call)), call);
        return phone.Info();
    }

    public OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call)
    {
        var place = Place.New(config.DeviceId, new ThisMac(call));
        var (link, device, greeting) = _launcher.Open(place, call);
        IHost host = place.IsPhone() ? new Devicectl(place.Udid) : new Simctl(place.Udid);
        var session = new Session(link, greeting.Scale, host, restarting => _launcher.Open(place, restarting).Link);
        return new OpenedSession
        {
            Device = device,
            Unit = CoordinateUnit.Pt,
            Scale = greeting.Scale,
            Session = session,
        };
    }

    public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call) => IosXctest.Doctor.Check(deviceId, call);
}
