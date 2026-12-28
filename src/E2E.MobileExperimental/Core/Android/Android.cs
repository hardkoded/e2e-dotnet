// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core.Android.Apksim;

namespace E2E.MobileExperimental.Core.Android;

// Android emulators and phones, driven through the ADB server and a small server on the device. Upstream's `android/mod.rs`.
//
// `Adb` speaks to the ADB server, `Agent` starts the server on the device and speaks to it over `Protocol`, and `Console`
// reaches an emulator's sensors. `Input`, `Control`, and `Video` are the operations of a session on top of them, and `Tree`
// is what the device's tree means. The device's side is in `AndroidServer`. `Apksim` is a backend of its own, which runs an app
// with no device at all and shares the tree and the way to aim.

/// <summary>Upstream's <c>Android</c>, which cannot be called so here: it is the name of the namespace.</summary>
internal sealed class AndroidBackend : IMobileBackend
{
    /// <summary>The part of a longer wait that the server on the device waits in one go, so a cancelled call leaves it free again soon.</summary>
    public static readonly TimeSpan SettleSlice = TimeSpan.FromMilliseconds(250);

    /// <summary>Enough for a device that answers, also when some connections to it are lost, so one that hangs does not hide the others. Upstream's <c>DESCRIBE</c>.</summary>
    public static readonly TimeSpan DescribeLimit = TimeSpan.FromSeconds(5);

    /// <summary>Enough to put a device back as it was after a call that has no time left.</summary>
    public static readonly TimeSpan Cleanup = TimeSpan.FromSeconds(5);

    /// <summary>How long a screen that changes under a read may stay incomplete, and the wait before it is read again.</summary>
    public static readonly TimeSpan Tears = TimeSpan.FromMilliseconds(500);

    public static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    public const byte JpegQuality = 80;

    /// <summary>What droidsim says it is in ADB's list. Android Studio connects one there, and its ADB side runs no server of ours.</summary>
    private const string Droidsim = "droidsim";

    /// <summary>Whether a device id is one of apksim's, and no ADB serial.</summary>
    public static bool IsApksim(string deviceId) => ApksimBackend.InstanceOf(deviceId) is not null;

    private static bool IsDroidsim(Listed device) => device.Model == Droidsim;

    /// <summary>The devices ADB lists, less the ones that only pretend to be Android.</summary>
    public static List<Listed> AndroidDevices(Server server, Call call) =>
        server.Devices(call).Where(device => !IsDroidsim(device)).ToList();

    /// <summary>Refuses a serial behind which droidsim is, which would take a connection and then run nothing.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a droidsim that does not say its name is refused all the same")]
    private static void RefuseDroidsim(Server server, IReadOnlyList<Listed> listed, string serial, Call call)
    {
        if (!listed.Any(device => device.Serial == serial && IsDroidsim(device)))
        {
            return;
        }

        var limited = call.Capped(DescribeLimit);
        string? name = null;
        try
        {
            name = server.Device(serial, limited).Shell("getprop ro.droidsim.instance", limited).Text();
        }
        catch (DriverFailureException)
        {
            // Its name stays unknown.
        }

        call.Check();
        name = string.IsNullOrEmpty(name) ? "<instance>" : name;
        throw new DriverFailureException(
            DriverFailure
                .Unsupported($"{call.Label}: {serial} is droidsim, which does not run what this driver needs over ADB")
                .WithHint($"name it as {ApksimBackend.IdOf(name)} instead")
        );
    }

    /// <summary>Waits until a change that went out shows, and fails with <paramref name="missing"/> when it does not. It is delivered either way.</summary>
    public static void Confirm(Call call, TimeSpan limit, TimeSpan gap, DriverFailure missing, Func<bool> done)
    {
        try
        {
            if (call.Until(limit, gap, () => done() ? "" : null) is null)
            {
                throw new DriverFailureException(missing);
            }
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    public static DeviceKind KindOf(string serial, string characteristics, bool virtualDevice)
    {
        if (characteristics.Split(',').Any(characteristic => characteristic.Trim() == "tv"))
        {
            return DeviceKind.Tv;
        }

        return virtualDevice || Console.PortOf(serial) is not null ? DeviceKind.Emulator : DeviceKind.Device;
    }

    /// <summary>What a connected device says about itself. One that does not answer keeps the name ADB has for it.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a device that does not answer keeps the name ADB has")]
    public static DeviceInfo Describe(Server server, Listed listed, Call call)
    {
        const string Properties =
            "for name in ro.build.version.release ro.build.characteristics ro.boot.qemu.avd_name ro.boot.qemu; do echo \"=$(getprop $name)\"; done";
        var limited = call.Capped(DescribeLimit);
        var answer = "";
        if (listed.IsReady())
        {
            try
            {
                answer = server.Device(listed.Serial, limited).Shell(Properties, limited).Text();
            }
            catch (DriverFailureException)
            {
                // It keeps the name ADB has.
            }
        }

        var values = Lines(answer).Select(line => line.Trim().TrimStart('=')).ToList();
        string? Value(int at) => at < values.Count && values[at].Length > 0 ? values[at] : null;
        var (release, characteristics, avd, qemu) = (Value(0), Value(1), Value(2), Value(3));
        return new DeviceInfo
        {
            Id = listed.Serial,
            Name = avd?.Replace('_', ' ') ?? listed.Model ?? listed.Serial,
            Platform = Platform.Android,
            Kind = KindOf(listed.Serial, characteristics ?? "", qemu == "1"),
            Backend = DeviceBackend.Android,
            OsVersion = release,
            Booted = listed.IsReady(),
        };
    }

    [SlopwatchSuppress("SW003", "As upstream: a device whose description crashed is left out")]
    private static List<DeviceInfo> DescribeAll(Server server, IReadOnlyList<Listed> listed, Call call)
    {
        var answers = new DeviceInfo?[listed.Count];
        var asked = listed
            .Select(
                (device, at) =>
                {
                    var thread = new Thread(() =>
                    {
                        try
                        {
                            answers[at] = Describe(server, device, call);
                        }
#pragma warning disable CA1031 // As upstream's `join().ok()`: a device whose description crashed is left out.
                        catch (Exception) { }
#pragma warning restore CA1031
                    });
                    thread.Start();
                    return thread;
                }
            )
            .ToList();
        // Every read in it keeps to the call, so a join ends.
        asked.ForEach(thread => thread.Join());
        return answers.OfType<DeviceInfo>().ToList();
    }

    /// <summary>The devices of a server, and the virtual ones of this machine that do not run.</summary>
    public static DeviceList ListAll(Server server, IReadOnlyList<Avd> avds, Call call)
    {
        List<DeviceInfo> devices;
        var warnings = new List<string>();
        try
        {
            devices = DescribeAll(server, AndroidDevices(server, call), call);
        }
        // The virtual devices of this machine are there to boot although no ADB server is.
        catch (DriverFailureException failure)
            when (avds.Count > 0 && failure.Failure.Code == DriverErrorCode.EngineFailure)
        {
            devices = [];
            warnings.Add(failure.Failure.Message);
        }

        call.Check();
        foreach (var avd in avds)
        {
            var runs = devices.Any(device =>
                device.Kind != DeviceKind.Device && device.Name == avd.Name.Replace('_', ' ')
            );
            if (!runs)
            {
                devices.Add(avd.Info());
            }
        }

        return new DeviceList { Devices = devices, Warnings = warnings };
    }

    public DeviceList ListDevices(Call call)
    {
        var server = Server.New(null, null);
        List<Avd> avds = server.IsLocal() ? Emulator.Avds() : [];
        return ListAll(server, avds, call);
    }

    public DeviceInfo Boot(string deviceId, Call call)
    {
        var server = Server.New(null, null);
        var listed = server.Devices(call);
        RefuseDroidsim(server, listed, deviceId, call);
        if (listed.Any(device => device.Serial == deviceId))
        {
            return Emulator.WaitUntilBooted(server, deviceId, null, call);
        }

        var avd = Emulator.Avds().FirstOrDefault(avd => avd.Name == deviceId && server.IsLocal())
            ?? throw new DriverFailureException(
                DriverFailure
                    .InvalidArgument(
                        $"{call.Label}: {deviceId} is neither a connected device nor a virtual device of this machine"
                    )
                    .WithHint("name a serial from `adb devices` or a virtual device from `emulator -list-avds`")
            );
        var described = DescribeAll(server, listed, call);
        var running = described.FirstOrDefault(device =>
            device.Kind != DeviceKind.Device && device.Name == avd.Name.Replace('_', ' ')
        );
        // While one starts, only its console knows its name. Android runs no second one.
        var serial = running?.Id
            ?? listed.FirstOrDefault(device => Emulator.AvdOf(device.Serial, call) == avd.Name)?.Serial;
        return serial is not null
            ? Emulator.WaitUntilBooted(server, serial, null, call)
            : Emulator.Boot(server, avd.Name, call);
    }

    public IReadOnlyList<string> BootedFrom(string deviceId, Call call) =>
        Server.New(null, null).IsLocal() ? Emulator.SourcesOf(deviceId, Emulator.Avds(), call) : [];

    public OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call)
    {
        var server = claim.Adb ?? Server.New(config.AdbHost, config.AdbPort);
        RefuseDroidsim(server, server.Devices(call), config.DeviceId, call);
        var session = AndroidSession.Open(server, config, call);
        return new OpenedSession
        {
            Device = session.Info,
            Unit = session.Geometry.Unit(),
            Scale = session.Geometry.Scale(),
            Session = session,
        };
    }

    public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call) =>
        Android.Doctor.Examine(Server.New(null, null), deviceId, call);

    /// <summary>The lines of a text, without their ends. .NET-only: Rust's <c>str::lines</c>.</summary>
    internal static IEnumerable<string> Lines(string text)
    {
        var pieces = text.Split('\n');
        var count = pieces[^1].Length == 0 ? pieces.Length - 1 : pieces.Length;
        return pieces.Take(count).Select(line => line.EndsWith('\r') ? line[..^1] : line);
    }
}

internal sealed partial class AndroidSession : MobileSession
{
    /// <summary>The apps whose name was asked for, and the name if they have one.</summary>
    private readonly Dictionary<string, string?> _appNames = new(StringComparer.Ordinal);

    private readonly Device _device;
    private readonly AndroidCoordinates _coordinates;
    private readonly Touches _touches = new();

    /// <summary>When this session last changed something, by whatever way.</summary>
    private TimeSpan _changedAt;

    /// <summary>The app this session opened and did not end since.</summary>
    private string? _opened;

    /// <summary>The Android user in front, whom packages belong to.</summary>
    private string? _user;

    private Recording? _recording;

    /// <summary>Location was turned on for a place that never was, and has to go off again.</summary>
    private bool _locationWasOff;

    /// <summary>Wi-Fi was turned off for airplane mode, which Android would leave off afterwards.</summary>
    private bool _airplaneDisabledWifi;

    /// <summary>Original device language list armed before dispatch so a lost write reply still rolls back.</summary>
    private string? _localeToRestore;

    private bool _disposed;

    private AndroidSession(Device device, Agent agent, Hello hello, DeviceInfo info, AndroidCoordinates coordinates)
    {
        _device = device;
        Agent = agent;
        Hello = hello;
        Info = info;
        _coordinates = coordinates;
        Geometry = new Geometry(hello.Display, coordinates);
        _changedAt = Call.Now;
    }

    internal Agent Agent { get; }

    internal Hello Hello { get; set; }

    internal DeviceInfo Info { get; }

    /// <summary>The screen as the last tree had it.</summary>
    public Geometry Geometry { get; private set; }

    /// <summary>Another display may have come on since then, with a density of its own.</summary>
    internal bool DisplaySwitched { get; set; }

    internal StandIn StandIn { get; } = new();

    /// <summary>
    /// The tree without the gaps of a screen that changed under the read: a view that went away while its parent still counted
    /// it, or a window that is on its way in or out. An app whose views always count wrong shows the same gaps again.
    /// </summary>
    private Tree SteadyTree(SnapshotParams @params, Call call)
    {
        var started = Call.Now;
        List<Gap> gaps = [];
        while (true)
        {
            var tree = Agent.Tree(@params.MaxDepth, @params.MaxChildren, forSnapshot: true, call);
            var now = Android.Tree.Gaps(tree);
            var isTheAppsOwn = now.SequenceEqual(gaps) && !now.Any(gap => gap is Gap.Window);
            if (now.Count == 0 || isTheAppsOwn || Call.Now - started >= AndroidBackend.Tears)
            {
                return tree;
            }

            gaps = now;
            call.Wait(AndroidBackend.Frame);
        }
    }

    public static AndroidSession Open(Server server, DeviceSessionConfig config, Call call)
    {
        var device = server.Device(config.DeviceId, call);
        var (agent, hello) = Agent.Start(device, call);
        var info = new DeviceInfo
        {
            Id = config.DeviceId,
            Name = hello.Avd?.Replace('_', ' ') ?? hello.Model,
            Platform = Platform.Android,
            Kind = AndroidBackend.KindOf(config.DeviceId, hello.Characteristics, hello.Avd is not null),
            Backend = DeviceBackend.Android,
            OsVersion = hello.Release,
            Booted = true,
        };
        return new AndroidSession(device, agent, hello, info, config.Coordinates ?? AndroidCoordinates.Dp);
    }

    private void Measure(Display display)
    {
        Geometry = new Geometry(display, _coordinates);
        DisplaySwitched = false;
    }

    private bool IsTv() => Info.Kind == DeviceKind.Tv;

    private ScreenshotResult Capture(ScreenshotParams @params, Call call)
    {
        var scale = CurrentGeometry(call).Scale();
        var quality = Math.Clamp(@params.Quality ?? AndroidBackend.JpegQuality, (byte)1, (byte)100);
        var arguments = new Arguments().Flag(@params.Format == ImageFormat.Png).Count(quality);
        var answer = Agent.Request(Operation.Shot, arguments, call);
        var (width, height, picture) = new Reader(answer).Picture();
        return new ScreenshotResult(picture.ToArray(), width, height, scale, @params.Format);
    }

    /// <summary>Gives back what outlives the server on the device.</summary>
    private void Release(Call call)
    {
        if (_recording is { } recording)
        {
            _recording = null;
            using (recording)
            {
                recording.Discard(call);
            }
        }

        _touches.Restore(_device, call.Cleanup(AndroidBackend.Cleanup));
        Ignore(() => RestoreLocale(call.Cleanup(AndroidBackend.Cleanup)));
        Ignore(() => StopStandingIn(call.Cleanup(AndroidBackend.Cleanup)));
        Ignore(() => GiveBackLocation(call.Cleanup(AndroidBackend.Cleanup)));
        Ignore(() => GiveBackWifi(call.Cleanup(AndroidBackend.Cleanup)));
    }

    // A cleanup of `release`, whose failure upstream drops.
    [SlopwatchSuppress("SW003", "As upstream: nothing more can be done for a cleanup that fails")]
    private static void Ignore(Action act)
    {
        try
        {
            act();
        }
        catch (DriverFailureException)
        {
            // Nothing more can be done for it.
        }
    }

    /// <summary>The server on the device ends by itself when its connection closes.</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            try
            {
                Release(new Call("closeSession", AndroidBackend.Cleanup, new CancelToken()));
            }
            finally
            {
                _recording?.Dispose();
                StandIn.Dispose();
                Agent.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    public override void Close(Call call) => Release(call);

    public override ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call) =>
        this.Changing(session => session.LaunchApp(parameters, call));

    public override void CloseApp(string bundleId, Call call) =>
        this.Changing(session => session.StopApp(bundleId, call));

    public override InstalledAppInfo InstallApp(AppInstallParams parameters, Call call)
    {
        _appNames.Clear();
        return this.Changing(session => session.Install(parameters, call));
    }

    public override bool UninstallApp(string bundleId, Call call)
    {
        _appNames.Clear();
        var removed = false;
        this.Changing(session =>
        {
            removed = session.RemoveApp(bundleId, call);
        });
        return removed;
    }

    public override IReadOnlyList<InstalledAppInfo> ListApps(Call call) => InstalledApps(call);

    public override void ClearAppData(string bundleId, Call call) =>
        this.Changing(session => session.ClearData(bundleId, call));

    public override ForegroundAppInfo? ForegroundApp(Call call) => Front(call);

    public override RawSnapshot Snapshot(SnapshotParams parameters, Call call)
    {
        var started = Call.Now;
        var tree = SteadyTree(parameters, call);
        Measure(tree.Display);
        // An empty snapshot would say that nothing is on the screen.
        if (Android.Tree.Unanswered(tree) is { } why)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: {why}").AsRetryable());
        }

        var captureMs = (Call.Now - started).TotalMilliseconds;
        var snapshot = Android.Tree.Snapshot(tree, Geometry, parameters, _appNames, captureMs);
        if (snapshot.AppBundleId is { } app)
        {
            LearnName(app, call);
            snapshot = snapshot with { AppName = _appNames.GetValueOrDefault(app) };
        }

        return snapshot;
    }

    public override ScreenshotResult Screenshot(ScreenshotParams parameters, Call call) =>
        parameters.NormalizeStatusBar
            ? WithDemoStatusBar(call, session => session.Capture(parameters, call))
            : Capture(parameters, call);

    public override SettleResult Settle(SettleParams parameters, Call call) => WaitStill(parameters, call);

    public override void Tap(TapParams parameters, Call call) =>
        this.Changing(session => session.TapAt(parameters, call));

    public override void MultiTap(MultiTapParams parameters, Call call) =>
        this.Changing(session => session.TapTimes(parameters, call));

    public override void LongPress(LongPressParams parameters, Call call) =>
        this.Changing(session => session.PressAt(parameters, call));

    public override void Hover(Point point, Call call) => this.Changing(session => session.HoverAt(point, call));

    public override void Swipe(SwipeParams parameters, Call call) =>
        this.Changing(session => session.SwipeBetween(parameters, call));

    public override void Drag(DragParams parameters, Call call) =>
        this.Changing(session => session.DragBetween(parameters, call));

    public override void Fill(FillParams parameters, Call call) =>
        this.Changing(session => session.FillField(parameters, call));

    public override void TypeText(TypeParams parameters, Call call) =>
        this.Changing(session => session.TypeIntoFocus(parameters, call));

    public override void PressKey(PressKeyParams parameters, Call call) =>
        this.Changing(session => session.Press(parameters.Key, call));

    public override void DismissKeyboard(Call call) => this.Changing(session => session.CloseKeyboard(call));

    public override void Back(Call call) => this.Changing(session => session.Agent.Key(Keycode.Back, 0, call));

    public override void Home(Call call) => this.Changing(session => session.GoHome(call));

    public override void PressButton(HardwareButton button, Call call) =>
        this.Changing(session => session.PressHardware(button, call));

    public override void PressRemote(RemoteKey key, Call call) =>
        this.Changing(session => session.PressOnRemote(key, call));

    public override void Alert(AlertAction action, Call call) =>
        this.Changing(session => session.AnswerAlert(action, call));

    public override void Shake(Call call) => this.Changing(session => session.ShakeDevice(call));

    public override void Lock(Call call) => this.Changing(session => session.LockScreen(call));

    public override void Unlock(Call call) => this.Changing(session => session.UnlockScreen(call));

    public override bool IsLocked(Call call) => LockState(call).Locked;

    public override void SetPermission(PermissionParams parameters, Call call) =>
        this.Changing(session => session.ChangePermission(parameters, call));

    public override void SetLocation(LocationParams parameters, Call call) =>
        this.Changing(session => session.Place(parameters, call));

    public override void ClearLocation(Call call) => this.Changing(session => session.ForgetPlace(call));

    public override void SetAppearance(Appearance appearance, Call call) =>
        this.Changing(session => session.SwitchAppearance(appearance, call));

    public override LocaleChange SetLocale(string? locale, Call call)
    {
        _appNames.Clear();
        return this.Changing(session => session.ChangeLocale(locale, call));
    }

    public override void SetOrientation(Orientation orientation, Call call) =>
        this.Changing(session => session.Turn(orientation, call));

    public override void SetWifi(bool enabled, Call call)
    {
        this.Changing(session => session.SwitchWifi(enabled, call));
        // The caller's choice stands from here on.
        _airplaneDisabledWifi = false;
    }

    public override void SetAirplaneMode(bool enabled, Call call) =>
        this.Changing(session => session.SwitchAirplaneMode(enabled, call));

    public override void Fold(FoldPose pose, Call call) => this.Changing(session => session.SetFold(pose, call));

    public override void Biometric(BiometricParams parameters, Call call) =>
        this.Changing(session => session.AnswerBiometric(parameters, call));

    public override string ReadClipboard(Call call) => Clipboard(call);

    public override void WriteClipboard(string text, Call call) => Copy(text, call);

    public override void StartVideo(VideoStartParams parameters, Call call)
    {
        if (_recording is not null)
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: a recording is already running")
            );
        }

        try
        {
            _recording = Recording.Start(_device, parameters, _touches, call);
        }
        catch (DriverFailureException)
        {
            _touches.Restore(_device, call.Cleanup(AndroidBackend.Cleanup));
            throw;
        }
    }

    public override VideoStopResult StopVideo(Call call)
    {
        var recording = _recording
            ?? throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: no recording is running")
            );
        VideoStopResult? stopped = null;
        DriverFailure? lost = null;
        try
        {
            stopped = recording.Stop(call);
        }
        // One that ran out of time or lost its way here can be stopped by another call. Any other failure would only repeat.
        catch (DriverFailureException failure)
            when (!failure.Failure.Retryable
                && failure.Failure.Code is not (DriverErrorCode.Timeout or DriverErrorCode.Cancelled)
            )
        {
            recording.Discard(call);
            lost = failure.Failure.AsDelivered();
        }

        _recording = null;
        recording.Dispose();
        _touches.Restore(_device, call.Cleanup(AndroidBackend.Cleanup));
        return stopped ?? throw new DriverFailureException(lost!);
    }
}
