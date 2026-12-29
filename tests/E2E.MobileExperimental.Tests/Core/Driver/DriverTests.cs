// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.Driver;

/// <summary>Upstream's <c>driver/tests.rs</c>.</summary>
public sealed class DriverTests : IDisposable
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    private const string Sim = "8A1B2C3D-0000-4000-8000-00000000000F";
    private const string Avd = "Pixel_9";
    private const string Emulator = "emulator-5554";

    /// <summary>An emulator whose console does not answer.</summary>
    private const string Mute = "emulator-5584";

    private readonly List<Rig> _rigs = [];
    private readonly Rig _rig;

    public DriverTests()
    {
        _rig = NewRig();
    }

    [SlopwatchSuppress("SW003", "A claim a test still holds keeps its directory on Windows, as upstream leaves it")]
    public void Dispose()
    {
        foreach (var rig in _rigs)
        {
            // As upstream, a directory that cannot be removed is left behind: Windows keeps the file of a claim that a test
            // still holds.
            try
            {
                Directory.Delete(rig.Claims, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public async Task Operations_on_a_session_run_one_at_a_time()
    {
        var id = _rig.Open(Sim);
        var held = _rig.Hold(id);
        var writer = Spawn(() =>
        {
            using var ticket = _rig.Manager.Begin("writeClipboard", id, null, Long);
            _rig.Act(id, ticket, (session, call) => session.WriteClipboard("second", call));
        });
        using var quick = _rig.Manager.Begin("tap", id, null, TimeSpan.FromMilliseconds(30));
        var failure = Fails(() => _rig.Act(id, quick, (_, _) => { }));
        Assert.Equal((DriverErrorCode.Timeout, false), (failure.Code, failure.Delivered));
        Assert.Equal("tap ran out of time waiting for snapshot to finish", failure.Message);
        // The write waits for its turn.
        Assert.Empty(_rig.Journal.Read());
        await held.ReleaseAsync();
        await writer;
        Assert.Equal(["second"], _rig.Journal.Read());
    }

    [Fact]
    public async Task A_cancel_reaches_a_running_call_a_waiting_one_and_one_that_has_not_started()
    {
        var id = _rig.Open(Sim);
        var held = _rig.Hold(id);
        var ticket = _rig.Manager.Begin("tap", id, "waiting", Long);
        var waiting = Spawn(() =>
        {
            using (ticket)
            {
                _rig.Act(id, ticket, (_, _) => { });
            }
        });
        Assert.True(_rig.Manager.Cancel(id, "waiting"));
        Assert.Equal(DriverErrorCode.Cancelled, await CodeOf(waiting));
        Assert.True(_rig.Manager.Cancel(id, "held"));
        Assert.Equal(DriverErrorCode.Cancelled, await CodeOf(held.Operation));

        var early = _rig.Manager.Begin("tap", id, "early", Long);
        Assert.True(_rig.Manager.Cancel(id, "early"));
        Assert.Equal(
            DriverErrorCode.Cancelled,
            Code(() => _rig.Act(id, early, (_, _) => Assert.Fail("it must not run")))
        );
        early.Dispose();
        Assert.False(_rig.Manager.Cancel(id, "early"), "a finished call is not live");
        // The session is still good.
        Assert.Equal(7, _rig.Manager.Run(id, _rig.Ticket(id), (_, _) => 7));
    }

    [Fact]
    public void A_request_id_names_one_live_call_of_its_session()
    {
        var first = _rig.Manager.Begin("tap", "a", "1", Long);
        Assert.Equal(DriverErrorCode.InvalidArgument, Code(() => _rig.Manager.Begin("tap", "a", "1", Long)));
        using var other = _rig.Manager.Begin("tap", "b", "1", Long);
        Assert.True(_rig.Manager.Cancel("b", "1"));
        Assert.True(other.Call.Token.IsCancelled);
        Assert.False(first.Call.Token.IsCancelled);
        first.Dispose();
        _rig.Manager.Begin("tap", "a", "1", Long).Dispose();
    }

    [Fact]
    public void Two_adb_servers_can_each_have_a_device_of_one_name()
    {
        // Each is named in full, since the environment may name a server of its own.
        bool Open(string host, ushort port)
        {
            var config = Config(Emulator) with { Platform = Platform.Android, AdbHost = host, AdbPort = port };
            return Record.Exception(() => _rig.Manager.OpenSession(config, _rig.Ticket(null))) is null;
        }

        Assert.Equal(
            [true, true, true, true],
            [Open("127.0.0.1", 5037), Open("sandbox-1", 5037), Open("sandbox-2", 5037), Open("127.0.0.1", 5038)]
        );
        Assert.False(Open("localhost", 5037), "the usual server, by its other name");
    }

    [Fact]
    public void A_doctor_whose_call_was_cancelled_reports_nothing()
    {
        _rig.Manager.Doctor(Platform.Ios, Sim, _rig.Ticket(null));
        Assert.Equal(
            DriverErrorCode.Cancelled,
            Code(() => _rig.Manager.Doctor(Platform.Ios, "slow", _rig.Ticket(null)))
        );
    }

    /// <summary>As every child does between its fork and the program it runs.</summary>
    [Fact]
    public void A_device_is_free_although_a_copy_of_its_file_is_still_open()
    {
        var claim = _rig.Manager.TakeClaim(Config(Sim));
        // A second descriptor of the same open file, which holds the lock too until it is given up.
        var copy = OperatingSystem.IsWindows() ? -1 : Dup((int)claim.File.Stream.SafeFileHandle.DangerousGetHandle());
        try
        {
            Fails(() => _rig.Manager.TakeClaim(Config(Sim)));
            claim.Dispose();
            _rig.Manager.TakeClaim(Config(Sim)).Dispose();
        }
        finally
        {
            if (copy >= 0)
            {
                _ = Close(copy);
            }
        }
    }

    [Fact]
    public void A_device_has_one_session_until_that_one_closes()
    {
        var id = _rig.Open(Sim);
        var refused = Fails(() => _rig.Open(Sim));
        Assert.Equal((DriverErrorCode.DeviceBusy, true), (refused.Code, refused.Retryable));
        var elsewhere = _rig.OtherProcess();
        using var ticket = elsewhere.Begin("openSession", null, null, Long);
        Fails(() => elsewhere.OpenSession(Config(Sim), ticket));
        _rig.Manager.CloseSession(id, _rig.Ticket(id));
        Assert.Equal(["close", "drop"], _rig.Journal.Read());
        elsewhere.OpenSession(Config(Sim), ticket);
    }

    [Fact]
    public void A_reserved_device_stays_with_its_run_between_the_sessions_of_its_workers()
    {
        var (run, worker, other) = (_rig.OtherProcess(), _rig.Manager, _rig.OtherProcess());
        var main = new Owner();
        DriverErrorCode? Reserve(SessionManager manager, string id) =>
            Refusal(() => manager.ReserveDevice(Platform.Ios, id, null, Owned(null, main)));
        Assert.Null(Reserve(run, Sim));
        for (var round = 0; round < 2; round++)
        {
            var session = _rig.Open(Sim);
            worker.CloseSession(session, _rig.Ticket(session));
#pragma warning disable CA1308 // No matter the case of the UDID.
            Assert.Equal(DriverErrorCode.DeviceBusy, Reserve(other, Sim.ToLowerInvariant()));
#pragma warning restore CA1308
        }

        // The run ends while a worker of it does not.
        var orphan = _rig.Open(Sim);
        run.ReleaseDevice(Platform.Ios, Sim, main);
        Assert.Equal(DriverErrorCode.DeviceBusy, Reserve(other, Sim));
        worker.CloseSession(orphan, _rig.Ticket(orphan));
        Assert.Null(Reserve(other, Sim));
        other.Retire(main);
        // A caller that ended reserves nothing.
        Assert.Equal(DriverErrorCode.Cancelled, Reserve(run, Sim));
        run.ReserveDevice(Platform.Ios, Sim, null, _rig.Ticket(null));
    }

    [Fact]
    public void An_emulator_that_a_run_still_boots_is_no_other_runs_to_reserve()
    {
        var (run, other) = (_rig.OtherProcess(), _rig.OtherProcess());
        var (main, thread) = (new Owner(), new Owner());
        DriverErrorCode? Reserve(SessionManager manager, string id, string? from, Owner owner) =>
            Refusal(() => manager.ReserveDevice(Platform.Android, id, from, Owned(null, owner)));
        const DriverErrorCode busy = DriverErrorCode.DeviceBusy;
        Assert.Null(Reserve(run, Avd, null, main));
        Assert.Equal(busy, Reserve(other, Emulator, null, main));
        // Nor another thread's of its own process, or a second pool's on its own thread.
        Assert.Equal(busy, Reserve(run, Emulator, Avd, thread));
        Assert.Equal(busy, Reserve(run, Emulator, null, main));
        run.ReleaseDevice(Platform.Android, Avd, thread);
        // Another owner cannot let go of it.
        Assert.Equal(busy, Reserve(other, Avd, null, main));
        Assert.Null(Reserve(run, Emulator, Avd, main));
        Assert.Equal(busy, Reserve(other, Emulator, null, main));
        // An AVD can run more than once.
        Assert.Null(Reserve(other, "emulator-5556", null, main));
    }

    [Fact]
    public void An_emulator_that_does_not_tell_its_virtual_device_waits_for_every_boot_of_another_run()
    {
        var (run, other) = (_rig.OtherProcess(), _rig.OtherProcess());
        var main = new Owner();
        DriverErrorCode? Reserve(SessionManager manager, string id, string? from) =>
            Refusal(() => manager.ReserveDevice(Platform.Android, id, from, Owned(null, main)));
        Assert.Null(Reserve(run, Avd, null));
        Assert.Null(Reserve(other, "Tablet", null));
        Assert.Equal(DriverErrorCode.DeviceBusy, Reserve(_rig.OtherProcess(), Mute, null));
        // The run that booted it knows what it is.
        Assert.Null(Reserve(run, Mute, Avd));
        run.ReleaseDevice(Platform.Android, Mute, main);
        other.ReleaseDevice(Platform.Android, "Tablet", main);
        // Nothing boots any more.
        Assert.Null(Reserve(other, Mute, null));
    }

    [Fact]
    public void A_hold_lost_during_a_reservation_stays_with_whoever_took_it()
    {
        (Action<SessionManager, Owner> Lose, DriverErrorCode Refused)[] ways =
        [
            ((manager, main) => manager.Retire(main), DriverErrorCode.Cancelled),
            ((manager, main) => manager.ReleaseDevice(Platform.Android, Avd, main), DriverErrorCode.DeviceBusy),
        ];
        foreach (var (lose, refusal) in ways)
        {
            var rig = NewRig();
            var (main, thread) = (new Owner(), new Owner());
            void Reserve(SessionManager manager, string id, string? from, Owner owner) =>
                manager.ReserveDevice(Platform.Android, id, from, rig.Ticket(null).OwnedBy(owner));
            Reserve(rig.Manager, Avd, null, main);
            var ticket = rig.Ticket(null).OwnedBy(thread);
            rig.Journal.Meanwhile = () =>
            {
                lose(rig.Manager, main);
                rig.Manager.ReserveDevice(Platform.Android, Avd, null, ticket);
            };
            Assert.Equal(refusal, Code(() => Reserve(rig.Manager, Emulator, Avd, main)));
            // Its new owner lost it.
            Assert.Equal(DriverErrorCode.DeviceBusy, Code(() => Reserve(rig.OtherProcess(), Avd, null, thread)));
            Reserve(rig.Manager, Emulator, Avd, thread);
        }
    }

    [Fact]
    public void A_reservation_that_was_cancelled_holds_nothing()
    {
        var ticket = _rig.Ticket(null);
        ticket.Call.Token.Cancel();
        Assert.Equal(
            DriverErrorCode.Cancelled,
            Code(() => _rig.Manager.ReserveDevice(Platform.Ios, Sim, null, ticket))
        );
        _rig.OtherProcess().ReserveDevice(Platform.Ios, Sim, null, _rig.Ticket(null));
    }

    [Fact]
    public async Task An_open_waits_for_the_session_before_it_to_let_go()
    {
        var claim = _rig.Manager.TakeClaim(Config(Sim));
        _rig.Manager.Handoff = Long;
        var opened = Task.Run(() => _rig.Open(Sim));
        // It answers only once the device is free.
        await Assert.ThrowsAsync<TimeoutException>(() => opened.WaitAsync(TimeSpan.FromMilliseconds(100)));
        claim.Dispose();
        Assert.NotEmpty(await opened.WaitAsync(Long));
    }

    [Fact]
    public void Devices_whose_ids_differ_never_share_a_claim()
    {
        string[] ids = ["apksim:demo", "apksim:Demo", "apksim_demo", "10.0.0.5:5555", "10.0.0.5_5555"];
        var names = ids.Select(id => SessionManager.ClaimName(id, Platform.Android, (Server?)null)).ToList();
        // File names on a Mac and on Windows ignore case.
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Closing_cancels_what_still_runs_and_ends_the_session()
    {
        var id = _rig.Open(Sim);
        var held = _rig.Hold(id);
        _rig.Manager.CloseSession(id, _rig.Ticket(id));
        Assert.Equal(DriverErrorCode.Cancelled, await CodeOf(held.Operation));
        Assert.Equal(["close", "drop"], _rig.Journal.Read());
        Assert.Equal(DriverErrorCode.InvalidArgument, Code(() => _rig.Act(id, _rig.Ticket(id), (_, _) => { })));
        Assert.NotEqual(id, _rig.Open(Sim));
    }

    [Theory]
    // Its time runs out, or it is cancelled while it waits.
    [InlineData(20, "Timeout")]
    [InlineData(60_000, "Cancelled")]
    public async Task A_close_that_gives_up_waiting_still_frees_the_device(int timeoutMs, string codeThen)
    {
        var code = Enum.Parse<DriverErrorCode>(codeThen);
        var id = _rig.Open(Sim);
        using var running = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var stuck = Spawn(() =>
        {
            using var ticket = _rig.Manager.Begin("snapshot", id, null, Long);
            _rig.Act(id, ticket, (_, _) =>
            {
                running.Set();
                Assert.True(release.Wait(Long));
            });
        });
        Assert.True(running.Wait(Long));
        var closeTicket = _rig.Manager.Begin("closeSession", id, "close", TimeSpan.FromMilliseconds(timeoutMs));
        var started = CoreCall.Now;
        var closing = Spawn(() =>
        {
            using (closeTicket)
            {
                _rig.Manager.CloseSession(id, closeTicket);
            }
        });
        if (code == DriverErrorCode.Cancelled)
        {
            Assert.True(SpinWait.SpinUntil(() => _rig.Manager.CloseWaits(id), Long));
            Assert.True(_rig.Manager.Cancel(id, "close"));
        }

        Assert.Equal(code, await CodeOf(closing));
        // It did not wait for its deadline.
        Assert.True(CoreCall.Now - started < Long / 2);
        // The operation still has the device.
        Fails(() => _rig.Open(Sim));
        release.Set();
        await stuck;
        Assert.Equal(["drop"], _rig.Journal.Read());
        _rig.Open(Sim);
    }

    [Fact]
    public void A_crash_ends_the_session_and_is_never_sent_again()
    {
        var id = _rig.Open(Sim);
        var failure = Fails(() =>
            _rig.Act(id, _rig.Ticket(id), (_, _) => throw new InvalidOperationException("index out of range"))
        );
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
        Assert.Equal("call: the driver crashed: index out of range", failure.Message);
        Assert.Equal(["drop"], _rig.Journal.Read());
        Assert.Equal(DriverErrorCode.EngineFailure, Code(() => _rig.Act(id, _rig.Ticket(id), (_, _) => { })));
        // The device is free before the crashed session is closed.
        _rig.Open(Sim);
        _rig.Manager.CloseSession(id, _rig.Ticket(id));
    }

    [Fact]
    public async Task An_open_whose_caller_left_leaves_no_session_behind()
    {
        var ticket = _rig.Manager.Begin("openSession", null, "open", Long);
        var opening = Spawn(() =>
        {
            using (ticket)
            {
                _rig.Manager.OpenSession(Config("slow"), ticket);
            }
        });
        Assert.True(_rig.Manager.Cancel(null, "open"));
        Assert.Equal(DriverErrorCode.Cancelled, await CodeOf(opening));
        Assert.False(_rig.Manager.HasSessions());
        // Taken again at once: the claim went with the session.
        _rig.Manager.TakeClaim(Config("slow")).Dispose();
    }

    [Fact]
    public async Task An_owner_that_ends_leaves_its_devices_free_and_the_others_alone()
    {
        var (worker, main) = (new Owner(), new Owner());
        string Open(string device, Owner owner) =>
            _rig.Manager.OpenSession(Config(device), Owned(null, owner)).SessionId;
        var (mine, other) = (Open(Sim, worker), Open("phone", main));
        var held = _rig.Hold(mine);
        _rig.Manager.Retire(worker);
        // What it still ran is cancelled.
        Assert.Equal(DriverErrorCode.Cancelled, await CodeOf(held.Operation));
        Assert.Equal(["drop"], _rig.Journal.Read());
        Assert.Equal(DriverErrorCode.InvalidArgument, Code(() => _rig.Act(mine, _rig.Ticket(mine), (_, _) => { })));
        _rig.Open(Sim);
        Assert.Equal(7, _rig.Manager.Run(other, Owned(other, main), (_, _) => 7));
    }

    [Fact]
    public async Task A_session_belongs_to_the_owner_that_used_it_last()
    {
        var (worker, main) = (new Owner(), new Owner());
        var id = _rig.Manager.OpenSession(Config(Sim), Owned(null, worker)).SessionId;
        _rig.Act(id, Owned(id, main), (_, _) => { });
        _rig.Manager.Retire(worker);
        // A call the worker began before it ended comes late. Nobody waits for it, so it sends nothing and takes nothing back.
        Assert.Equal(
            DriverErrorCode.Cancelled,
            Code(() => _rig.Act(id, Owned(id, worker), (_, _) => Assert.Fail("it reached the device")))
        );
        // Nor does it wait for its turn, or close what is another's by now.
        var held = _rig.Hold(id);
        var ticket = _rig.Manager.Begin("tap", id, null, TimeSpan.FromMilliseconds(30)).OwnedBy(worker);
        Assert.Equal(DriverErrorCode.Cancelled, Code(() => _rig.Act(id, ticket, (_, _) => { })));
        Assert.Equal(DriverErrorCode.Cancelled, Code(() => _rig.Manager.CloseSession(id, Owned(id, worker))));
        await held.ReleaseAsync();
        _rig.Manager.Retire(worker);
        Assert.Empty(_rig.Journal.Read());
        _rig.Manager.Retire(main);
        Assert.Equal(["drop"], _rig.Journal.Read());
    }

    [Fact]
    public async Task A_call_that_never_got_its_turn_takes_no_session()
    {
        var (worker, main) = (new Owner(), new Owner());
        var id = _rig.Manager.OpenSession(Config(Sim), Owned(null, main)).SessionId;
        var held = _rig.Hold(id);
        var quick = _rig.Manager.Begin("tap", id, null, TimeSpan.FromMilliseconds(30)).OwnedBy(worker);
        Assert.Equal(DriverErrorCode.Timeout, Code(() => _rig.Act(id, quick, (_, _) => { })));
        _rig.Manager.Retire(worker);
        await held.ReleaseAsync();
        Assert.Empty(_rig.Journal.Read());
        _rig.Manager.Retire(main);
        Assert.Equal(["drop"], _rig.Journal.Read());
    }

    [Fact]
    public void A_session_that_opens_after_its_owner_ended_is_ended_at_once()
    {
        var worker = new Owner();
        var ticket = Owned(null, worker);
        _rig.Manager.Retire(worker);
        Assert.Equal(DriverErrorCode.Cancelled, Code(() => _rig.Manager.OpenSession(Config(Sim), ticket)));
        Assert.Equal(["drop"], _rig.Journal.Read());
        _rig.Open(Sim);
    }

    [Fact]
    public void Work_that_outlives_its_session_keeps_the_device()
    {
        var claim = _rig.Manager.TakeClaim(Config(Sim));
        var kept = claim.Clone();
        claim.Dispose();
        // The stuck work can still reach the device.
        Assert.True(Fails(() => _rig.Open(Sim)).Retryable);
        kept.Dispose();
        _rig.Open(Sim);
    }

    [Fact]
    public void An_ios_id_alone_says_which_backend_has_the_device()
    {
        // No simulator can be listed here, as when the runtime of the only one was removed.
        var backends = Backends.Default() with
        {
            IosSim = new Fake(DeviceBackend.IosSim, [], _rig.Journal),
            IosXctest = new Fake(DeviceBackend.IosXctest, [], _rig.Journal),
        };
        var manager = new SessionManager(backends, _rig.Claims);
        foreach (
            var (id, backend) in new[]
            {
                ("9b1b2c3d-0000-4000-8000-00000000000f", DeviceBackend.IosSim),
                (Sim, DeviceBackend.IosSim),
                ("00008140-000A11223344801C", DeviceBackend.IosXctest),
                ("a1b2c3d4e5f60718293a4b5c6d7e8f9001122334", DeviceBackend.IosXctest),
            }
        )
        {
            Assert.Equal((id, backend), (id, manager.BootDevice(Platform.Ios, id, _rig.Ticket(null)).Backend));
            Assert.Equal((id, backend), (id, manager.OpenSession(Config(id), _rig.Ticket(null)).Backend));
            var report = manager.Doctor(Platform.Ios, id, _rig.Ticket(null));
            Assert.Equal([Name(backend)], report.Checks.Select(check => check.Name));
        }

        var runner = Config("7C1B2C3D-0000-4000-8000-00000000000F") with { Backend = DeviceBackend.IosXctest };
        // On request.
        Assert.Equal(DeviceBackend.IosXctest, manager.OpenSession(runner, _rig.Ticket(null)).Backend);
    }

    [Fact]
    public void A_config_that_cannot_work_is_refused_before_a_device_is_touched()
    {
        var android = Config(Emulator) with { Platform = Platform.Android };
        foreach (
            var bad in new[]
            {
                Config("  "),
                Config(Sim) with
                {
                    Coordinates = AndroidCoordinates.Px,
                },
                Config(Sim) with
                {
                    AdbPort = 5038,
                },
                Config(Sim) with
                {
                    Backend = DeviceBackend.Android,
                },
                android with
                {
                    DeviceId = "apksim:demo",
                    Backend = DeviceBackend.Android,
                },
                android with
                {
                    DeviceId = "emulator-5596",
                    Backend = DeviceBackend.Apksim,
                },
                android with
                {
                    DeviceId = "apksim:demo",
                    AdbPort = 5038,
                },
            }
        )
        {
            Assert.Equal(
                (bad, DriverErrorCode.InvalidConfig),
                (bad, Code(() => _rig.Manager.OpenSession(bad, _rig.Ticket(null))))
            );
        }

        Assert.False(Directory.Exists(_rig.Claims));
    }

    [Fact]
    public void A_backend_that_cannot_list_hides_no_devices_of_another()
    {
        var list = _rig.Manager.ListDevices(Platform.Ios, _rig.Ticket(null));
        Assert.Equal([Sim, "slow"], list.Devices.Select(device => device.Id));
        Assert.Equal(["ios-xctest found no tools"], list.Warnings);
        var android = _rig.Manager.ListDevices(Platform.Android, _rig.Ticket(null));
        Assert.Equal("apksim:demo", android.Devices[0].Id);
        Assert.Equal(["android found no tools"], android.Warnings);
        // Nothing listed by one is no answer for the other.
        DeviceList Listed(string[] adb, string[] apksim, TimeSpan timeout)
        {
            var backends = Backends.Default() with
            {
                Android = new Fake(DeviceBackend.Android, adb, new Journal()),
                Apksim = new Fake(DeviceBackend.Apksim, apksim, new Journal()),
            };
            using var ticket = _rig.Manager.Begin("listDevices", null, null, timeout);
            return new SessionManager(backends, _rig.Claims).ListDevices(Platform.Android, ticket);
        }

        Assert.Equal(DriverErrorCode.EngineFailure, Code(() => Listed([], [], Long)));
        // A cancel is no warning.
        Assert.Equal(DriverErrorCode.Cancelled, Code(() => Listed(["phone"], ["slow"], Long)));
        var soon = TimeSpan.FromMilliseconds(30);
        var found = Listed(["phone"], ["late"], soon);
        Assert.Single(found.Devices);
        Assert.Equal(["listDevices ran out of time"], found.Warnings);
        Assert.Equal(DriverErrorCode.Timeout, Code(() => Listed(["late"], [], soon)));
    }

    [Fact]
    public void Only_an_id_that_names_an_instance_reaches_apksim()
    {
        SessionInfo Open(string deviceId) =>
            _rig.Manager.OpenSession(Config(deviceId) with { Platform = Platform.Android }, _rig.Ticket(null));
        Assert.Equal(DeviceBackend.Apksim, Open("apksim:demo").Backend);
        Assert.Equal(DeviceBackend.Android, Open("demo").Backend);
        // One session has the instance.
        Assert.True(Fails(() => Open("apksim:demo")).Retryable);
        IEnumerable<string> Checked(string? deviceId) =>
            _rig.Manager.Doctor(Platform.Android, deviceId, _rig.Ticket(null)).Checks.Select(check => check.Name);
        Assert.Equal(["apksim"], Checked("apksim:demo"));
        Assert.Equal(["android"], Checked(Emulator));
        Assert.Equal(["android", "apksim"], Checked(null));
    }

    [Fact]
    public void An_ios_device_is_checked_by_the_backend_it_opens_on()
    {
        IEnumerable<string> Checked(string? deviceId) =>
            _rig.Manager.Doctor(Platform.Ios, deviceId, _rig.Ticket(null)).Checks.Select(check => check.Name);
        Assert.Equal(["ios-sim"], Checked(Sim));
        Assert.Equal(["ios-xctest"], Checked("phone"));
        Assert.Equal(["ios-sim", "ios-xctest"], Checked(null));
    }

    [FactMac]
    public void A_simulator_that_is_not_there_fails_its_checks()
    {
        var manager = new SessionManager(Backends.Default(), _rig.Claims);
        using var ticket = manager.Begin("call", null, null, Long);
        var report = manager.Doctor(Platform.Ios, "00000000-0000-4000-8000-000000000000", ticket);
        Assert.False(report.Ok, string.Join(", ", report.Checks.Select(check => check.Name)));
    }

    [Fact]
    public void An_operation_a_backend_leaves_out_is_unsupported()
    {
        var id = _rig.Open(Sim);
        using var ticket = _rig.Manager.Begin("shake", id, null, Long);
        var failure = Fails(() => _rig.Act(id, ticket, (session, call) => session.Shake(call)));
        Assert.Equal(
            (DriverErrorCode.UnsupportedCapability, "this device does not support shake"),
            (failure.Code, failure.Message)
        );
    }

    [DllImport("libc", EntryPoint = "dup")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Dup(int descriptor);

    [DllImport("libc", EntryPoint = "close")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Close(int descriptor);

    private static DriverFailure Fails(Action work) => Assert.Throws<DriverFailureException>(work).Failure;

    private static DriverErrorCode Code(Action work) => Fails(work).Code;

    private static DriverErrorCode? Refusal(Action work) =>
        Record.Exception(work) is { } error ? Assert.IsType<DriverFailureException>(error).Failure.Code : null;

    private static async Task<DriverErrorCode> CodeOf(Task work) =>
        (await Assert.ThrowsAsync<DriverFailureException>(() => work.WaitAsync(Long))).Failure.Code;

    private static Task Spawn(Action work) =>
        Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static DeviceSessionConfig Config(string deviceId) =>
        new() { Platform = Platform.Ios, DeviceId = deviceId };

    private static string Name(DeviceBackend backend) =>
        backend switch
        {
            DeviceBackend.IosSim => "ios-sim",
            DeviceBackend.IosXctest => "ios-xctest",
            DeviceBackend.Android => "android",
            _ => "apksim",
        };

    /// <summary>A ticket of a worker, which is one owner for all of its calls.</summary>
    private Ticket Owned(string? session, Owner owner) => _rig.Ticket(session).OwnedBy(owner);

    private Rig NewRig()
    {
        var rig = new Rig();
        _rigs.Add(rig);
        return rig;
    }

    /// <summary>What the fake devices saw, in order.</summary>
    private sealed class Journal
    {
        private readonly ConcurrentQueue<string> _entries = new();

        /// <summary>Runs once, while a call asks what an emulator was booted from.</summary>
        public Action? Meanwhile { get; set; }

        public void Add(string entry) => _entries.Enqueue(entry);

        public string[] Read() => [.. _entries];
    }

    private static DeviceInfo Device(string id, DeviceBackend backend) =>
        new()
        {
            Id = id,
            Name = id,
            Platform = backend is DeviceBackend.Android or DeviceBackend.Apksim ? Platform.Android : Platform.Ios,
            Kind = DeviceKind.Simulator,
            Backend = backend,
            Booted = true,
        };

    private sealed class Fake(DeviceBackend backend, string[] devices, Journal journal) : IMobileBackend
    {
        public DeviceList ListDevices(CoreCall call)
        {
            if (devices is ["slow"])
            {
                // Its caller leaves meanwhile.
                call.Token.Cancel();
                call.Check();
            }

            if (devices is ["late"])
            {
                call.Wait(Long);
            }

            return devices.Length == 0
                ? throw new DriverFailureException(DriverFailure.Engine($"{Name(backend)} found no tools"))
                : new DeviceList { Devices = [.. devices.Select(id => Device(id, backend))] };
        }

        public DeviceInfo Boot(string deviceId, CoreCall call) => Device(deviceId, backend);

        public IReadOnlyList<string> BootedFrom(string deviceId, CoreCall call)
        {
            var meanwhile = journal.Meanwhile;
            journal.Meanwhile = null;
            meanwhile?.Invoke();
            if (deviceId == Mute)
            {
                return [Avd, "Tablet"];
            }

            return deviceId.StartsWith("emulator-", StringComparison.Ordinal) ? [Avd] : [];
        }

        public OpenedSession Open(DeviceSessionConfig config, Claim claim, CoreCall call)
        {
            if (config.DeviceId == "slow")
            {
                // A backend that finishes opening although its caller left.
                Record.Exception(() => call.Wait(Long));
            }

            return new OpenedSession
            {
                Device = Device(config.DeviceId, backend),
                Unit = CoordinateUnit.Pt,
                Scale = 3.0,
                Session = new FakeSession(journal),
            };
        }

        public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, CoreCall call)
        {
            if (deviceId == "slow")
            {
                // Its caller leaves meanwhile.
                call.Token.Cancel();
            }

            return
            [
                new DoctorCheck
                {
                    Name = Name(backend),
                    Status = DoctorStatus.Warn,
                    Detail = "",
                },
            ];
        }
    }

    private sealed class FakeSession(Journal journal) : MobileSession
    {
        public override void Close(CoreCall call) => journal.Add("close");

        public override void WriteClipboard(string text, CoreCall call) => journal.Add(text);

        protected override void Dispose(bool disposing) => journal.Add("drop");
    }

    private sealed class Rig
    {
        public Rig()
        {
            var backends = Backends.Default() with
            {
                IosSim = new Fake(DeviceBackend.IosSim, [Sim, "slow"], Journal),
                IosXctest = new Fake(DeviceBackend.IosXctest, [], Journal),
                Android = new Fake(DeviceBackend.Android, [], Journal),
                Apksim = new Fake(DeviceBackend.Apksim, ["apksim:demo"], Journal),
            };
            Manager = new SessionManager(backends, Claims) { Handoff = TimeSpan.Zero };
        }

        public string Claims { get; } = Path.Combine(Path.GetTempPath(), $"e2e-mobile-core-{Guid.NewGuid():N}");

        public Journal Journal { get; } = new();

        public SessionManager Manager { get; }

        public Ticket Ticket(string? session) => Manager.Begin("call", session, null, Long);

        public string Open(string deviceId) => Manager.OpenSession(Config(deviceId), Ticket(null)).SessionId;

        public void Act(string session, Ticket ticket, Action<MobileSession, CoreCall> operation) =>
            Manager.Run(session, ticket, (opened, call) =>
            {
                operation(opened, call);
                return true;
            });

        /// <summary>A manager as another process has it, which shares only the directory of claims.</summary>
        public SessionManager OtherProcess()
        {
            var backends = Backends.Default() with
            {
                IosSim = new Fake(DeviceBackend.IosSim, [Sim], new Journal()),
                Android = new Fake(DeviceBackend.Android, [], new Journal()),
            };
            return new SessionManager(backends, Claims) { Handoff = TimeSpan.Zero };
        }

        /// <summary>Starts an operation that holds the session until its call ends or it is released, and returns once it runs.</summary>
        public Held Hold(string session)
        {
            var running = new ManualResetEventSlim();
            var release = new CancellationTokenSource();
            var operation = Spawn(() =>
            {
                using var ticket = Manager.Begin("snapshot", session, "held", Long);
                Act(session, ticket, (_, call) =>
                {
                    running.Set();
                    while (!release.IsCancellationRequested)
                    {
                        call.Wait(TimeSpan.FromMilliseconds(1));
                    }
                });
            });
            Assert.True(running.Wait(Long), "the operation started");
            return new Held(release, operation);
        }
    }

    private sealed record Held(CancellationTokenSource Release, Task Operation)
    {
        public async Task ReleaseAsync()
        {
            await Release.CancelAsync();
            await Operation.WaitAsync(Long);
        }
    }
}
