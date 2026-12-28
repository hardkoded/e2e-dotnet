// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Driver;

/// <summary>
/// The <c>it</c>s of upstream's <c>driver.test.ts</c> that the driver alone answers. Upstream fakes the addon's functions under
/// <c>nativeDriver</c>; the port fakes a backend under <see cref="NativeDriver"/>, so a cancel is seen at the backend's call.
/// </summary>
public sealed class DriverTests : IDisposable
{
    private const string Device = "8A1B2C3D-0000-4000-8000-00000000000F";

    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    private readonly string _claims = Path.Combine(Path.GetTempPath(), $"e2e-mobile-driver-{Guid.NewGuid():N}");
    private readonly Fake _fake = new();
    private readonly NativeDriver _driver;

    public DriverTests()
    {
        var backends = Backends.Default() with { IosSim = _fake, IosXctest = _fake };
        _driver = new NativeDriver(new SessionManager(backends, _claims) { Handoff = TimeSpan.Zero });
    }

    [SlopwatchSuppress("SW003", "A claim a test still holds keeps its directory on Windows, as upstream leaves it")]
    public void Dispose()
    {
        _driver.Dispose();
        // As upstream, a directory that cannot be removed is left behind.
        try
        {
            Directory.Delete(_claims, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static DeviceSessionConfig Config => new() { Platform = Platform.Ios, DeviceId = Device };

    private static DriverCall Call(CancellationToken signal, double timeoutMs = 30_000) => new(timeoutMs, signal);

    private async Task<IOpenMobileDriver> OpenedAsync()
    {
        var opened = await _driver.OpenSession(Config, Call(CancellationToken.None));
        Assert.True(opened.Ok, opened.Error?.Message);
        return opened.Value!;
    }

    [Fact]
    public async Task Cancels_the_native_request_an_aborted_call_started_on_its_own_session_and_sends_nothing_for_one_aborted_already()
    {
        var session = await OpenedAsync();
        var started = _fake.Hang("tap");
        using var controller = new CancellationTokenSource();
        var tapping = session.Tap(new TapParams { Point = new Point(1, 2) }, Call(controller.Token));
        await started.WaitAsync(Long);
        // Upstream reads the addon's `timeoutMs`; here a backend only sees what is left of it, which shrinks as it waits.
        Assert.Equal(1_501, NativeDriver.WireTimeout(1_500.4));
        await controller.CancelAsync();
        var answer = await tapping.WaitAsync(Long);
        Assert.Equal((false, DriverErrorCode.Cancelled), (answer.Ok, answer.Error?.Code));
        Assert.Equal(["open", "tap"], _fake.Calls);

        var again = await session.Tap(new TapParams { Point = new Point(1, 2) }, Call(controller.Token));
        Assert.Equal((DriverErrorCode.Cancelled, false), (again.Error!.Code, again.Error.Delivered));
        Assert.Equal(["open", "tap"], _fake.Calls);
    }

    [Theory]
    [InlineData("listDevices")]
    [InlineData("bootDevice")]
    [InlineData("doctor")]
    [InlineData("openSession")]
    public async Task Cancels_an_aborted_call_which_has_no_session(string method)
    {
        var started = _fake.Hang(method);
        using var controller = new CancellationTokenSource();
        var call = Call(controller.Token);
        Task<DriverFailure?> pending = method switch
        {
            "listDevices" => Failure(_driver.ListDevices(Platform.Ios, call)),
            "bootDevice" => Failure(_driver.BootDevice(Platform.Ios, Device, call)),
            "doctor" => Failure(_driver.Doctor(Platform.Ios, null, call)),
            _ => Failure(_driver.OpenSession(Config, call)),
        };
        await started.WaitAsync(Long);
        await controller.CancelAsync();
        Assert.Equal(DriverErrorCode.Cancelled, (await pending.WaitAsync(Long))?.Code);

        static async Task<DriverFailure?> Failure<T>(Task<Envelope<T>> answer) => (await answer).Error;
    }

    [Fact]
    public async Task Cancels_an_aborted_close_on_the_session_it_closes()
    {
        var session = await OpenedAsync();
        var started = _fake.Hang("close");
        using var controller = new CancellationTokenSource();
        var closing = session.Close(Call(controller.Token));
        await started.WaitAsync(Long);
        await controller.CancelAsync();
        Assert.Equal(DriverErrorCode.Cancelled, (await closing.WaitAsync(Long)).Error?.Code);
    }

    [Fact]
    public async Task Closes_a_session_that_opens_after_its_call_was_cancelled()
    {
        using var controller = new CancellationTokenSource();
        _driver.SessionOpened = controller.Cancel;
        var answer = await _driver.OpenSession(Config, Call(controller.Token));
        Assert.Equal((false, DriverErrorCode.Cancelled), (answer.Ok, answer.Error?.Code));
        Assert.Equal(["open", "close", "drop"], _fake.Calls);
    }

    /// <summary>One backend and its sessions, which note what reaches them and can hang there until the call ends.</summary>
    private sealed class Fake : IMobileBackend
    {
        private readonly List<string> _calls = [];
        private string? _hung;
        private TaskCompletionSource _started = new();

        public string[] Calls
        {
            get
            {
                lock (_calls)
                {
                    return [.. _calls];
                }
            }
        }

        public Task Hang(string method)
        {
            _hung = method;
            _started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _started.Task;
        }

        public void Reached(string method, CoreCall call)
        {
            if (method != _hung)
            {
                return;
            }

            _started.TrySetResult();
            call.Wait(Long);
        }

        public void Note(string method)
        {
            lock (_calls)
            {
                _calls.Add(method);
            }
        }

        public DeviceList ListDevices(CoreCall call)
        {
            Reached("listDevices", call);
            return new DeviceList { Devices = [] };
        }

        public DeviceInfo Boot(string deviceId, CoreCall call)
        {
            Reached("bootDevice", call);
            return Info(deviceId);
        }

        public OpenedSession Open(DeviceSessionConfig config, Claim claim, CoreCall call)
        {
            Note("open");
            Reached("openSession", call);
            return new OpenedSession
            {
                Device = Info(config.DeviceId),
                Unit = CoordinateUnit.Pt,
                Scale = 3,
                Session = new Session(this),
            };
        }

        public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, CoreCall call)
        {
            Reached("doctor", call);
            return [];
        }

        private static DeviceInfo Info(string id) =>
            new()
            {
                Id = id,
                Name = id,
                Platform = Platform.Ios,
                Kind = DeviceKind.Simulator,
                Backend = DeviceBackend.IosSim,
                Booted = true,
            };

        private sealed class Session(Fake fake) : MobileSession
        {
            public override void Close(CoreCall call)
            {
                fake.Note("close");
                fake.Reached("close", call);
            }

            public override void Tap(TapParams parameters, CoreCall call)
            {
                fake.Note("tap");
                fake.Reached("tap", call);
            }

            protected override void Dispose(bool disposing) => fake.Note("drop");
        }
    }
}
