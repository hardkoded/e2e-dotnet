// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.Doctor.DoctorTests;
using static E2E.Mobile.Tests.EngineAttach.AttachFixture;

namespace E2E.Mobile.Tests.Doctor;

/// <summary>
/// Upstream's <c>describe('with an attached session')</c>, nested in <c>describe('doctor')</c> of <c>doctor.test.ts</c>: <c>e2e doctor</c>
/// for a target that attaches to an open agent-device session.
/// </summary>
public sealed class WithAnAttachedSessionTests : IDisposable
{
    private const string PhoneUdid = "00008030-001A2B3C0E12802E";

    private string? _dir;

    public void Dispose()
    {
        if (_dir is not null)
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static JsonObject SessionOn(
        string name,
        string id,
        string deviceName,
        string platform = "ios",
        string? kind = null
    ) => Open(name, id: id, deviceName: deviceName, platform: platform, kind: kind);

    /// <summary>A doctor harness whose daemon has "mine" open on <paramref name="device"/>, attached through <c>AGENT_DEVICE_SESSION</c>.</summary>
    private static Harness AttachedDoctor(
        Func<MobileOptions, MobileOptions>? configure,
        JsonObject device,
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null
    )
    {
        var h = DoctorHarness(configure, app);
        h.Environment["AGENT_DEVICE_SESSION"] = "mine";
        h.Fake.Respond(DeviceMethods.SessionsList, _ => E2E.Mobile.Tests.EngineAttach.AttachFixture.Listed(device));
        return h;
    }

    [Fact]
    public async Task Names_both_versions_and_keeps_the_daemon_that_holds_AGENT_DEVICE_SESSION_running_when_it_cannot_serve_this_client()
    {
        var starts = 0;
        var h = DoctorHarness(startDaemon: _ =>
        {
            starts++;
            return Task.CompletedTask;
        });
        h.Environment["AGENT_DEVICE_SESSION"] = "mine";
        h.Fake.Respond(DeviceMethods.SessionsList, _ => throw DoctorTests.VersionConflict());
        var checks = await h.Engine.DoctorAsync(Info(h), CancellationToken.None);
        var check = Assert.Single(checks);
        Assert.Equal(("attach-session", EngineDoctorStatus.Fail), (check.Id, check.Status));
        Assert.Contains("AGENT_DEVICE_STATE_DIR", check.Message, StringComparison.Ordinal);
        Assert.Contains($"daemon ({DaemonVersion})", check.Message, StringComparison.Ordinal);
        Assert.Contains($"client used by e2e ({ClientVersion})", check.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(StopCommand, check.Message, StringComparison.Ordinal);
        Assert.Equal(0, starts);
        Assert.Equal(0, DaemonStarts(h));
    }

    [Fact]
    public async Task Checks_the_session_named_by_AGENT_DEVICE_SESSION_runs_agent_devices_doctor_on_its_device_and_never_starts_a_daemon()
    {
        var h = AttachedDoctor(null, SessionOn("mine", SimulatorUdid, "iPhone 17", kind: "simulator"));
        Assert.Equal(
            [
                new EngineDoctorCheck(
                    "attach-session",
                    EngineDoctorStatus.Pass,
                    "agent-device session \"mine\" is open on iPhone 17"
                ),
                new EngineDoctorCheck("agent-device", EngineDoctorStatus.Pass, "agent-device 0.21.35"),
                new EngineDoctorCheck("toolchain", EngineDoctorStatus.Pass, "Apple toolchain: Xcode 27.0."),
                new EngineDoctorCheck("ios-runner-cache", EngineDoctorStatus.Pass, "iOS runner artifact cached."),
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Pass,
                    "\"iPhone 17\": 1 iOS device available; 1 booted."
                ),
            ],
            await h.Engine.DoctorAsync(Info(h), CancellationToken.None)
        );
        var doctor = h.Fake.LastArgs(DeviceMethods.CommandDoctor)!;
        Assert.Equal("ios", doctor["platform"]!.GetValue<string>());
        Assert.Equal(SimulatorUdid, doctor["udid"]!.GetValue<string>());
        Assert.Equal("Settings", doctor["targetApp"]!.GetValue<string>());
        Assert.Equal(["e2e-inventory", "e2e-doctor"], h.ClientSessions);
        Assert.Equal(0, DaemonStarts(h));
    }

    [Fact]
    public async Task Attaches_through_an_open_session_and_checks_as_usual_with_a_daemon_started_when_none_of_that_name_is_open_or_no_daemon_answers()
    {
        var open = DoctorHarness(options => options with { Session = "mine" });
        open.Fake.Respond(DeviceMethods.SessionsList, _ =>
            E2E.Mobile.Tests.EngineAttach.AttachFixture.Listed(SessionOn("mine", SimulatorUdid, "iPhone 17"))
        );
        Assert.Equal(
            new EngineDoctorCheck(
                "attach-session",
                EngineDoctorStatus.Pass,
                "agent-device session \"mine\" is open on iPhone 17"
            ),
            (await open.Engine.DoctorAsync(Info(open), CancellationToken.None))[0]
        );
        Assert.Equal(0, DaemonStarts(open));
        Assert.DoesNotContain("mine", open.Sessions);

        var closed = DoctorHarness(options => options with { Session = "mine" });
        closed.Fake.Respond(DeviceMethods.SessionsList, _ =>
            E2E.Mobile.Tests.EngineAttach.AttachFixture.Listed(SessionOn("other", SimulatorUdid, "iPhone 17"))
        );
        var checks = await closed.Engine.DoctorAsync(Info(closed), CancellationToken.None);
        Assert.DoesNotContain(checks, check => check.Id == "attach-session");
        Assert.True(DaemonStarts(closed) > 0);
        Assert.Equal(["e2e-inventory", "mine"], closed.ClientSessions);

        var offline = DoctorHarness(options => options with { Session = "mine" });
        offline.Fake.Respond(DeviceMethods.SessionsList, _ => throw DaemonNotRunning());
        var offlineChecks = await offline.Engine.DoctorAsync(Info(offline), CancellationToken.None);
        Assert.DoesNotContain(offlineChecks, check => check.Id == "attach-session");
        Assert.True(DaemonStarts(offline) > 0);
    }

    [Fact]
    public async Task Fails_the_check_for_a_session_that_is_not_open_on_another_platform_or_on_another_device_than_E2E_DEVICE()
    {
        var missing = DoctorHarness();
        missing.Environment["AGENT_DEVICE_SESSION"] = "gone";
        missing.Fake.Respond(DeviceMethods.SessionsList, _ => new JsonArray());
        var gone = Assert.Single(await missing.Engine.DoctorAsync(Info(missing), CancellationToken.None));
        Assert.Equal("attach-session", gone.Id);
        Assert.Equal(EngineDoctorStatus.Fail, gone.Status);
        Assert.Contains(
            "agent-device session \"gone\" (AGENT_DEVICE_SESSION) is not open (no ios session is open)",
            gone.Message
        );
        Assert.DoesNotContain("command.doctor", missing.Fake.Methods());
        Assert.Equal(0, DaemonStarts(missing));

        // An unreachable daemon fails the check: AGENT_DEVICE_SESSION never starts one.
        var offline = DoctorHarness();
        offline.Environment["AGENT_DEVICE_SESSION"] = "mine";
        offline.Fake.Respond(DeviceMethods.SessionsList, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "daemon not running")
        );
        var unreachable = (await offline.Engine.DoctorAsync(Info(offline), CancellationToken.None))[0];
        Assert.Equal("attach-session", unreachable.Id);
        Assert.Equal(EngineDoctorStatus.Fail, unreachable.Status);
        Assert.Contains("daemon not running", unreachable.Message);
        Assert.Equal(0, DaemonStarts(offline));

        var android = AttachedDoctor(null, SessionOn("mine", "emulator-5554", "Pixel 9", platform: "android"));
        var wrong = Assert.Single(await android.Engine.DoctorAsync(Info(android), CancellationToken.None));
        Assert.Equal("attach-session", wrong.Id);
        Assert.Equal(EngineDoctorStatus.Fail, wrong.Status);
        Assert.Contains("runs on Pixel 9, an android device, but this ios target drives ios", wrong.Message);

        var pinned = AttachedDoctor(null, SessionOn("mine", SimulatorUdid, "iPhone 17"));
        pinned.Environment["E2E_DEVICE"] = "iPhone 16e";
        var other = (await pinned.Engine.DoctorAsync(Info(pinned), CancellationToken.None))[0];
        Assert.Equal("attach-session", other.Id);
        Assert.Equal(EngineDoctorStatus.Fail, other.Status);
        Assert.Contains("E2E_DEVICE (e2e run --device) names device \"iPhone 16e\"", other.Message);
    }

    [Fact]
    public async Task Checks_a_device_build_against_the_sessions_device_kind_a_phone_takes_it_a_simulator_does_not()
    {
        _dir = Directory.CreateTempSubdirectory("e2e-mobile-doctor-").FullName;
        var appDir = WriteAppBundle(_dir, "Device.app", XmlPlist("com.example.app", "iPhoneOS"));
        static MobileAppDeclaration Build(MobileAppDeclaration _) =>
            new() { AppPath = "Device.app", BundleId = "com.example.app" };

        var phone = AttachedDoctor(null, SessionOn("mine", PhoneUdid, "iPhone", kind: "device"), Build);
        var onPhone = await phone.Engine.DoctorAsync(Info(phone, _dir), CancellationToken.None);
        Assert.Equal(new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, appDir), onPhone[1]);
        var doctor = phone.Fake.LastArgs(DeviceMethods.CommandDoctor)!;
        Assert.Equal("ios", doctor["platform"]!.GetValue<string>());
        Assert.Equal(PhoneUdid, doctor["udid"]!.GetValue<string>());

        // The inventory decides nothing: the session names its device's kind.
        Assert.DoesNotContain("devices.list", phone.Fake.Methods());

        var simulator = AttachedDoctor(null, SessionOn("mine", SimulatorUdid, "iPhone 17", kind: "simulator"), Build);
        var onSimulator = (await simulator.Engine.DoctorAsync(Info(simulator, _dir), CancellationToken.None))[1];
        Assert.Equal("app-path", onSimulator.Id);
        Assert.Equal(EngineDoctorStatus.Fail, onSimulator.Status);
        Assert.Contains("is a device build (iPhoneOS)", onSimulator.Message);

        // A session that does not resolve still checks the build is there, trusting its kind.
        var absent = DoctorHarness(app: Build);
        absent.Environment["AGENT_DEVICE_SESSION"] = "gone";
        absent.Fake.Respond(DeviceMethods.SessionsList, _ => new JsonArray());
        var checks = await absent.Engine.DoctorAsync(Info(absent, _dir), CancellationToken.None);
        Assert.Equal(2, checks.Count);
        Assert.Equal("attach-session", checks[0].Id);
        Assert.Equal(EngineDoctorStatus.Fail, checks[0].Status);
        Assert.Equal(new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, appDir), checks[1]);
    }
}
