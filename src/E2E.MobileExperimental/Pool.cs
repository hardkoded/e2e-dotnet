// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>
/// What the pool knows of a device before counting its backend: its id, name, whether it is ready, and optionally its kind and
/// OS version. Upstream's <c>PoolDevice</c>.
/// </summary>
internal sealed record PoolDevice(
    string Id,
    string Name,
    bool Booted,
    DeviceKind? Kind = null,
    string? OsVersion = null
)
{
    public static PoolDevice From(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return new PoolDevice(device.Id, device.Name, device.Booted, device.Kind, device.OsVersion);
    }
}

/// <summary>What a worker starts a device with. Upstream's <c>PoolPrepareInfo</c>.</summary>
internal sealed record PoolPrepareInfo
{
    public required int Slots { get; init; }

    public string? Device { get; init; }

    public IReadOnlySet<string>? ReservedDevices { get; init; }

    public CancellationToken Signal { get; init; }

    public required Action<string> Log { get; init; }
}

/// <summary>A device the pool took, and how to give it back. Upstream's <c>HeldDevice</c>.</summary>
internal sealed record HeldDevice(SlotBinding Binding, Action Release);

/// <summary>The options of one device acquisition. Upstream's <c>AcquireOptions</c>.</summary>
internal sealed record AcquireOptions
{
    public required IReadOnlySet<string> Skip { get; init; }

    public CancellationToken Signal { get; init; }

    public required Action<string> Log { get; init; }

    public bool Primary { get; init; }

    public string? Device { get; init; }
}

/// <summary>Upstream's <c>pool.ts</c>.</summary>
internal static partial class Pool
{
    /// <summary>Upstream's <c>DEVICE_VARIABLE</c>.</summary>
    private const string DeviceVariable = "E2E_DEVICE";

    /// <summary>Upstream's <c>LIST_MS</c>.</summary>
    private const double ListMs = 60_000;

    /// <summary>Upstream's <c>RESERVE_MS</c>.</summary>
    internal const double ReserveMs = 10_000;

    /// <summary>Upstream's <c>BOOT_MS</c>.</summary>
    internal const double BootMs = 300_000;

    private static readonly JsonSerializerOptions s_json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static Task<DeviceList> ListDevices(IMobileDriver driver, Platform platform, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(driver);
        return Errors.RunCommand(
            "list devices",
            async () =>
                Errors.Answered(
                    await driver.ListDevices(platform, new DriverCall(ListMs, signal)).ConfigureAwait(false)
                ),
            signal
        );
    }

    public static PoolDevice? FindDevice(
        string named,
        IReadOnlyList<PoolDevice> listed,
        IReadOnlyList<PoolDevice>? taken = null
    )
    {
        ArgumentNullException.ThrowIfNull(named);
        ArgumentNullException.ThrowIfNull(listed);
        if (Bindings.IsApksimId(named))
        {
            return Find(device => device.Id == named);
        }

        var id = named.ToLowerInvariant();
        var byId = Find(device => device.Id.ToLowerInvariant() == id);
        if (byId is not null)
        {
            return byId;
        }

        var name = NormalizeDeviceName(named);
        var candidates = listed.Where(device => NormalizeDeviceName(device.Name) == name).ToList();
        return candidates
            .OrderBy(device => taken?.Contains(device) == true ? 1 : 0)
            .ThenByDescending(device => device.Booted ? 1 : 0)
            .ThenBy(device => device, Comparer<PoolDevice>.Create(NewerFirst))
            .FirstOrDefault();

        PoolDevice? Find(Func<PoolDevice, bool> predicate) =>
            listed.FirstOrDefault(predicate) is { } found ? found : null;
    }

    public static string NoSuchDevice(Platform platform, string name, DeviceList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        var here =
            list.Devices.Count == 0
                ? $"no {StateCodec.WireName(platform)} device is here"
                : $"the {StateCodec.WireName(platform)} devices here are {string.Join(", ", list.Devices.Select(device => FormatDevice(PoolDevice.From(device))))}";
        return $"no device is named {JsonSerializer.Serialize(name, s_json)}; {string.Join(". ", new[] { here }.Concat(list.Warnings))}";
    }

    public static string? ChosenDevice(string? named = null)
    {
        var value = named ?? Environment.GetEnvironmentVariable(DeviceVariable);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static string FormatDevice(PoolDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.Name == device.Id ? device.Name : $"{device.Name} ({device.Id})";
    }

    private static string NormalizeDeviceName(string name) =>
        WhitespaceOrUnderscore().Replace(name.Trim().ToLowerInvariant(), " ");

    private static int NewerFirst(PoolDevice a, PoolDevice b)
    {
        var left = ParseVersion(a.OsVersion);
        var right = ParseVersion(b.OsVersion);
        for (var part = 0; part < Math.Max(left.Length, right.Length); part++)
        {
            var difference = (part < right.Length ? right[part] : 0) - (part < left.Length ? left[part] : 0);
            if (difference != 0)
            {
                return difference;
            }
        }

        return string.CompareOrdinal(a.Name, b.Name);
    }

    private static int[] ParseVersion(string? version) =>
        string.IsNullOrEmpty(version)
            ? []
            :
            [
                .. version
                    .Split('.')
                    .Select(part =>
                        int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
                            ? number
                            : 0
                    ),
            ];

    private static int FormRank(PoolDevice device)
    {
        if (device.Kind == DeviceKind.Tv)
        {
            return 2;
        }

        return Ipad().IsMatch(device.Name) ? 1 : 0;
    }

    internal static PoolDevice? FirstToBoot(IReadOnlyList<PoolDevice> devices) =>
        devices
            .Where(device => device.Kind != DeviceKind.Device)
            .OrderBy(device => Bindings.IsEmulatorSerial(device.Id) ? 1 : 0)
            .ThenBy(FormRank)
            .ThenBy(device => device, Comparer<PoolDevice>.Create(NewerFirst))
            .FirstOrDefault();

    private static PoolDevice NamedDevice(string device)
    {
        if (string.IsNullOrWhiteSpace(device))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `device` names a simulator, emulator, or phone by name, UDID, or serial, and must not be blank; omit it to use every booted one"
            );
        }

        return new PoolDevice(device, device, false);
    }

    internal static IReadOnlyList<PoolDevice>? ConfiguredNames(IReadOnlyList<string>? device)
    {
        if (device is null)
        {
            return null;
        }

        if (device.Count > 0)
        {
            return [.. device.Select(NamedDevice)];
        }

        throw new ConfigurationException(
            "INVALID_CONFIG",
            "mobile: `device` is an empty pool; name at least one simulator or emulator, or omit it to use every booted one"
        );
    }

    internal static bool IsCi()
    {
        var value = Environment.GetEnvironmentVariable("CI")?.Trim().ToLowerInvariant();
        return !string.IsNullOrEmpty(value) && value != "0" && value != "false";
    }

    [GeneratedRegex(@"(?i)\bipad\b")]
    private static partial Regex Ipad();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex WhitespaceOrUnderscore();

    internal static string SessionSafe(string runId) => SessionUnsafe().Replace(runId, "_");

    [GeneratedRegex(@"[^A-Za-z0-9._]")]
    private static partial Regex SessionUnsafe();
}

/// <summary>Upstream's <c>DevicePool</c>.</summary>
internal sealed partial class DevicePool
{
    private readonly MobileOptions _options;
    private readonly IReadOnlyList<PoolDevice>? _configured;

    public DevicePool(MobileOptions options, IMobileDriver driver)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(driver);
        _options = options;
        Access = new DeviceAccess(options, driver);
        _configured = Pool.ConfiguredNames(options.Device);
    }

    public DeviceAccess Access { get; }

    public IReadOnlySet<string> Reservations(IReadOnlyList<string>? ids = null) =>
        (ids ?? []).Select(id => Bindings.ReservationId(_options.Platform, id)).ToHashSet(StringComparer.Ordinal);

    public string? LaunchDevice(object? overrides)
    {
        if (overrides is null)
        {
            return null;
        }

        if (overrides is not MobileLaunchOptions launch)
        {
            Options.RejectUnknownOptions("mobile launch", overrides, typeof(MobileLaunchOptions));
            throw new TestException("INVALID_ARGUMENT", "mobile launch needs a non-empty device name or id");
        }

        Options.RejectUnknownOptions("mobile launch", launch, typeof(MobileLaunchOptions));
        if (string.IsNullOrWhiteSpace(launch.Device))
        {
            throw new TestException("INVALID_ARGUMENT", "mobile launch needs a non-empty device name or id");
        }

        return launch.Device;
    }

    public string SessionFor(string runId, int slot, string targetName)
    {
        var trimmed = _options.Session?.Trim();
        var prefix = string.IsNullOrEmpty(trimmed) ? "e2e" : trimmed;
        var target = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(targetName))).ToLowerInvariant()[..8];
        return $"{prefix}-{Pool.SessionSafe(runId)}-t{target}-{slot.ToString(CultureInfo.InvariantCulture)}";
    }

    public string ContextSessionFor(string session) => $"{session}-ctx-{Guid.NewGuid().ToString("N")[..8]}";

    public async Task<IReadOnlyList<HeldDevice>> PrepareAsync(PoolPrepareInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var names = NamesFor(info.Device);
        var slots = Math.Min(info.Slots, names?.Count ?? info.Slots);
        if (slots <= 0)
        {
            return [];
        }

        var devices = await DevicesAsync(names, info.Signal).ConfigureAwait(false);
        var eligible = devices
            .Where(device =>
                info.ReservedDevices?.Contains(Bindings.ReservationId(_options.Platform, device.Id)) != true
            )
            .ToList();
        if (eligible.Count == 0)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"device {devices[0].Id} is reserved for a worker in this run"
            );
        }

        if (names is null && Pool.IsCi() && eligible.Count > slots)
        {
            await RefuseChoiceAsync(eligible, slots, info.Signal).ConfigureAwait(false);
        }

        var others = new HashSet<PoolDevice>(devices);
        var held = await HoldAsync(eligible, slots, info, others).ConfigureAwait(false);
        if (others.Count > 0)
        {
            info.Log(
                $"driving {held.Count} {StateCodec.WireName(_options.Platform)} device(s); not driving {string.Join(", ", others.Select(Pool.FormatDevice))}"
            );
        }

        return held;
    }

    public async Task<HeldDevice?> AcquireAsync(AcquireOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool Skipped(string id) => options.Skip.Contains(Bindings.ReservationId(_options.Platform, id));
        if (options.Device is not null && Skipped(options.Device))
        {
            return null;
        }

        var names = options.Primary || options.Device is not null ? NamesFor(options.Device) : _configured;
        foreach (var candidate in await DevicesAsync(names, options.Signal).ConfigureAwait(false))
        {
            if (Skipped(candidate.Id))
            {
                continue;
            }

            try
            {
                return await TakeAsync(candidate, options.Signal, options.Log).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (!Errors.IsHeldElsewhere(cause))
                {
                    throw;
                }

                options.Log($"another session drives {Pool.FormatDevice(candidate)}; trying the next free device");
            }
        }

        return null;
    }

    private IReadOnlyList<PoolDevice>? NamesFor(string? named = null)
    {
        var chosen = Pool.ChosenDevice(named);
        return chosen is null ? _configured : [new PoolDevice(chosen, chosen, false)];
    }

    private Task<IReadOnlyList<PoolDevice>> DevicesAsync(IReadOnlyList<PoolDevice>? names, CancellationToken signal) =>
        names is null ? BootedDevicesAsync(signal) : NamedDevicesAsync(names, signal);

    private async Task<IReadOnlyList<PoolDevice>> NamedDevicesAsync(
        IReadOnlyList<PoolDevice> names,
        CancellationToken signal
    )
    {
        var platform = _options.Platform;
        var list = names.All(device => Bindings.ReadsAsDeviceId(device.Id))
            ? new DeviceList { Devices = [] }
            : await Pool.ListDevices(Access.Driver, platform, signal).ConfigureAwait(false);
        var listed = list.Devices.Select(PoolDevice.From).ToList();
        var chosen = new List<PoolDevice>();
        foreach (var name in names.Select(device => device.Id))
        {
            var found = Pool.FindDevice(name, listed, chosen)
                ?? (Bindings.ReadsAsDeviceId(name) ? new PoolDevice(name, name, false) : null);
            if (found is null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"mobile: {Pool.NoSuchDevice(platform, name, list)}"
                );
            }

            if (!chosen.Any(device => device.Id == found.Id))
            {
                chosen.Add(found);
            }
        }

        return chosen;
    }

    private async Task<IReadOnlyList<PoolDevice>> BootedDevicesAsync(CancellationToken signal)
    {
        var platform = _options.Platform;
        var list = await Pool.ListDevices(Access.Driver, platform, signal).ConfigureAwait(false);
        var devices = list.Devices.Select(PoolDevice.From).Where(device => !Bindings.IsApksimId(device.Id)).ToList();
        var booted = devices.Where(device => device.Booted).ToList();
        if (booted.Count > 0)
        {
            return booted;
        }

        var next = Pool.FirstToBoot(devices);
        if (next is not null)
        {
            return [next];
        }

        var unready =
            devices.Count == 0
                ? ""
                : $" ({string.Join(", ", devices.Select(Pool.FormatDevice))} cannot be reached: connect it, unlock it, and trust this computer)";
        var problem =
            $"no {StateCodec.WireName(platform)} device is here to drive{unready}; create a {(platform == Platform.Ios ? "simulator in Xcode" : "virtual device in Android Studio")}, or connect a phone";
        var instances = list
            .Devices.Where(device => Bindings.IsApksimId(device.Id))
            .Select(device => device.Id)
            .ToList();
        var unchosen =
            instances.Count == 0
                ? Enumerable.Empty<string>()
                : [$"apksim runs apps with no sandbox, so set `device` to use {string.Join(" or ", instances)}"];
        throw new ConfigurationException(
            "TEST_SETUP_FAILED",
            string.Join(". ", new[] { problem }.Concat(unchosen).Concat(list.Warnings))
        );
    }

    private async Task RefuseChoiceAsync(IReadOnlyList<PoolDevice> devices, int slots, CancellationToken signal)
    {
        var driver = Access.Driver;
        var platform = _options.Platform;
        var looked = await Task.WhenAll(
                devices.Select(async device =>
                {
                    var reserved = await driver
                        .ReserveDevice(platform, device.Id, null, new DriverCall(Pool.ReserveMs, signal))
                        .ConfigureAwait(false);
                    if (reserved.Ok)
                    {
                        driver.ReleaseDevice(platform, device.Id);
                    }
                    else if (reserved.Error!.Code != DriverErrorCode.DeviceBusy)
                    {
                        await Errors
                            .RunCommand(
                                $"reserve {Pool.FormatDevice(device)}",
                                () => Task.FromResult(Errors.Answered(reserved)),
                                signal
                            )
                            .ConfigureAwait(false);
                    }

                    return (Device: device, IsFree: reserved.Ok);
                })
            )
            .ConfigureAwait(false);
        var free = looked.Where(pair => pair.IsFree).Select(pair => pair.Device).ToList();
        if (free.Count <= slots)
        {
            return;
        }

        throw new ConfigurationException(
            "INVALID_CONFIG",
            $"{free.Count} free booted {StateCodec.WireName(platform)} device(s) match, but this run only needs {slots} worker slot(s) ({string.Join(", ", free.Select(Pool.FormatDevice))}); in CI, set `device` on the target or pass `--device` (`E2E_DEVICE`) to choose one (fewer runnable work units reduce slots below `workers`)"
        );
    }

    private async Task<IReadOnlyList<HeldDevice>> HoldAsync(
        IReadOnlyList<PoolDevice> eligible,
        int slots,
        PoolPrepareInfo info,
        HashSet<PoolDevice> others
    )
    {
        using var failed = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(info.Signal, failed.Token);
        var signal = linked.Token;
        var waiting = new List<PoolDevice>(eligible);
        var gate = new object();
        var refusals = new List<Exception>();
        Exception? failure = null;

        async Task<HeldDevice?> FillSlot()
        {
            while (true)
            {
                PoolDevice? device;
                lock (gate)
                {
                    device = waiting.Count > 0 ? waiting[0] : null;
                    if (device is not null)
                    {
                        waiting.RemoveAt(0);
                    }
                }

                if (device is null)
                {
                    return null;
                }

                var startedAt = Stopwatch.GetTimestamp();
                try
                {
                    var held = await TakeAsync(device, signal, info.Log).ConfigureAwait(false);
                    lock (gate)
                    {
                        others.Remove(device);
                    }

                    info.Log(
                        $"{Pool.FormatDevice(device)} is ready after {Stopwatch.GetElapsedTime(startedAt).TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)}s"
                    );
                    return held;
                }
                catch (Exception cause)
                {
                    if (!Errors.IsHeldElsewhere(cause))
                    {
                        lock (gate)
                        {
                            failure ??= cause;
                        }

                        failed.Cancel();
                        return null;
                    }

                    info.Log($"another session drives {Pool.FormatDevice(device)}; trying the next free device");
                    lock (gate)
                    {
                        refusals.Add(cause);
                    }
                }
            }
        }

        var filled = Enumerable.Range(0, slots).Select(_ => FillSlot()).ToList();
        await ((Task)Task.WhenAll(filled)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        var held = filled
            .Where(task => task.IsCompletedSuccessfully && task.Result is not null)
            .Select(task => task.Result!)
            .ToList();
        if (failure is not null)
        {
            foreach (var item in held)
            {
                item.Release();
            }

            ExceptionDispatchInfo.Capture(failure).Throw();
        }

        if (held.Count > 0)
        {
            return held;
        }

        var refusal = refusals.Count > 0 ? refusals[^1] : failure!;
        if (info.Device is not null)
        {
            throw new ConfigurationException("UNSUPPORTED_CAPABILITY", refusal.Message, refusal);
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{TrailingDot().Replace(refusal.Message, "")}; no other {StateCodec.WireName(_options.Platform)} device in the pool is free: boot another one, end the run or session that holds it, or name a free one in the target's `device` option",
            retryable: false,
            refusal
        );
    }

    private async Task<HeldDevice> TakeAsync(PoolDevice device, CancellationToken signal, Action<string> log)
    {
        var driver = Access.Driver;
        var platform = _options.Platform;
        var label = Pool.FormatDevice(device);
        string? reserved = null;

        async Task ReserveAsync(string id, string? bootedFrom)
        {
            var answer = await driver
                .ReserveDevice(platform, id, bootedFrom, new DriverCall(Pool.ReserveMs, signal))
                .ConfigureAwait(false);
            if (answer.Ok)
            {
                reserved = id;
            }

            await Errors
                .RunCommand($"reserve {label}", () => Task.FromResult(Errors.Answered(answer)), signal)
                .ConfigureAwait(false);
        }

        void Release()
        {
            if (reserved is not null)
            {
                driver.ReleaseDevice(platform, reserved);
            }

            reserved = null;
        }

        try
        {
            await ReserveAsync(device.Id, null).ConfigureAwait(false);
            if (!device.Booted)
            {
                log($"booting {label}");
            }

            var booted = await driver
                .BootDevice(platform, device.Id, new DriverCall(Pool.BootMs, signal))
                .ConfigureAwait(false);
            var ready = await Errors
                .RunCommand($"boot {label}", () => Task.FromResult(Errors.Answered(booted)), signal)
                .ConfigureAwait(false);
            if (Bindings.ReservationId(platform, ready.Id) != Bindings.ReservationId(platform, device.Id))
            {
                await ReserveAsync(ready.Id, device.Id).ConfigureAwait(false);
            }

            return new HeldDevice(new SlotBinding(ready.Name, ready.Id), Release);
        }
        catch
        {
            Release();
            throw;
        }
    }

    [GeneratedRegex(@"\.\z")]
    private static partial Regex TrailingDot();
}
