// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using E2E.MobileExperimental.Core.Android;
using Microsoft.Win32.SafeHandles;

namespace E2E.MobileExperimental.Core;

// What a backend implements, and the sessions the engine opens on one. Upstream's `driver.rs`. A failure that Rust returns as
// `Err` is a `DriverFailureException`, and a panic is any other exception a backend throws.

/// <summary>
/// One way to reach devices: CoreSimulator, an XCTest runner, ADB, or apksim.
///
/// Every method runs on a blocking thread, so it blocks freely as long as it keeps to its <see cref="Call"/>. Calls come from
/// several threads at once.
/// </summary>
internal interface IMobileBackend
{
    /// <summary>What could not be read is a warning as long as there is a device to name.</summary>
    DeviceList ListDevices(Call call);

    /// <summary>Boots a device and returns once a session can open on it. A booted one is left as it is.</summary>
    DeviceInfo Boot(string deviceId, Call call);

    /// <summary>
    /// The virtual devices that a running emulator may have been booted from, by the ids <see cref="Boot"/> takes. It is every
    /// one there is when the emulator does not tell.
    /// </summary>
    IReadOnlyList<string> BootedFrom(string deviceId, Call call) => [];

    /// <summary>
    /// Connects to a booted device. The caller holds the device: no other session opens on it until this one is dropped. A
    /// backend whose work can go on after that keeps a clone of <paramref name="claim"/> for as long.
    /// </summary>
    OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call);

    /// <summary>
    /// What this machine, and the device when one is named, lack. A problem found is a failed check; an exception means the
    /// checks themselves could not run.
    /// </summary>
    IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call);
}

/// <summary>
/// The hold on a device, which is free again once every clone is disposed. Upstream's <c>Claim</c>, whose clones share the file
/// by counting, as an <c>Arc</c> does.
/// </summary>
internal sealed class Claim : IDisposable
{
    private int _disposed;

    internal Claim(LockedFile file, Server? adb)
    {
        File = file;
        Adb = adb;
    }

    /// <summary>The ADB server that was claimed on, which is the one to connect to.</summary>
    internal Server? Adb { get; }

    internal LockedFile File { get; }

    public Claim Clone()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        File.Keep();
        return new Claim(File, Adb);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            File.Release();
        }
    }
}

/// <summary>
/// A lock on a file, which the system releases when the process ends, however it ends. Upstream's <c>LockedFile</c>. It takes the
/// same lock that upstream's driver does (<c>flock</c> on Unix, a byte-range lock on Windows), so both see each other's claims.
/// </summary>
internal sealed class LockedFile
{
    private const int LockExclusive = 2;
    private const int LockNonBlocking = 4;
    private const int Unlock = 8;

    private int _holders = 1;

    private LockedFile(FileStream stream)
    {
        Stream = stream;
    }

    internal FileStream Stream { get; }

    /// <summary>Null when another holds the lock. An <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> is any other failure.</summary>
    public static LockedFile? TryLock(string path) => OperatingSystem.IsWindows() ? TryLockRange(path) : TryFlock(path);

    public void Keep() => Interlocked.Increment(ref _holders);

    public void Release()
    {
        if (Interlocked.Decrement(ref _holders) != 0)
        {
            return;
        }

        // Unlocked by hand: a child that was just forked holds a copy of the file until it runs its own program, and the lock
        // with it.
        if (!OperatingSystem.IsWindows())
        {
            _ = Flock(Stream.SafeFileHandle, Unlock);
        }

        Stream.Dispose();
    }

    private static LockedFile? TryFlock(string path)
    {
        // EWOULDBLOCK: 35 on macOS, 11 on Linux.
        var wouldBlock = OperatingSystem.IsMacOS() ? 35 : 11;
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }
        catch (IOException error) when (error.HResult == wouldBlock)
        {
            return null;
        }

        // .NET takes this lock for `FileShare.None` already, but not when file locking is switched off, and it passes over a
        // file system that refuses. A claim that is not held must fail.
        if (Flock(stream.SafeFileHandle, LockExclusive | LockNonBlocking) == 0)
        {
            return new LockedFile(stream);
        }

        var errno = Marshal.GetLastPInvokeError();
        stream.Dispose();
        return errno == wouldBlock ? null : throw new IOException(Marshal.GetPInvokeErrorMessage(errno), errno);
    }

    private static LockedFile? TryLockRange(string path)
    {
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                stream.Lock(0, long.MaxValue);
            }

            return new LockedFile(stream);
        }
        // ERROR_LOCK_VIOLATION.
        catch (IOException error) when (error.HResult == unchecked((int)0x80070021))
        {
            stream.Dispose();
            return null;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Flock(SafeFileHandle file, int operation);
#pragma warning restore SYSLIB1054
}

internal sealed record OpenedSession
{
    public required DeviceInfo Device { get; init; }

    public required CoordinateUnit Unit { get; init; }

    /// <summary>Screen pixels per unit.</summary>
    public required double Scale { get; init; }

    public required MobileSession Session { get; init; }
}

/// <summary>
/// One open device. The session manager runs one operation at a time, each on whichever blocking thread is free, so nothing here
/// may depend on the thread it was opened on.
///
/// An operation a backend leaves out answers <c>UNSUPPORTED_CAPABILITY</c>. A failure after input went out is delivered.
/// <see cref="Dispose()"/> must release what the session holds on the device, for a session whose <see cref="Close"/> never ran.
/// </summary>
internal abstract class MobileSession : IDisposable
{
    /// <summary>Ends the session and leaves the app and the device as they are.</summary>
    public abstract void Close(Call call);

    public virtual ForegroundAppInfo OpenApp(AppOpenParams parameters, Call call) => throw Unsupported(call);

    public virtual void CloseApp(string bundleId, Call call) => throw Unsupported(call);

    public virtual InstalledAppInfo InstallApp(AppInstallParams parameters, Call call) => throw Unsupported(call);

    /// <summary>Whether the app was there to remove.</summary>
    public virtual bool UninstallApp(string bundleId, Call call) => throw Unsupported(call);

    public virtual IReadOnlyList<InstalledAppInfo> ListApps(Call call) => throw Unsupported(call);

    /// <summary>Clears the app's data, and leaves it installed and closed.</summary>
    public virtual void ClearAppData(string bundleId, Call call) => throw Unsupported(call);

    /// <summary>Null on the home screen, except on Android while an app the session opened is not closed: then it is the launcher.</summary>
    public virtual ForegroundAppInfo? ForegroundApp(Call call) => throw Unsupported(call);

    public virtual RawSnapshot Snapshot(SnapshotParams parameters, Call call) => throw Unsupported(call);

    public virtual ScreenshotResult Screenshot(ScreenshotParams parameters, Call call) => throw Unsupported(call);

    /// <summary>Waits for the screen to hold still.</summary>
    public virtual SettleResult Settle(SettleParams parameters, Call call) => throw Unsupported(call);

    public virtual void Tap(TapParams parameters, Call call) => throw Unsupported(call);

    public virtual void MultiTap(MultiTapParams parameters, Call call) => throw Unsupported(call);

    public virtual void LongPress(LongPressParams parameters, Call call) => throw Unsupported(call);

    public virtual void Hover(Point point, Call call) => throw Unsupported(call);

    public virtual void Swipe(SwipeParams parameters, Call call) => throw Unsupported(call);

    public virtual void Drag(DragParams parameters, Call call) => throw Unsupported(call);

    public virtual void Fill(FillParams parameters, Call call) => throw Unsupported(call);

    public virtual void TypeText(TypeParams parameters, Call call) => throw Unsupported(call);

    public virtual void PressKey(PressKeyParams parameters, Call call) => throw Unsupported(call);

    public virtual void DismissKeyboard(Call call) => throw Unsupported(call);

    public virtual void Back(Call call) => throw Unsupported(call);

    public virtual void Home(Call call) => throw Unsupported(call);

    public virtual void PressButton(HardwareButton button, Call call) => throw Unsupported(call);

    public virtual void PressRemote(RemoteKey key, Call call) => throw Unsupported(call);

    public virtual void Alert(AlertAction action, Call call) => throw Unsupported(call);

    public virtual void Shake(Call call) => throw Unsupported(call);

    public virtual void Lock(Call call) => throw Unsupported(call);

    public virtual void Unlock(Call call) => throw Unsupported(call);

    public virtual bool IsLocked(Call call) => throw Unsupported(call);

    public virtual void SetPermission(PermissionParams parameters, Call call) => throw Unsupported(call);

    public virtual void SetLocation(LocationParams parameters, Call call) => throw Unsupported(call);

    public virtual void ClearLocation(Call call) => throw Unsupported(call);

    public virtual void SetAppearance(Appearance appearance, Call call) => throw Unsupported(call);

    /// <summary>Sets the device's language and region from a BCP 47 tag, or removes the setting.</summary>
    public virtual LocaleChange SetLocale(string? locale, Call call) => throw Unsupported(call);

    public virtual void SetOrientation(Orientation orientation, Call call) => throw Unsupported(call);

    public virtual void SetWifi(bool enabled, Call call) => throw Unsupported(call);

    public virtual void SetAirplaneMode(bool enabled, Call call) => throw Unsupported(call);

    public virtual void Fold(FoldPose pose, Call call) => throw Unsupported(call);

    public virtual void Biometric(BiometricParams parameters, Call call) => throw Unsupported(call);

    public virtual void EnrollBiometric(EnrollBiometricParams parameters, Call call) => throw Unsupported(call);

    public virtual void ClearKeychain(Call call) => throw Unsupported(call);

    public virtual string ReadClipboard(Call call) => throw Unsupported(call);

    public virtual void WriteClipboard(string text, Call call) => throw Unsupported(call);

    /// <summary>Starts recording the screen, and returns once frames are written.</summary>
    public virtual void StartVideo(VideoStartParams parameters, Call call) => throw Unsupported(call);

    public virtual VideoStopResult StopVideo(Call call) => throw Unsupported(call);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) { }

    private static DriverFailureException Unsupported(Call call) =>
        new(DriverFailure.Unsupported($"this device does not support {call.Label}"));
}

/// <summary>The backends a manager opens sessions on.</summary>
internal sealed record Backends
{
    public required IMobileBackend IosSim { get; init; }

    public required IMobileBackend IosXctest { get; init; }

    public required IMobileBackend Android { get; init; }

    public required IMobileBackend Apksim { get; init; }

    /// <summary>
    /// Upstream's <c>Backends::default</c>. A backend that is not ported yet, or that needs a Mac on another system, stands in as
    /// one that says so.
    /// </summary>
    public static Backends Default()
    {
        var mac = OperatingSystem.IsMacOS();
        return new Backends
        {
            IosSim = new Unavailable(
                mac ? "the iOS simulator backend is not ported yet" : "iOS simulators run on a Mac only"
            ),
            IosXctest = new Unavailable(
                mac
                    ? "the iOS device backend is not ported yet"
                    : "iPhones are driven from a Mac only, since Xcode runs nowhere else"
            ),
            Android = new Unavailable("the Android backend is not ported yet"),
            Apksim = new Unavailable("the apksim backend is not ported yet"),
        };
    }

    public IMobileBackend Get(DeviceBackend backend) =>
        backend switch
        {
            DeviceBackend.IosSim => IosSim,
            DeviceBackend.IosXctest => IosXctest,
            DeviceBackend.Android => Android,
            _ => Apksim,
        };

    /// <summary>Stands in for a backend this system or this port cannot run, and says so. Upstream's <c>NeedsMac</c>.</summary>
    private sealed class Unavailable(string why) : IMobileBackend
    {
        public DeviceList ListDevices(Call call) => throw Refusal();

        public DeviceInfo Boot(string deviceId, Call call) => throw Refusal();

        public OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call) => throw Refusal();

        public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call) => throw Refusal();

        private DriverFailureException Refusal() => new(DriverFailure.Unsupported(why));
    }
}

/// <summary>Who a session is for, such as one driver. A session belongs to whoever opened or used it last.</summary>
internal sealed class Owner
{
    private volatile bool _gone;

    public bool IsGone => _gone;

    public void End() => _gone = true;
}

/// <summary>A call that is registered, so <see cref="SessionManager.Cancel"/> reaches it until the ticket is disposed.</summary>
internal sealed class Ticket : IDisposable
{
    private readonly Action? _unregister;

    internal Ticket(Call call, Action? unregister)
    {
        Call = call;
        _unregister = unregister;
    }

    public Call Call { get; }

    public Owner? Owner { get; private set; }

    /// <summary>Hands the session of the call to <paramref name="owner"/> once the call reaches it.</summary>
    public Ticket OwnedBy(Owner owner)
    {
        Owner = owner;
        return this;
    }

    public void Dispose() => _unregister?.Invoke();
}

/// <summary>Every open session of the process. Upstream's <c>SessionManager</c>.</summary>
internal sealed class SessionManager
{
    /// <summary>How long an open waits for the session before it to let go of the device.</summary>
    private static readonly TimeSpan s_handoff = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan s_handoffPoll = TimeSpan.FromMilliseconds(25);

    /// <summary>How long a reservation waits to hear which virtual device an emulator runs.</summary>
    private static readonly TimeSpan s_look = TimeSpan.FromSeconds(3);

    private readonly Backends _backends;
    private readonly string _claims;
    private readonly Dictionary<string, Slot> _sessions = new(StringComparer.Ordinal);

    // The sessions whose close waits for the operation that still runs, where a cancel of the close finds them.
    private readonly Dictionary<string, Slot> _closing = new(StringComparer.Ordinal);

    // The devices that runs of this process hold between their sessions, by the name of their claim.
    private readonly Dictionary<string, (LockedFile Run, Owner Holder)> _reservations = new(StringComparer.Ordinal);

    // The live calls, by the session a call is on (null for one that is on no session yet) and the id its caller gave it.
    private readonly Dictionary<(string? Session, string Request), CancelToken> _calls = [];
    private long _opened;

    /// <summary><paramref name="claims"/> is the directory of the files that mark a device as taken, which every process on the machine must share.</summary>
    public SessionManager(Backends backends, string claims)
    {
        _backends = backends;
        _claims = claims;
    }

    internal TimeSpan Handoff { get; set; } = s_handoff;

    /// <summary>The directory of the locks that every process on the machine shares.</summary>
    public static string Claims()
    {
        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        return Path.Combine(home.Length == 0 ? Path.GetTempPath() : home, ".e2e", "devices");
    }

    /// <summary>Whether any session is open, for the tests.</summary>
    internal bool HasSessions()
    {
        lock (_sessions)
        {
            return _sessions.Count != 0;
        }
    }

    /// <summary>Whether a close of the session waits for its turn, for the tests.</summary>
    internal bool CloseWaits(string sessionId)
    {
        lock (_closing)
        {
            return _closing.TryGetValue(sessionId, out var slot) && slot.IsClosing;
        }
    }

    /// <summary>
    /// Registers a call before any of its work starts, so a cancel that follows it at once is not lost.
    /// <paramref name="requestId"/> is unique among the live calls of its session.
    /// </summary>
    public Ticket Begin(string label, string? sessionId, string? requestId, TimeSpan timeout)
    {
        var token = new CancelToken();
        var call = new Call(label, timeout, token);
        if (requestId is null)
        {
            return new Ticket(call, null);
        }

        var key = (sessionId, requestId);
        lock (_calls)
        {
            if (!_calls.TryAdd(key, token))
            {
                throw new DriverFailureException(
                    DriverFailure.InvalidArgument($"{label}: a call with the id \"{requestId}\" is still running")
                );
            }
        }

        return new Ticket(call, () =>
        {
            lock (_calls)
            {
                _calls.Remove(key);
            }
        });
    }

    /// <summary>Cancels a live call, one still waiting for its device included. False when no such call is live.</summary>
    public bool Cancel(string? sessionId, string requestId)
    {
        CancelToken? token;
        lock (_calls)
        {
            if (!_calls.TryGetValue((sessionId, requestId), out token))
            {
                return false;
            }
        }

        token.Cancel();
        if (sessionId is not null)
        {
            foreach (var slots in new[] { _sessions, _closing })
            {
                Slot? slot;
                lock (slots)
                {
                    slots.TryGetValue(sessionId, out slot);
                }

                slot?.Wake();
            }
        }

        return true;
    }

    /// <summary>The devices every backend of the platform lists. It fails when one could not and the others have none.</summary>
    public DeviceList ListDevices(Platform platform, Ticket ticket)
    {
        var devices = new List<DeviceInfo>();
        var warnings = new List<string>();
        DriverFailure? refused = null;
        foreach (var backend in BackendsOf(platform))
        {
            try
            {
                var more = _backends.Get(backend).ListDevices(ticket.Call);
                devices.AddRange(more.Devices);
                warnings.AddRange(more.Warnings);
            }
            catch (DriverFailureException failure)
            {
                warnings.Add(failure.Failure.Message);
                refused ??= failure.Failure;
            }

            // A backend's failure is a warning, and so is running out of time, but a cancel is none.
            if (ticket.Call.Token.IsCancelled)
            {
                ticket.Call.Check();
            }
        }

        return refused is not null && devices.Count == 0
            ? throw new DriverFailureException(refused)
            : new DeviceList { Devices = devices, Warnings = warnings };
    }

    public DeviceInfo BootDevice(Platform platform, string deviceId, Ticket ticket) =>
        _backends.Get(BackendOf(platform, deviceId)).Boot(deviceId, ticket.Call);

    public DoctorReport Doctor(Platform platform, string? deviceId, Ticket ticket)
    {
        var checks = new List<DoctorCheck>();
        DeviceBackend? named = deviceId is null ? null : BackendOf(platform, deviceId);
        foreach (var backend in BackendsOf(platform).Where(backend => named is null || named == backend))
        {
            ticket.Call.Check();
            try
            {
                checks.AddRange(_backends.Get(backend).Doctor(deviceId, ticket.Call));
            }
            catch (DriverFailureException failure)
            {
                checks.Add(
                    new DoctorCheck
                    {
                        Name = BackendName(backend),
                        Status = DoctorStatus.Fail,
                        Detail = failure.Failure.Message,
                        Hint = failure.Failure.Hint,
                    }
                );
            }
        }

        // A backend may tell of a cancel as a check that failed.
        ticket.Call.Check();
        return new DoctorReport { Ok = checks.All(check => check.Status != DoctorStatus.Fail), Checks = checks };
    }

    /// <summary>
    /// Holds a device for the call's owner until <see cref="ReleaseDevice"/>, over every process on the machine and before the
    /// device is booted. The sessions of one run come and go on it, in worker processes of their own, and no other run gets it in
    /// between. <paramref name="bootedFrom"/> is the virtual device that its owner holds and booted this one from: that hold
    /// moves here.
    /// </summary>
    public void ReserveDevice(Platform platform, string deviceId, string? bootedFrom, Ticket ticket)
    {
        var call = ticket.Call;
        var owner = ticket.Owner ?? new Owner();
        string NameOf(string id) => ClaimName(id, platform, AdbServer(platform, id, null, null));
        var name = NameOf(deviceId);
        // A run holds the virtual device it boots, and gets to the serial last, when others have long seen it.
        var sources = _backends
            .Get(BackendOf(platform, deviceId))
            .BootedFrom(deviceId, call.Capped(s_look))
            .Select(NameOf)
            .ToList();
        // That look can take long. From here on no owner of this process takes, frees or loses a device.
        lock (_reservations)
        {
            if (owner.IsGone)
            {
                throw CallerEnded(call);
            }

            var own = bootedFrom is null ? null : NameOf(bootedFrom);
            if (own is not null && !(_reservations.TryGetValue(own, out var held) && held.Holder == owner))
            {
                own = null;
            }

            if (own is null || !sources.Contains(own))
            {
                foreach (var source in sources)
                {
                    LockRun(source, deviceId).Release();
                }
            }

            // This process's own reservation of the name holds its lock already, so a second one is refused as another's is.
            var run = LockRun(name, deviceId);
            try
            {
                // The run before may be gone while a session of it still lets go.
                LockSession(name, deviceId).Release();
                // Nobody would release what a cancelled call reserved.
                call.Check();
            }
            catch
            {
                run.Release();
                throw;
            }

            _reservations[name] = (run, owner);
            if (own is not null && _reservations.Remove(own, out var moved))
            {
                moved.Run.Release();
            }
        }
    }

    /// <summary>Ends what <see cref="ReserveDevice"/> began for this owner. A session that is open on the device keeps it.</summary>
    public void ReleaseDevice(Platform platform, string deviceId, Owner owner)
    {
        var name = ClaimName(deviceId, platform, AdbServer(platform, deviceId, null, null));
        lock (_reservations)
        {
            if (_reservations.TryGetValue(name, out var held) && held.Holder == owner)
            {
                _reservations.Remove(name);
                held.Run.Release();
            }
        }
    }

    /// <summary>
    /// Opens a session on a device no other session holds, in this process or another. A session that is on its way out is waited
    /// for. It is up to the caller to have reserved the device.
    /// </summary>
    public SessionInfo OpenSession(DeviceSessionConfig config, Ticket ticket)
    {
        var call = ticket.Call;
        Validate(config);
        var backend = config.Backend ?? BackendOf(config.Platform, config.DeviceId);
        var claim = call.Until(Handoff, s_handoffPoll, () =>
        {
            try
            {
                return TakeClaim(config);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.DeviceBusy)
            {
                return null;
            }
        }) ?? throw new DriverFailureException(SessionHas(config.DeviceId));

        OpenedSession opened;
        try
        {
            call.Check();
            opened = Guarded(call, () => _backends.Get(backend).Open(config, claim, call), out _);
        }
        catch
        {
            claim.Dispose();
            throw;
        }

        if (call.Token.IsCancelled)
        {
            // Its caller is gone, and would never close it.
            Drop(opened.Session);
            claim.Dispose();
            call.Check();
        }

        var sessionId = string.Create(
            CultureInfo.InvariantCulture,
            $"{BackendName(backend)}-{Interlocked.Increment(ref _opened)}"
        );
        var info = new SessionInfo
        {
            SessionId = sessionId,
            Device = opened.Device,
            Backend = backend,
            Unit = opened.Unit,
            Scale = opened.Scale,
        };
        lock (_sessions)
        {
            _sessions.Add(sessionId, new Slot(opened.Session, claim, ticket.Owner));
        }

        // Its owner may have ended while it opened, and looked for its sessions before this one was there.
        if (ticket.Owner is { IsGone: true } owner)
        {
            Retire(owner);
            throw CallerEnded(call);
        }

        return info;
    }

    /// <summary>Ends every session of an owner that is gone, cancels what still runs on them, and frees the devices it reserved.</summary>
    public void Retire(Owner owner)
    {
        owner.End();
        lock (_reservations)
        {
            foreach (var (name, held) in _reservations.Where(entry => entry.Value.Holder == owner).ToList())
            {
                _reservations.Remove(name);
                held.Run.Release();
            }
        }

        List<KeyValuePair<string, Slot>> ended;
        lock (_sessions)
        {
            ended = [.. _sessions.Where(entry => entry.Value.IsOwnedBy(owner))];
            foreach (var (sessionId, _) in ended)
            {
                _sessions.Remove(sessionId);
            }
        }

        foreach (var (sessionId, slot) in ended)
        {
            CancelCallsOn(sessionId, null);
            slot.Abandon();
        }
    }

    /// <summary>Cancels what still runs on the session, ends it, and frees its device.</summary>
    public void CloseSession(string sessionId, Ticket ticket)
    {
        // The session of an owner that is gone is another's by now.
        if (ticket.Owner is { IsGone: true })
        {
            throw CallerEnded(ticket.Call);
        }

        Slot? slot;
        lock (_sessions)
        {
            if (!_sessions.Remove(sessionId, out slot))
            {
                throw new DriverFailureException(NotOpen(sessionId));
            }

            lock (_closing)
            {
                _closing[sessionId] = slot;
            }
        }

        CancelCallsOn(sessionId, ticket.Call.Token);
        Lease lease;
        try
        {
            lease = slot.Close(ticket.Call);
        }
        finally
        {
            lock (_closing)
            {
                _closing.Remove(sessionId);
            }
        }

        using (lease)
        {
            // A session that crashed is already gone.
            if (lease.Session is not { } session)
            {
                return;
            }

            try
            {
                Guarded(
                    ticket.Call,
                    () =>
                    {
                        session.Close(ticket.Call);
                        return true;
                    },
                    out _
                );
            }
            finally
            {
                // Calls that were in line may keep the slot a moment longer, and not the device.
                lease.Discard();
            }
        }
    }

    /// <summary>
    /// Runs one operation once the session's earlier ones are done. A backend that crashes ends its session: what it left on the
    /// device is unknown.
    /// </summary>
    public T Run<T>(string sessionId, Ticket ticket, Func<MobileSession, Call, T> operation)
    {
        var call = ticket.Call;
        Slot? slot;
        lock (_sessions)
        {
            if (!_sessions.TryGetValue(sessionId, out slot))
            {
                throw new DriverFailureException(NotOpen(sessionId));
            }
        }

        using var lease = slot.Wait(call, Life.Open, ticket.Owner);
        if (lease.Session is not { } session)
        {
            throw new DriverFailureException(
                DriverFailure.Engine("the session ended when the driver crashed; open a new one")
            );
        }

        var crashed = false;
        try
        {
            return Guarded(call, () => operation(session, call), out crashed);
        }
        finally
        {
            if (crashed)
            {
                lease.Discard();
            }
        }
    }

    /// <summary>Upstream's <c>claim</c>.</summary>
    internal Claim TakeClaim(DeviceSessionConfig config)
    {
        var adb = AdbServer(config.Platform, config.DeviceId, config.AdbHost, config.AdbPort);
        var file = LockSession(ClaimName(config.DeviceId, config.Platform, adb), config.DeviceId);
        return new Claim(file, adb);
    }

    /// <summary>The one name of a device among the claims, whatever its id is made of, also where file names ignore case.</summary>
    internal static string ClaimName(string deviceId, Platform platform, Server? adb)
    {
        // Apple's tools take a UDID in either case.
#pragma warning disable CA1308 // The claim's file name is upstream's, in lower case.
        var id = platform == Platform.Ios ? deviceId.ToLowerInvariant() : deviceId;
#pragma warning restore CA1308
        // Two ADB servers can each have an `emulator-5554`.
        var parts = adb?.Qualifiers() ?? [];
        parts.Add(id);
        return string.Join(
            '+',
            parts.Select(part =>
            {
                var name = new StringBuilder();
                foreach (var value in Encoding.UTF8.GetBytes(part))
                {
                    var character = (char)value;
                    if (
                        char.IsAsciiLetterLower(character)
                        || char.IsAsciiDigit(character)
                        || character is '-' or '.' or '_'
                    )
                    {
                        name.Append(character);
                    }
                    else
                    {
                        name.Append(CultureInfo.InvariantCulture, $"%{value:x2}");
                    }
                }

                return name.ToString();
            })
        );
    }

    /// <summary>A simulator's id is a UUID, and a phone's never is.</summary>
    internal static bool IsSimulator(string udid)
    {
        var parts = udid.Split('-');
        return parts.Select(part => part.Length).SequenceEqual([8, 4, 4, 4, 12])
            && parts.All(part => part.All(char.IsAsciiHexDigit));
    }

    private static DeviceBackend[] BackendsOf(Platform platform) =>
        platform == Platform.Ios
            ? [DeviceBackend.IosSim, DeviceBackend.IosXctest]
            : [DeviceBackend.Android, DeviceBackend.Apksim];

    /// <summary>The backend that a device of this id opens on, by the id alone: a simulator whose runtime is gone is still no phone.</summary>
    private static DeviceBackend BackendOf(Platform platform, string deviceId)
    {
        if (platform == Platform.Ios)
        {
            return IsSimulator(deviceId) ? DeviceBackend.IosSim : DeviceBackend.IosXctest;
        }

        return Apksim.InstanceOf(deviceId) is not null ? DeviceBackend.Apksim : DeviceBackend.Android;
    }

    private static DriverFailure RunHas(string device) =>
        new DriverFailure(DriverErrorCode.DeviceBusy, $"another run holds the device {device}")
            .WithHint("wait until that run ends, or give this one another device")
            .AsRetryable();

    private static DriverFailure SessionHas(string device) =>
        new DriverFailure(DriverErrorCode.DeviceBusy, $"another session drives the device {device}")
            .WithHint("close that session, or give this one another device")
            .AsRetryable();

    private static Server? AdbServer(Platform platform, string deviceId, string? host, ushort? port) =>
        BackendOf(platform, deviceId) == DeviceBackend.Android ? Server.New(host, port) : null;

    private static void Validate(DeviceSessionConfig config)
    {
        static DriverFailureException Bad(string message) => new(DriverFailure.InvalidConfig(message));
        if (string.IsNullOrWhiteSpace(config.DeviceId))
        {
            throw Bad("deviceId is empty");
        }

        if (config.Platform == Platform.Ios && config.Coordinates is not null)
        {
            throw Bad("coordinates is an Android option: an iOS session always measures in points");
        }

        var namesAdb = config.AdbHost is not null || config.AdbPort is not null;
        if (config.Platform == Platform.Ios && namesAdb)
        {
            throw Bad("adbHost and adbPort name an ADB server, which an iOS session does not use");
        }

        var named = BackendOf(config.Platform, config.DeviceId);
        if (named == DeviceBackend.Apksim && namesAdb)
        {
            throw Bad("adbHost and adbPort name an ADB server, which an apksim session does not use");
        }

        if (config.Backend is not { } backend)
        {
            return;
        }

        if (!BackendsOf(config.Platform).Contains(backend))
        {
            throw Bad($"the {BackendName(backend)} backend does not drive this platform");
        }

        // The XCTest runner drives simulators too.
        if (config.Platform == Platform.Android && named != backend)
        {
            throw Bad($"the {BackendName(backend)} backend has no device {config.DeviceId}");
        }
    }

    private static string BackendName(DeviceBackend backend) =>
        backend switch
        {
            DeviceBackend.IosSim => "ios-sim",
            DeviceBackend.IosXctest => "ios-xctest",
            DeviceBackend.Android => "android",
            _ => "apksim",
        };

    private static DriverFailureException CallerEnded(Call call) =>
        new(new DriverFailure(DriverErrorCode.Cancelled, $"{call.Label}: its caller ended"));

    private static DriverFailure NotOpen(string sessionId) =>
        DriverFailure.InvalidArgument($"no session \"{sessionId}\" is open");

    /// <summary>Runs a backend's code; <paramref name="crashed"/> tells that it broke, which may have come after it sent input.</summary>
    private static T Guarded<T>(Call call, Func<T> work, out bool crashed)
    {
        crashed = false;
        try
        {
            return work();
        }
        catch (DriverFailureException)
        {
            throw;
        }
        catch (Exception error)
        {
            crashed = true;
            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: the driver crashed: {error.Message}").AsDelivered()
            );
        }
    }

    // One that the driver crashed in may crash again as it goes.
    [SlopwatchSuppress("SW003", "A crashed session may crash again as it goes, and its device must still be freed")]
    private static void Drop(MobileSession? session)
    {
        try
        {
            session?.Dispose();
        }
#pragma warning disable CA1031 // Nobody is left to tell, and the device must still be freed.
        catch (Exception) { }
#pragma warning restore CA1031
    }

    private LockedFile LockRun(string name, string device) =>
        // No claim of a device has a `~` in its name.
        LockFile($"{name}~run", device, RunHas);

    private LockedFile LockSession(string name, string device) => LockFile(name, device, SessionHas);

    private LockedFile LockFile(string name, string device, Func<string, DriverFailure> busy)
    {
        var path = Path.Combine(_claims, $"{name}.lock");
        try
        {
            Directory.CreateDirectory(_claims);
            return LockedFile.TryLock(path) ?? throw new DriverFailureException(busy(device));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"could not claim the device {device}: {path}: {error.Message}")
            );
        }
    }

    private void CancelCallsOn(string sessionId, CancelToken? but)
    {
        List<CancelToken> tokens;
        lock (_calls)
        {
            tokens =
            [
                .. _calls
                    .Where(entry => entry.Key.Session == sessionId && entry.Value != but)
                    .Select(entry => entry.Value),
            ];
        }

        foreach (var token in tokens)
        {
            token.Cancel();
        }
    }

    private enum Life
    {
        Open,

        /// <summary>The close is next in line, and takes the session from the operation that still has it.</summary>
        Closing,

        /// <summary>The close gave up waiting, so whoever has the session drops it.</summary>
        Abandoned,
    }

    /// <summary>A session, and the turn to use it.</summary>
    private sealed class Slot(MobileSession session, Claim claim, Owner? owner)
    {
        // A monitor, for its waits.
        private readonly object _state = new();

        // Out while an operation runs, and gone for good once one crashed.
        private MobileSession? _session = session;

        // Gone with a session that crashed, so another can open.
        private Claim? _claim = claim;
        private Owner? _owner = owner;
        private string? _running;
        private Life _life = Life.Open;

        public bool IsClosing
        {
            get
            {
                lock (_state)
                {
                    return _life == Life.Closing;
                }
            }
        }

        public bool IsOwnedBy(Owner other)
        {
            lock (_state)
            {
                return _owner == other;
            }
        }

        /// <summary>The last turn: calls still in line fail from here on.</summary>
        public Lease Close(Call call)
        {
            lock (_state)
            {
                _life = Life.Closing;
                Monitor.PulseAll(_state);
            }

            try
            {
                return Wait(call, Life.Closing, null);
            }
            catch (DriverFailureException)
            {
                Abandon();
                throw;
            }
        }

        /// <summary>Ends the session. An operation that still runs keeps the device until its turn ends.</summary>
        public void Abandon()
        {
            MobileSession? taken;
            Claim? freed = null;
            lock (_state)
            {
                _life = Life.Abandoned;
                (taken, _session) = (_session, null);
                if (_running is null)
                {
                    (freed, _claim) = (_claim, null);
                }

                Monitor.PulseAll(_state);
            }

            Drop(taken);
            freed?.Dispose();
        }

        /// <summary>The session is <paramref name="owner"/>'s from its turn on, and not while the call is still in line.</summary>
        public Lease Wait(Call call, Life during, Owner? owner)
        {
            lock (_state)
            {
                while (true)
                {
                    if (_life != during)
                    {
                        throw new DriverFailureException(
                            new DriverFailure(DriverErrorCode.Cancelled, $"{call.Label}: the session closed")
                        );
                    }

                    try
                    {
                        call.Check();
                    }
                    catch (DriverFailureException failure)
                        when (failure.Failure.Code == DriverErrorCode.Timeout && _running is not null)
                    {
                        throw new DriverFailureException(
                            new DriverFailure(
                                failure.Failure.Code,
                                $"{call.Label} ran out of time waiting for {_running} to finish"
                            )
                        );
                    }

                    // `Retire` marks an owner before it looks for its sessions, so a late call hands it none.
                    if (owner is { IsGone: true })
                    {
                        throw CallerEnded(call);
                    }

                    if (_running is null)
                    {
                        _owner = owner ?? _owner;
                        _running = call.Label;
                        var taken = _session;
                        _session = null;
                        return new Lease(this, taken);
                    }

                    Monitor.Wait(_state, call.Remaining);
                }
            }
        }

        /// <summary>Makes the calls in line look at their tokens again.</summary>
        public void Wake()
        {
            lock (_state)
            {
                Monitor.PulseAll(_state);
            }
        }

        /// <summary>Frees the device of a session that is gone.</summary>
        public void Discarded()
        {
            Claim? freed;
            lock (_state)
            {
                (freed, _claim) = (_claim, null);
            }

            freed?.Dispose();
        }

        /// <summary>Takes the session back as a turn ends.</summary>
        public void Return(MobileSession? returned)
        {
            MobileSession? dropped = null;
            Claim? freed = null;
            lock (_state)
            {
                if (_life != Life.Abandoned)
                {
                    _session = returned;
                    _running = null;
                    Monitor.PulseAll(_state);
                    return;
                }

                dropped = returned;
                (freed, _claim) = (_claim, null);
                _running = null;
            }

            // The device is free once the session let go of it.
            Drop(dropped);
            freed?.Dispose();
            Wake();
        }
    }

    /// <summary>One operation's turn, with the session unless it crashed. It hands the session on when the turn ends.</summary>
    private sealed class Lease(Slot slot, MobileSession? session) : IDisposable
    {
        public MobileSession? Session { get; private set; } = session;

        public void Discard()
        {
            var session = Session;
            Session = null;
            Drop(session);
            slot.Discarded();
        }

        public void Dispose()
        {
            var session = Session;
            Session = null;
            slot.Return(session);
        }
    }
}
