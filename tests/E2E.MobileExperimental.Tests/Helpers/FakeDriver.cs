// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Helpers;

/// <summary>A failure a fake driver's responder throws: the engine sees an envelope with this failure. Upstream's <c>Refusal</c>.</summary>
internal sealed class Refusal : Exception
{
    public Refusal(
        DriverErrorCode code,
        string message,
        bool delivered = false,
        bool retryable = false,
        string? hint = null
    )
        : base(message)
    {
        var failure = new DriverFailure(code, message);
        if (hint is not null)
        {
            failure = failure.WithHint(hint);
        }

        if (delivered)
        {
            failure = failure.AsDelivered();
        }
        else if (retryable)
        {
            failure = failure.AsRetryable();
        }

        Failure = failure;
    }

    public DriverFailure Failure { get; }
}

/// <summary>What a responder is given: the fake, its method, the call's arguments and budget. Upstream's responder arguments.</summary>
internal sealed record FakeArgs(string Method, object?[] Args, DriverCall Call, string Device)
{
    public T Arg<T>(int index) => (T)Args[index]!;
}

/// <summary>One call the fake driver received.</summary>
internal sealed record RecordedCall(
    string Method,
    object?[] Args,
    CancellationToken Signal,
    double TimeoutMs,
    string? Device
);

/// <summary>Upstream's <c>tests/helpers/fake-driver.ts</c>: a scripted mobile driver.</summary>
internal sealed class FakeDriver : IMobileDriver
{
    public const string IPhoneId = "A0000000-0000-4000-8000-000000000001";

    private static readonly HashSet<string> s_reads = new(StringComparer.Ordinal)
    {
        "snapshot",
        "screenshot",
        "settle",
        "listApps",
        "foregroundApp",
        "listDevices",
        "bootDevice",
        "openSession",
        "close",
        "doctor",
    };

    private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Platform _platform;
    private readonly CoordinateUnit _unit;
    private readonly double _scale;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Func<FakeArgs, Task<object?>>> _responders = new(StringComparer.Ordinal);
    private readonly List<DeviceInfo> _devices = [];
    private readonly HashSet<string> _reserved = new(StringComparer.Ordinal);
    private int _sessions;
    private string _recording = string.Empty;

    public FakeDriver(Platform platform = Platform.Ios, AndroidCoordinates coordinates = AndroidCoordinates.Dp)
    {
        _platform = platform;
        _unit =
            platform == Platform.Ios ? CoordinateUnit.Pt
            : coordinates == AndroidCoordinates.Px ? CoordinateUnit.Px
            : CoordinateUnit.Dp;
        _scale = _unit switch
        {
            CoordinateUnit.Pt => 3,
            CoordinateUnit.Dp => 2.625,
            _ => 1,
        };
        _devices.Add(DeviceInfoOf(platform));
        _responders["listDevices"] = _ =>
        {
            lock (_gate)
            {
                return Task.FromResult<object?>(new DeviceList { Devices = [.. _devices], Warnings = [] });
            }
        };
        _responders["bootDevice"] = a =>
        {
            var id = a.Arg<string>(1);
            DeviceInfo? known;
            lock (_gate)
            {
                known = _devices.FirstOrDefault(device => device.Id == id);
            }

            return Task.FromResult<object?>(
                known is not null ? known with { Booted = true } : DeviceInfoOf(platform, id: id, booted: true)
            );
        };
        _responders["doctor"] = _ => Task.FromResult<object?>(new DoctorReport { Ok = true, Checks = [] });
        _responders["openSession"] = _ => Task.FromResult<object?>(null);
        _responders["snapshot"] = _ => Task.FromResult<object?>(ScreenHelpers.SettingsSnapshot);
        _responders["screenshot"] = _ =>
            Task.FromResult<object?>(new ScreenshotResult([], 1170, 2532, _scale, ImageFormat.Png));
        _responders["settle"] = _ =>
            Task.FromResult<object?>(
                new SettleResult
                {
                    Settled = false,
                    WaitedMs = 0,
                    Frames = 2,
                }
            );
        _responders["openApp"] = a =>
        {
            var bundleId = a.Arg<AppOpenParams>(0).BundleId ?? ScreenHelpers.SettingsId;
            return Task.FromResult<object?>(new ForegroundAppInfo { BundleId = bundleId });
        };
        _responders["installApp"] = a =>
        {
            var bundleId = a.Arg<AppInstallParams>(0).BundleId ?? "com.example.app";
            return Task.FromResult<object?>(new InstalledAppInfo { BundleId = bundleId, System = false });
        };
        _responders["uninstallApp"] = _ => Task.FromResult<object?>(true);
        _responders["listApps"] = _ =>
            Task.FromResult<object?>(
                (IReadOnlyList<InstalledAppInfo>)
                    [
                        new InstalledAppInfo
                        {
                            BundleId = ScreenHelpers.SettingsId,
                            Name = "Settings",
                            System = true,
                        },
                    ]
            );
        _responders["foregroundApp"] = _ =>
            Task.FromResult<object?>(new ForegroundAppInfo { BundleId = ScreenHelpers.SettingsId, Name = "Settings" });
        _responders["isLocked"] = _ => Task.FromResult<object?>(false);
        _responders["readClipboard"] = _ => Task.FromResult<object?>("");
        _responders["setLocale"] = _ => Task.FromResult<object?>(new LocaleChange { Previous = "en-US" });
        _responders["startVideo"] = a =>
        {
            _recording = a.Arg<VideoStartParams>(0).Path;
            return Task.FromResult<object?>(null);
        };
        _responders["stopVideo"] = _ =>
            Task.FromResult<object?>(new VideoStopResult { Path = _recording, DurationMs = 1_000 });
    }

    public IMobileDriver Driver => this;

    public Platform Platform => _platform;

    // The calls the fake recorded, oldest first.
    private readonly List<RecordedCall> _calls = [];

    public IReadOnlyList<RecordedCall> Calls => Snapshot(0);

    public IReadOnlySet<string> Reserved
    {
        get
        {
            lock (_gate)
            {
                return _reserved.ToHashSet(StringComparer.Ordinal);
            }
        }
    }

    public static DeviceInfo DeviceInfoOf(
        Platform platform,
        string? id = null,
        string? name = null,
        DeviceKind? kind = null,
        bool booted = true,
        DeviceBackend? backend = null,
        string? osVersion = null
    )
    {
        var ios = platform == Platform.Ios;
        return new DeviceInfo
        {
            Id = id ?? (ios ? IPhoneId : "emulator-5554"),
            Name = name ?? (ios ? "iPhone 17" : "Pixel 9"),
            Platform = platform,
            Kind = kind ?? (ios ? DeviceKind.Simulator : DeviceKind.Emulator),
            Backend = backend ?? (ios ? DeviceBackend.IosSim : DeviceBackend.Android),
            OsVersion = osVersion,
            Booted = booted,
        };
    }

    public static Refusal Unreadable() =>
        new(DriverErrorCode.EngineFailure, "the screen has no content to read yet", retryable: true);

    public static Refusal Held(string device) =>
        new(DriverErrorCode.DeviceBusy, $"another session drives the device {device}", retryable: true);

    public void Respond(string method, object? value) => _responders[method] = _ => Task.FromResult(value);

    public void Respond(string method, Func<object?> answer) => _responders[method] = _ => Task.FromResult(answer());

    public void Respond(string method, Func<FakeArgs, object?> answer) =>
        _responders[method] = args => Task.FromResult(answer(args));

    public void RespondAsync(string method, Func<Task<object?>> answer) => _responders[method] = _ => answer();

    public void RespondAsync(string method, Func<FakeArgs, Task<object?>> answer) => _responders[method] = answer;

    public void HoldElsewhere(params string[] ids)
    {
        lock (_gate)
        {
            foreach (var id in ids)
            {
                _reserved.Add(id);
            }
        }
    }

    public void List(params object[] devices)
    {
        lock (_gate)
        {
            _devices.Clear();
            foreach (var device in devices)
            {
                _devices.Add(
                    device switch
                    {
                        DeviceInfo info => info,
                        string id => DeviceInfoOf(_platform, id: id, name: id),
                        _ => throw new ArgumentException("A device is a DeviceInfo or a string id.", nameof(devices)),
                    }
                );
            }
        }
    }

    private RecordedCall[] Snapshot(int from)
    {
        lock (_gate)
        {
            return [.. _calls.Skip(from)];
        }
    }

    public List<string> Methods(int from = 0) => [.. Snapshot(from).Select(call => call.Method)];

    public List<string> Steps(int from = 0) =>
        [.. Snapshot(from).Select(call => call.Method).Where(method => method != "settle")];

    public IReadOnlyList<JsonNode> Sent(int from = 0) =>
        [.. Snapshot(from).Where(call => !s_reads.Contains(call.Method)).Select(Describe)];

    public string SentJson(int from = 0) =>
        new JsonArray([.. Sent(from).Select(node => (JsonNode?)node.DeepClone())]).ToJsonString();

    public IReadOnlyList<JsonNode?> Tapped(int from = 0) =>
        [
            .. Snapshot(from)
                .Where(call => call.Method == "tap")
                .Select(call =>
                {
                    var described = Describe(call);
                    return described.Count > 1 ? described[1]?.DeepClone() : null;
                }),
        ];

    public IReadOnlyList<object?[]> Of(string method, int from = 0) =>
        [.. Snapshot(from).Where(call => call.Method == method).Select(call => call.Args)];

    public object?[]? LastArgs(string method) => Snapshot(0).LastOrDefault(call => call.Method == method)?.Args;

    private static JsonArray Describe(RecordedCall call)
    {
        if (call.Args.Length == 0)
        {
            return [call.Method];
        }

        var given = call.Args.Length == 1 ? call.Args[0] : call.Args;
        if (given is null)
        {
            return new JsonArray(call.Method, null);
        }

        var node = JsonSerializer.SerializeToNode(given, given.GetType(), s_json);
        if (node is JsonObject obj)
        {
            var point = obj["point"]?.DeepClone();
            var target = obj["target"] as JsonObject;
            obj.Remove("point");
            obj.Remove("target");
            var at = (
                target is not null ? target["label"] ?? target["identifier"] ?? target["role"] : point
            )?.DeepClone();
            if (at is null)
            {
                return obj.Count == 0 ? [call.Method] : [call.Method, obj];
            }

            return obj.Count == 0 ? [call.Method, at] : [call.Method, at, obj];
        }

        return [call.Method, node];
    }

    private async Task<Envelope<T>> Answer<T>(string method, object?[] args, DriverCall call, string? device)
    {
        lock (_gate)
        {
            _calls.Add(new RecordedCall(method, args, call.Signal, call.TimeoutMs, device));
        }
        try
        {
            await Task.Yield();
            object? value = null;
            if (_responders.TryGetValue(method, out var responder))
            {
                value = await responder(new FakeArgs(method, args, call, device ?? string.Empty)).ConfigureAwait(false);
            }

            if (method == "snapshot")
            {
                value = value switch
                {
                    ScreenFixture fixture => ScreenHelpers.ScreenOf(fixture, _platform, _unit, _scale),
                    RawSnapshot raw => raw,
                    null => ScreenHelpers.ScreenOf(ScreenHelpers.SettingsSnapshot, _platform, _unit, _scale),
                    _ => throw new InvalidOperationException(
                        "a snapshot responder answers a ScreenFixture or a RawSnapshot"
                    ),
                };
            }

            return Envelope<T>.Success((T)value!);
        }
        catch (Exception cause)
        {
            var failure = cause is Refusal refusal
                ? refusal.Failure
                : new Refusal(DriverErrorCode.EngineFailure, cause.Message).Failure;
            return Envelope<T>.Failed(failure);
        }
    }

    public Task<Envelope<DeviceList>> ListDevices(Platform platform, DriverCall call) =>
        Answer<DeviceList>("listDevices", [platform], call, null);

    public Task<Envelope<DeviceInfo>> BootDevice(Platform platform, string deviceId, DriverCall call) =>
        Answer<DeviceInfo>("bootDevice", [platform, deviceId], call, null);

    public Task<Envelope<DoctorReport>> Doctor(Platform platform, string? deviceId, DriverCall call) =>
        Answer<DoctorReport>("doctor", [platform, deviceId], call, null);

    public async Task<Envelope<object?>> ReserveDevice(
        Platform platform,
        string deviceId,
        string? bootedFrom,
        DriverCall call
    )
    {
        try
        {
            if (_responders.TryGetValue("reserveDevice", out var responder))
            {
                await responder(new FakeArgs("reserveDevice", [platform, deviceId, bootedFrom], call, deviceId))
                    .ConfigureAwait(false);
            }
        }
        catch (Exception cause)
        {
            var failure = cause is Refusal refusal
                ? refusal.Failure
                : new Refusal(DriverErrorCode.EngineFailure, cause.Message).Failure;
            return Envelope<object?>.Failed(failure);
        }

        lock (_gate)
        {
            if (_reserved.Contains(deviceId))
            {
                return Envelope<object?>.Failed(Held(deviceId).Failure);
            }

            _reserved.Add(deviceId);
            if (bootedFrom is not null)
            {
                _reserved.Remove(bootedFrom);
            }
        }

        return Envelope<object?>.Success(null);
    }

    public void ReleaseDevice(Platform platform, string deviceId)
    {
        _ = platform;
        lock (_gate)
        {
            _reserved.Remove(deviceId);
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed device listing leaves the session on the id alone")]
    public async Task<Envelope<IOpenMobileDriver>> OpenSession(DeviceSessionConfig config, DriverCall call)
    {
        var opened = await Answer<object?>("openSession", [config], call, config.DeviceId).ConfigureAwait(false);
        if (!opened.Ok)
        {
            return Envelope<IOpenMobileDriver>.Failed(opened.Error!);
        }

        DeviceList? known = null;
        if (_responders.TryGetValue("listDevices", out var responder))
        {
            try
            {
                var answer = await responder(new FakeArgs("listDevices", [config.Platform], call, string.Empty))
                    .ConfigureAwait(false);
                known = answer as DeviceList;
            }
#pragma warning disable CA1031 // As upstream: a listing that fails leaves the session on the id alone.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        var listed = known?.Devices.FirstOrDefault(device => device.Id == config.DeviceId);
        var patch = opened.Value as DeviceInfo;
        var device = DeviceInfoOf(config.Platform, id: config.DeviceId);
        if (listed is not null)
        {
            device = listed;
        }

        if (patch is not null)
        {
            device = patch;
        }

        return Envelope<IOpenMobileDriver>.Success(new FakeOpenDriver(this, device, _unit, _scale));
    }

    private sealed class FakeOpenDriver(FakeDriver owner, DeviceInfo device, CoordinateUnit unit, double scale)
        : IOpenMobileDriver
    {
        public DriverSessionInfo Session { get; } =
            new()
            {
                SessionId = $"s{Interlocked.Increment(ref owner._sessions)}",
                Unit = unit,
                Scale = scale,
                Device = device,
            };

        private Task<Envelope<T>> Run<T>(string method, object?[] args, DriverCall call) =>
            owner.Answer<T>(method, args, call, device.Id);

        public Task<Envelope<ForegroundAppInfo>> OpenApp(AppOpenParams parameters, DriverCall call) =>
            Run<ForegroundAppInfo>("openApp", [parameters], call);

        public Task<Envelope<object?>> CloseApp(string bundleId, DriverCall call) =>
            Run<object?>("closeApp", [bundleId], call);

        public Task<Envelope<InstalledAppInfo>> InstallApp(AppInstallParams parameters, DriverCall call) =>
            Run<InstalledAppInfo>("installApp", [parameters], call);

        public Task<Envelope<bool>> UninstallApp(string bundleId, DriverCall call) =>
            Run<bool>("uninstallApp", [bundleId], call);

        public Task<Envelope<IReadOnlyList<InstalledAppInfo>>> ListApps(DriverCall call) =>
            Run<IReadOnlyList<InstalledAppInfo>>("listApps", [], call);

        public Task<Envelope<object?>> ClearAppData(string bundleId, DriverCall call) =>
            Run<object?>("clearAppData", [bundleId], call);

        public Task<Envelope<ForegroundAppInfo?>> ForegroundApp(DriverCall call) =>
            Run<ForegroundAppInfo?>("foregroundApp", [], call);

        public Task<Envelope<RawSnapshot>> Snapshot(SnapshotParams parameters, DriverCall call) =>
            Run<RawSnapshot>("snapshot", [parameters], call);

        public Task<Envelope<ScreenshotResult>> Screenshot(ScreenshotParams parameters, DriverCall call) =>
            Run<ScreenshotResult>("screenshot", [parameters], call);

        public Task<Envelope<SettleResult>> Settle(SettleParams parameters, DriverCall call) =>
            Run<SettleResult>("settle", [parameters], call);

        public Task<Envelope<object?>> Tap(TapParams parameters, DriverCall call) =>
            Run<object?>("tap", [parameters], call);

        public Task<Envelope<object?>> MultiTap(MultiTapParams parameters, DriverCall call) =>
            Run<object?>("multiTap", [parameters], call);

        public Task<Envelope<object?>> LongPress(LongPressParams parameters, DriverCall call) =>
            Run<object?>("longPress", [parameters], call);

        public Task<Envelope<object?>> Hover(E2E.MobileExperimental.Core.Point point, DriverCall call) =>
            Run<object?>("hover", [point], call);

        public Task<Envelope<object?>> Swipe(SwipeParams parameters, DriverCall call) =>
            Run<object?>("swipe", [parameters], call);

        public Task<Envelope<object?>> Drag(DragParams parameters, DriverCall call) =>
            Run<object?>("drag", [parameters], call);

        public Task<Envelope<object?>> Fill(FillParams parameters, DriverCall call) =>
            Run<object?>("fill", [parameters], call);

        public Task<Envelope<object?>> TypeText(TypeParams parameters, DriverCall call) =>
            Run<object?>("typeText", [parameters], call);

        public Task<Envelope<object?>> PressKey(PressKeyParams parameters, DriverCall call) =>
            Run<object?>("pressKey", [parameters], call);

        public Task<Envelope<object?>> DismissKeyboard(DriverCall call) => Run<object?>("dismissKeyboard", [], call);

        public Task<Envelope<object?>> Back(DriverCall call) => Run<object?>("back", [], call);

        public Task<Envelope<object?>> Home(DriverCall call) => Run<object?>("home", [], call);

        public Task<Envelope<object?>> PressButton(HardwareButton button, DriverCall call) =>
            Run<object?>("pressButton", [button], call);

        public Task<Envelope<object?>> PressRemote(RemoteKey key, DriverCall call) =>
            Run<object?>("pressRemote", [key], call);

        public Task<Envelope<object?>> Alert(AlertAction action, DriverCall call) =>
            Run<object?>("alert", [action], call);

        public Task<Envelope<object?>> Shake(DriverCall call) => Run<object?>("shake", [], call);

        public Task<Envelope<object?>> Lock(DriverCall call) => Run<object?>("lock", [], call);

        public Task<Envelope<object?>> Unlock(DriverCall call) => Run<object?>("unlock", [], call);

        public Task<Envelope<bool>> IsLocked(DriverCall call) => Run<bool>("isLocked", [], call);

        public Task<Envelope<object?>> SetPermission(PermissionParams parameters, DriverCall call) =>
            Run<object?>("setPermission", [parameters], call);

        public Task<Envelope<object?>> SetLocation(LocationParams parameters, DriverCall call) =>
            Run<object?>("setLocation", [parameters], call);

        public Task<Envelope<object?>> ClearLocation(DriverCall call) => Run<object?>("clearLocation", [], call);

        public Task<Envelope<object?>> SetAppearance(Appearance appearance, DriverCall call) =>
            Run<object?>("setAppearance", [appearance], call);

        public Task<Envelope<LocaleChange>> SetLocale(string? locale, DriverCall call) =>
            Run<LocaleChange>("setLocale", [locale], call);

        public Task<Envelope<object?>> SetOrientation(Orientation orientation, DriverCall call) =>
            Run<object?>("setOrientation", [orientation], call);

        public Task<Envelope<object?>> SetWifi(bool enabled, DriverCall call) =>
            Run<object?>("setWifi", [enabled], call);

        public Task<Envelope<object?>> SetAirplaneMode(bool enabled, DriverCall call) =>
            Run<object?>("setAirplaneMode", [enabled], call);

        public Task<Envelope<object?>> Fold(FoldPose pose, DriverCall call) => Run<object?>("fold", [pose], call);

        public Task<Envelope<object?>> Biometric(BiometricParams parameters, DriverCall call) =>
            Run<object?>("biometric", [parameters], call);

        public Task<Envelope<object?>> EnrollBiometric(EnrollBiometricParams parameters, DriverCall call) =>
            Run<object?>("enrollBiometric", [parameters], call);

        public Task<Envelope<object?>> ClearKeychain(DriverCall call) => Run<object?>("clearKeychain", [], call);

        public Task<Envelope<string>> ReadClipboard(DriverCall call) => Run<string>("readClipboard", [], call);

        public Task<Envelope<object?>> WriteClipboard(string text, DriverCall call) =>
            Run<object?>("writeClipboard", [text], call);

        public Task<Envelope<object?>> StartVideo(VideoStartParams parameters, DriverCall call) =>
            Run<object?>("startVideo", [parameters], call);

        public Task<Envelope<VideoStopResult>> StopVideo(DriverCall call) =>
            Run<VideoStopResult>("stopVideo", [], call);

        public Task<Envelope<object?>> Close(DriverCall call) => Run<object?>("close", [], call);
    }
}
