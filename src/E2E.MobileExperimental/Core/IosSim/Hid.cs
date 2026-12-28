// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace E2E.MobileExperimental.Core.IosSim;

// Upstream's `ios_sim/hid.rs`.

/// <summary>A right to send to a Mach port, given up when it is disposed.</summary>
internal sealed class SendRight(uint name) : IDisposable
{
    private uint _name = name;

    public uint Name => _name;

    /// <summary>For an object that keeps the right as long as it lives.</summary>
    public uint IntoName()
    {
        GC.SuppressFinalize(this);
        return Interlocked.Exchange(ref _name, 0);
    }

    public void Dispose()
    {
        Deallocate();
        GC.SuppressFinalize(this);
    }

    ~SendRight()
    {
        Deallocate();
    }

    private void Deallocate()
    {
        if (Interlocked.Exchange(ref _name, 0) is var owned && owned != 0)
        {
            Hid.Deallocate(owned);
        }
    }
}

/// <summary>What a finger does in a touch report.</summary>
internal enum Phase
{
    Down,
    Move,
    Up,
}

/// <summary>
/// The edge a touch starts at. System gestures, such as the way home, begin only with a touch that says so: it carries
/// <c>kIOHIDDigitizerEventFromEdgeFlat</c> and the direction of the swipe.
/// </summary>
internal enum Edge : uint
{
    None = 0,
    Top = 0x0204_0000,
    Left = 0x0804_0000,
    Bottom = 0x0104_0000,
    Right = 0x0404_0000,
}

/// <summary>
/// How a finger that moved lifts: at full speed, so that a list coasts on, or after it stood still for <see cref="Rest"/>.
/// </summary>
internal readonly record struct Ending(TimeSpan? Rest)
{
    public static Ending Flung => default;

    public static Ending Rested(TimeSpan rest) => new(rest);
}

/// <summary>A button by its USB usage.</summary>
internal readonly record struct Usage(uint Page, uint Id);

/// <summary>Where the finger is, or was when it lifted, by <see cref="Call.Now"/>.</summary>
internal sealed record Mark(Point At, TimeSpan? Lifted);

/// <summary>One message to the simulator's input port: a header and up to two payloads.</summary>
internal sealed class Message
{
    public const int Header = 0x20;
    public const int Payload = 0xa0;

    public byte[] Bytes { get; } = new byte[Header + (2 * Payload)];

    private void U32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan(at), value);

    private void U64(int at, ulong value) => BinaryPrimitives.WriteUInt64LittleEndian(Bytes.AsSpan(at), value);

    private void F64(int at, double value) => BinaryPrimitives.WriteDoubleLittleEndian(Bytes.AsSpan(at), value);

    /// <summary>One finger. <paramref name="at"/> is a share of the screen, from 0 to 1.</summary>
    public static Message Touch(Point at, Phase phase, Edge edge, ulong time)
    {
        const uint TouchEvent = 0x0b;
        const uint Hand = 0x0040_0002;
        const uint RangeAndTouch = 3;
        const uint Position = 4;
        var message = new Message();
        var mask = (uint)edge | (phase == Phase.Move ? Position : RangeAndTouch);
        var touching = phase != Phase.Up ? 1u : 0u;
        // The hand comes first, and then its finger.
        ReadOnlySpan<(uint Index, uint Identity)> parts = [(Hand, 1), (1, 2)];
        for (var part = 0; part < parts.Length; part++)
        {
            var at0 = Header + (part * Payload);
            message.U32(at0, TouchEvent);
            message.U64(at0 + 0x04, time);
            message.U32(at0 + 0x10, parts[part].Index);
            message.U32(at0 + 0x14, parts[part].Identity);
            message.U32(at0 + 0x18, mask);
            message.F64(at0 + 0x1c, at.X);
            message.F64(at0 + 0x24, at.Y);
            message.U32(at0 + 0x44, touching);
            message.U32(at0 + 0x48, touching);
            message.U32(at0 + 0x4c, Hid.TargetScreen);
            message.U32(at0 + 0x50, 1);
            message.U32(at0 + 0x54, 2);
            message.U32(at0 + 0x90, 0x1ff);
        }

        const int Finger = Header + Payload;
        message.F64(Finger + 0x3c, 90.0);
        message.F64(Finger + 0x58, 1.5);
        message.F64(Finger + 0x60, 1.5);
        message.F64(Finger + 0x70, 4.6);
        message.F64(Finger + 0x78, 3.8);
        return message;
    }

    private static Message Button(
        uint source,
        bool down,
        uint target,
        uint usage,
        (int At, uint Value) extra,
        ulong time
    )
    {
        const uint ButtonEvent = 2;
        var message = new Message();
        message.U32(Header, ButtonEvent);
        message.U64(Header + 0x04, time);
        message.U32(Header + 0x10, source);
        message.U32(Header + 0x14, down ? 1u : 2u);
        message.U32(Header + 0x18, target);
        message.U32(Header + 0x1c, usage);
        message.U32(Header + extra.At, extra.Value);
        message.U32(Header + 0x90, 0x100);
        return message;
    }

    /// <summary>A key of the USB keyboard page.</summary>
    public static Message Key(uint usage, bool down, ulong time) =>
        Button(0x2710, down, Hid.TargetKeyboard, usage, (0x20, 0xcd), time);

    /// <summary>A button of any other usage page. Upstream's <c>Message::usage</c>.</summary>
    public static Message OfUsage(Usage usage, bool down, ulong time) =>
        Button(0x2711, down, Hid.TargetButtons, usage.Id, (0x24, usage.Page), time);

    public uint Address(uint port, int payloads)
    {
        const uint CopySend = 0x13;
        var size = (uint)(Header + (payloads * Payload));
        U32(0x00, CopySend);
        U32(0x04, size);
        U32(0x08, port);
        U32(0x18, Payload);
        Bytes[0x1c] = (byte)payloads;
        return size;
    }

    /// <summary>The bytes as the words <c>mach_msg</c> takes. .NET-only.</summary>
    public uint[] Words()
    {
        var words = new uint[Bytes.Length / sizeof(uint)];
        Buffer.BlockCopy(Bytes, 0, words, 0, Bytes.Length);
        return words;
    }
}

/// <summary>
/// Touches, keys, and buttons, written byte for byte and sent to the Mach port the simulator reads its input from.
/// Upstream's <c>ios_sim/hid.rs</c>.
///
/// SimulatorKit has functions that build these messages, but it loads AppKit, answers nothing for two moves less than
/// 16 ms apart, and keeps the last point in globals, so two simulators in one process would corrupt each other's gestures.
/// </summary>
internal sealed class Hid
{
    public const uint TargetScreen = 0x32;
    public const uint TargetButtons = 0x33;
    public const uint TargetKeyboard = 0x64;

    /// <summary>Between two moves of a finger: 120 Hz, as a real screen reports them.</summary>
    private static readonly TimeSpan s_move = TimeSpan.FromMicroseconds(8333);

    /// <summary>
    /// Between two keys. UIKit's keyboard queue can deadlock an app for good when many keys arrive at once in a web view, and a
    /// field takes about this long per character anyway.
    /// </summary>
    public static readonly TimeSpan KeyPace = TimeSpan.FromMilliseconds(8);

    /// <summary>How close to an edge a finger must land to be at the edge, in points.</summary>
    private const double EdgeReach = 6.0;

    /// <summary>What <c>mach_msg</c> answers when nobody took the message in time.</summary>
    public const int SendTimedOut = 0x1000_0004;

    private const string SystemPath = "/usr/lib/libSystem.B.dylib";
    private const string Gone = "the simulator's input port is gone; did it shut down?";

    /// <summary>How far a finger creeps on in <see cref="s_creep"/>, in points, which is too slow to be a flick.</summary>
    private const double CreepLength = 3.0;

    private static readonly TimeSpan s_creep = TimeSpan.FromMilliseconds(120);

    public static readonly Usage Home = Consumer(0x40);
    public static readonly Usage Lock = Consumer(0x30);
    public static readonly Usage VolumeUp = Consumer(0xe9);
    public static readonly Usage VolumeDown = Consumer(0xea);

    /// <summary>The key of an Apple keyboard that shows and hides the software one.</summary>
    public static readonly Usage ToggleKeyboard = Consumer(0x1ae);

    private const uint Shift = 0xe1;
    private const uint Command = 0xe3;
    private const uint Enter = 0x28;
    private const uint Backspace = 0x2a;
    private const uint Tab = 0x2b;
    private const uint ArrowDown = 0x51;
    private const uint ArrowUp = 0x52;
    private const uint KeyA = 0x04;
    private const uint KeyV = 0x19;

    /// <summary>The state of Apple's own input daemon, which takes input over once <c>devicectl</c> or Xcode's device tools started it.</summary>
    private const string DtuhiddActive = "com.apple.coredevice.dtuhidd.active";

    private static readonly Lazy<uint> s_taskSelf = new(
        () => (uint)Marshal.ReadInt32(NativeLibrary.GetExport(NativeLibrary.Load(SystemPath), "mach_task_self_")),
        LazyThreadSafetyMode.PublicationOnly
    );

    private readonly Device _device;
    private readonly ViewportSize _size;

    /// <summary>Set by input the device can react to.</summary>
    private readonly AtomicBool _touched;

    /// <summary>The port, and the object that keeps it open.</summary>
    private (uint Name, Id Owner) _port;

    private bool _suspect;

    private Hid(Device device, (uint Name, Id Owner) port, ViewportSize size, AtomicBool touched)
    {
        _device = device;
        _port = port;
        _size = size;
        _touched = touched;
    }

    /// <summary>Where a finger is on the upright screen, for a recording that shows it. Read and write it under its lock.</summary>
    public StrongBox<Mark?> Finger { get; } = new();

    public static Hid Connect(Device device, AtomicBool touched, Call call)
    {
        var size = device.Screen().Size;
        var hid = new Hid(device, PublishedPort(device, call), size, touched);
        hid.Prime();
        return hid;
    }

    /// <summary>
    /// The simulator creates its touch, keyboard, and button services at their first event, and no longer can once
    /// <c>dtuhidd</c> is active; input is then dropped with no error. A release with no press before it creates each, and
    /// nothing on the screen reacts.
    /// </summary>
    private void Prime()
    {
        _suspect = MayBeTakenOver(_device);
        Send(Message.Touch(new Point(0, 0), Phase.Up, Edge.None, ObjC.UptimeNs()), 2);
        Send(Message.Key(Shift, false, ObjC.UptimeNs()), 1);
        Send(Message.OfUsage(Home, false, ObjC.UptimeNs()), 1);
        if (!_suspect)
        {
            Confirm();
        }
    }

    /// <summary>
    /// Whether another tool may have taken input over before this driver reached the simulator. Only a touch that moves
    /// something can tell, since a service that was there already goes on working.
    /// </summary>
    public bool IsSuspect() => _suspect;

    /// <summary>Notes for later sessions, in any process, that input works until the simulator reboots.</summary>
    [SlopwatchSuppress("SW003", "As upstream: without the file the next session tests its input again, no more")]
    public void Confirm()
    {
        _suspect = false;
        if (Marker(_device) is { } marker)
        {
            try
            {
                File.WriteAllText(marker, "");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Without the file the next session tests its input again, no more.
            }
        }
    }

    private void Send(Message message, int payloads)
    {
        var size = message.Address(_port.Name, payloads);
        try
        {
            SendMach(message.Words(), size);
        }
        catch (DriverFailureException failure) when (failure.Failure.Message == Gone)
        {
            if (InputPort(_device) is not { } port)
            {
                throw;
            }

            // The simulator's input service started again, as it can late in a boot. The message went nowhere, so it is sent
            // once more.
            _port = port;
            size = message.Address(port.Name, payloads);
            SendMach(message.Words(), size);
        }

        GC.KeepAlive(_port.Owner);
    }

    private void Touch(Point at, Phase phase, Edge edge)
    {
        var share = new Point(Math.Clamp(at.X / _size.Width, 0, 1), Math.Clamp(at.Y / _size.Height, 0, 1));
        _touched.Store(true);
        lock (Finger)
        {
            Finger.Value = new Mark(at, phase == Phase.Up ? Call.Now : null);
        }

        Send(Message.Touch(share, phase, edge, ObjC.UptimeNs()), 2);
    }

    /// <summary>Puts a finger down, which lifts when it is disposed, so that a cancelled gesture leaves none on the screen.</summary>
    private FingerOnScreen FingerDown(Point at, Edge edge)
    {
        var finger = new FingerOnScreen(this, at, edge);
        try
        {
            Touch(at, Phase.Down, edge);
        }
        catch
        {
            finger.Dispose();
            throw;
        }

        return finger;
    }

    /// <summary><paramref name="at"/> is a point of the upright screen, as in every gesture here.</summary>
    public void Press(Point at, TimeSpan hold, Call call)
    {
        call.Check();
        using var finger = FingerDown(at, Edge.None);
        if (hold > TimeSpan.Zero)
        {
            call.Wait(hold);
        }

        finger.Lift();
    }

    /// <summary>Moves a finger from one point to another. It rests for <paramref name="hold"/> before it moves.</summary>
    public void Drag(Point from, Point to, TimeSpan hold, TimeSpan over, Ending ending, Call call)
    {
        call.Check();
        var edge = EdgeOf(from, to, _size);
        using var finger = FingerDown(from, edge);
        if (hold > TimeSpan.Zero)
        {
            call.Wait(hold);
        }

        finger.Travel(from, to, over, share => share, call, () => { });
        if (ending.Rest is { } rest)
        {
            call.Wait(rest);
            finger.Go(to);
        }

        finger.Lift();
    }

    /// <summary>
    /// Drags to a slow stop, so that a list stays where it was dragged. Standing still is not enough: UIKit goes by the last
    /// move it saw, and adds speed to every flick that follows another. An app that was held up gets many moves at once,
    /// which look like a flick, so the finger creeps on before it lifts. A drag that nothing was drawn for tells of that,
    /// unless it was as slow as a creep, and so does <paramref name="keepsUp"/>. Answers whether the list surely stays.
    /// <paramref name="quietFor"/> is how long nothing was drawn, upstream's <c>Screen::quiet_for</c>.
    /// </summary>
    public bool Step(Point from, Point to, TimeSpan over, Func<TimeSpan> quietFor, Func<bool> keepsUp, Call call)
    {
        const int Creeps = 3;
        var gap = TimeSpan.FromMilliseconds(50);
        call.Check();
        using var finger = FingerDown(from, EdgeOf(from, to, _size));
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        var length = double.Hypot(x, y);
        TimeSpan? heldUp = null;
        var started = Call.Now;
        finger.Travel(from, to, over, Slowed, call, () =>
        {
            var elapsed = Call.Now - started;
            var quiet = quietFor();
            quiet = quiet < elapsed ? quiet : elapsed;
            if (quiet > gap && OutranCreep(length, over, elapsed, quiet))
            {
                heldUp = Call.Now;
            }
        });
        var onward = CreepLength / Math.Max(length, CreepLength);
        var at = to;
        var stays = keepsUp() && (heldUp is not { } since || Call.Now - since > s_creep);
        for (var creep = 0; creep < Creeps && !stays; creep++)
        {
            var next = new Point(at.X + (x * onward), at.Y + (y * onward));
            finger.Travel(at, next, s_creep, share => share, call, () => { });
            (at, stays) = (next, keepsUp());
        }

        finger.Lift();
        return stays;
    }

    private void Key(uint usage, bool down)
    {
        _touched.Store(true);
        Send(Message.Key(usage, down, ObjC.UptimeNs()), 1);
    }

    /// <summary>Presses a key with others held, and pauses for <paramref name="pace"/>.</summary>
    private void Chord(ReadOnlySpan<uint> held, uint usage, TimeSpan pace, Call call)
    {
        call.Check();
        DriverFailureException? failed = null;
        try
        {
            foreach (var key in held)
            {
                Key(key, true);
            }

            Key(usage, true);
        }
        catch (DriverFailureException failure)
        {
            failed = failure;
        }

        // Whatever failed, no key stays down.
        DriverFailureException? released = null;
        Release(usage);
        for (var index = held.Length - 1; index >= 0; index--)
        {
            // Without a hardware keyboard, an app takes a lone release of a modifier for a press.
            Release(held[index]);
            Release(held[index]);
        }

        if ((failed ?? released) is { } first)
        {
            throw new DriverFailureException(first.Failure);
        }

        call.Wait(pace);

        void Release(uint key)
        {
            try
            {
                Key(key, false);
            }
            catch (DriverFailureException failure)
            {
                released ??= failure;
            }
        }
    }

    public void PressKey(Key key, Call call) => Chord([], KeyUsage(key), KeyPace, call);

    /// <summary>Types text the US keyboard has keys for, and none of it when it lacks one.</summary>
    public void TypeKeys(IEnumerable<Rune> text, TimeSpan pace, Call call)
    {
        var keys = new List<(uint Usage, bool Shifted)>();
        foreach (var rune in text)
        {
            // The text may be a secret, so the failure does not hold it.
            keys.Add(
                UsKey(rune)
                    ?? throw new DriverFailureException(
                        DriverFailure.Unsupported("the text has characters a US keyboard has no key for")
                    )
            );
        }

        foreach (var (usage, shifted) in keys)
        {
            Chord(shifted ? [Shift] : [], usage, pace > KeyPace ? pace : KeyPace, call);
        }
    }

    /// <summary>Selects all a field holds, with what <see cref="Selecting"/> answers.</summary>
    public void SelectAll(bool attached, Call call)
    {
        foreach (var (held, usage) in Selecting(attached))
        {
            Chord(held, usage, KeyPace, call);
        }

        if (attached)
        {
            return;
        }

        // An app that was just launched misses the release of Shift while Command is held, and would type in capitals from then
        // on, until Shift is pressed by itself.
        Chord([], Shift, TimeSpan.Zero, call);
        Key(Shift, false);
        call.Wait(KeyPace);
    }

    /// <summary>
    /// Deletes the line a field ends with, which is all that one with a single line holds. It takes neither Shift nor a
    /// hardware keyboard.
    /// </summary>
    public void DeleteLine(Call call)
    {
        Chord([Command], ArrowDown, KeyPace, call);
        Chord([Command], KeyUsage(Core.Key.Backspace), KeyPace, call);
    }

    public void Paste(Call call) => Chord([Command], KeyV, TimeSpan.Zero, call);

    public void Click(Usage usage, Call call)
    {
        call.Check();
        _touched.Store(true);
        Send(Message.OfUsage(usage, true, ObjC.UptimeNs()), 1);
        DriverFailureException? waited = null;
        try
        {
            call.Wait(TimeSpan.FromMilliseconds(50));
        }
        catch (DriverFailureException failure)
        {
            waited = failure;
        }

        Send(Message.OfUsage(usage, false, ObjC.UptimeNs()), 1);
        if (waited is not null)
        {
            throw new DriverFailureException(waited.Failure);
        }
    }

    /// <summary>
    /// Whether input may go nowhere, on a device that has a port for it. This sends none, which would cut short a gesture of
    /// the session that drives the device.
    /// </summary>
    public static bool IsSuspect(Device device, Call call)
    {
        PublishedPort(device, call);
        return MayBeTakenOver(device);
    }

    private static bool MayBeTakenOver(Device device)
    {
        var primed = Marker(device) is { } marker && File.Exists(marker);
        if (primed)
        {
            return false;
        }

        try
        {
            return device.NotifyState(DtuhiddActive) != 0;
        }
        catch (DriverFailureException)
        {
            return false;
        }
    }

    /// <summary>What is wrong when input goes nowhere, and the way out.</summary>
    public static DriverFailure TakenOver(Device device)
    {
        var udid = device.Udid();
        return DriverFailure
            .Engine(
                $"another tool took over the input of {device.Name()} (dtuhidd is active), and touches, keys, or buttons no longer arrive"
            )
            .WithHint($"restart the simulator: `xcrun simctl shutdown {udid} && xcrun simctl boot {udid}`");
    }

    private static string? Marker(Device device) =>
        device.BootId() is { } boot
            ? Path.Combine(
                Path.GetTempPath(),
                string.Create(CultureInfo.InvariantCulture, $"e2e-ios-sim-input-{device.Udid()}-{boot}")
            )
            : null;

    /// <summary>A device that just booted publishes the port a moment later.</summary>
    private static (uint Name, Id Owner) PublishedPort(Device device, Call call)
    {
        while (true)
        {
            if (InputPort(device) is { } found)
            {
                return found;
            }

            call.Wait(TimeSpan.FromMilliseconds(50));
        }
    }

    private static (uint Name, Id Owner)? InputPort(Device device)
    {
        foreach (var descriptor in device.IoDescriptors())
        {
            if (!ObjC.Responds(descriptor, "legacyHIDEventPort"))
            {
                continue;
            }

            return ObjC.Guard<(uint, Id)?>("the simulator's input port", () =>
            {
                if (ObjC.Send(descriptor, "legacyHIDEventPort").Id is not { } port)
                {
                    return null;
                }

                // A proxy hands over an XPC send right, and an older CoreSimulator an object that wraps the port.
                var name = ObjC.Responds(port, "machPort")
                    ? ObjC.Send(port, "machPort").UInt
                    : xpc_mach_send_get_right(port.Handle);
                GC.KeepAlive(port);
                return name != 0 ? (name, port) : null;
            });
        }

        throw new DriverFailureException(
            DriverFailure
                .Engine("this version of CoreSimulator has no input port the driver knows")
                .WithHint("install Xcode 26 or later")
        );
    }

    /// <summary>This task's own port, which <c>mach_task_self_</c> names.</summary>
    public static uint TaskSelf() => s_taskSelf.Value;

    public static void Deallocate(uint name) => mach_port_deallocate(TaskSelf(), name);

    /// <summary>
    /// Sends a Mach message whose header is filled in, and answers with the kernel's code. A message that nobody took in
    /// <paramref name="limit"/> comes back with rights of its own to the ports it names, which are given up here.
    /// </summary>
    public static int OfferMach(uint[] message, uint size, TimeSpan limit)
    {
        const int SendOption = 1;
        const int SendTimeout = 0x10;
        const int HeaderWords = 6;
        System.Diagnostics.Debug.Assert(size <= message.Length * sizeof(uint) && message.Length >= HeaderWords);
        var code = MachMsg(message, SendOption | SendTimeout, size, 0, 0, (uint)limit.TotalMilliseconds);
        if (code == SendTimedOut)
        {
            // The header's third and fourth word name the destination and the port to answer on.
            foreach (var name in (ReadOnlySpan<uint>)[message[2], message[3]])
            {
                if (name != 0)
                {
                    Deallocate(name);
                }
            }
        }

        return code;
    }

    /// <summary><c>mach_msg</c> with no notify port.</summary>
    public static int MachMsg(uint[] message, int option, uint send, uint receive, uint receiveName, uint timeout) =>
        mach_msg(message, option, send, receive, receiveName, timeout, 0);

    /// <summary>Sends a Mach message whose header is filled in, and gives a stuck simulator a second to take it.</summary>
    public static void SendMach(uint[] message, uint size)
    {
        var failure = OfferMach(message, size, TimeSpan.FromSeconds(1)) switch
        {
            0 => null,
            0x1000_0003 => DriverFailure.Engine(Gone),
            SendTimedOut => DriverFailure
                .Engine("the simulator does not read its input")
                .WithHint("restart the simulator"),
            var code => DriverFailure.Engine(
                string.Create(CultureInfo.InvariantCulture, $"sending input failed with 0x{code:x}")
            ),
        };
        if (failure is not null)
        {
            throw new DriverFailureException(failure);
        }
    }

    /// <summary>
    /// A point of the interface as the user sees it, on the screen held upright, which is how touches are reported however
    /// the device is turned. <paramref name="size"/> is the upright screen.
    /// </summary>
    public static Point Upright(Point point, Orientation orientation, ViewportSize size)
    {
        var (x, y) = point;
        return orientation switch
        {
            Orientation.PortraitUpsideDown => new Point(size.Width - x, size.Height - y),
            Orientation.LandscapeLeft => new Point(size.Width - y, x),
            Orientation.LandscapeRight => new Point(y, size.Height - x),
            _ => point,
        };
    }

    /// <summary>How far along a finger is that keeps one speed for the first half of the time and then slows down to a stop.</summary>
    internal static double Slowed(double share)
    {
        const double Even = 0.5;
        const double Speed = 2.0 / (1.0 + Even);
        var left = 1.0 - share;
        return share <= Even ? Speed * share : 1.0 - (Speed * left * left / (2.0 * (1.0 - Even)));
    }

    /// <summary>
    /// Whether a finger that is <paramref name="elapsed"/> into a <see cref="Slowed"/> drag went faster than a creep in the
    /// last <paramref name="quiet"/> of it. A list that follows a slower one can draw nothing for a while, and moves that slow
    /// are no flick when they arrive at once.
    /// </summary>
    internal static bool OutranCreep(double length, TimeSpan over, TimeSpan elapsed, TimeSpan quiet)
    {
        double Along(TimeSpan at) => Slowed(Math.Min(at / over, 1.0));
        var earlier = elapsed > quiet ? elapsed - quiet : TimeSpan.Zero;
        var went = length * (Along(elapsed) - Along(earlier));
        return went > CreepLength * ((quiet < s_creep ? quiet : s_creep) / s_creep);
    }

    /// <summary>The edge a swipe comes in from. Both points are of the screen held upright.</summary>
    internal static Edge EdgeOf(Point from, Point to, ViewportSize size)
    {
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        if (Math.Abs(dy) >= Math.Abs(dx))
        {
            if (from.Y >= size.Height - EdgeReach && dy < 0)
            {
                return Edge.Bottom;
            }

            if (from.Y <= EdgeReach && dy > 0)
            {
                return Edge.Top;
            }
        }
        else
        {
            if (from.X <= EdgeReach && dx > 0)
            {
                return Edge.Left;
            }

            if (from.X >= size.Width - EdgeReach && dx < 0)
            {
                return Edge.Right;
            }
        }

        return Edge.None;
    }

    private static Usage Consumer(uint id) => new(0x0c, id);

    /// <summary>The button of the Siri Remote, when it has one.</summary>
    public static Usage? RemoteUsage(RemoteKey key)
    {
        static Usage OfSystem(uint id) => new(0x01, id);
        return key switch
        {
            RemoteKey.Up => OfSystem(0x8c),
            RemoteKey.Down => OfSystem(0x8d),
            RemoteKey.Left => OfSystem(0x8b),
            RemoteKey.Right => OfSystem(0x8a),
            RemoteKey.Select => OfSystem(0x89),
            RemoteKey.Back or RemoteKey.Menu => OfSystem(0x86),
            RemoteKey.Home => Home,
            RemoteKey.PlayPause => Consumer(0xcd),
            _ => null,
        };
    }

    /// <summary>
    /// The keys that select all a field holds, whether or not a hardware keyboard is attached. Command+A works only with one, and
    /// from the end up to the start without one too. A web page moves the caret in a process of its own, and has not yet when the
    /// second of two commands comes, which then selects nothing.
    /// </summary>
    internal static IReadOnlyList<(uint[] Held, uint Usage)> Selecting(bool attached) =>
        attached ? [([Command], KeyA)] : [([Command], ArrowDown), ([Command, Shift], ArrowUp)];

    public static uint KeyUsage(Key key) =>
        key switch
        {
            Core.Key.Enter => Enter,
            Core.Key.Backspace => Backspace,
            Core.Key.Delete => 0x4c,
            Core.Key.Tab => Tab,
            Core.Key.Escape => 0x29,
            Core.Key.ArrowUp => ArrowUp,
            Core.Key.ArrowDown => ArrowDown,
            Core.Key.ArrowLeft => 0x50,
            _ => 0x4f,
        };

    /// <summary>The key that types <paramref name="rune"/> on a US keyboard, and whether it takes Shift.</summary>
    public static (uint Usage, bool Shifted)? UsKey(Rune rune)
    {
        var value = rune.Value;
        return value switch
        {
            >= 'a' and <= 'z' => ((uint)(value - 'a') + 4, false),
            >= 'A' and <= 'Z' => ((uint)(value - 'A') + 4, true),
            '\n' => (Enter, false),
            '\t' => (Tab, false),
            ' ' => (0x2c, false),
            0 => null,
            _ when On("1234567890", "-=[]\\\0;'`,./", value) is { } plain => (plain, false),
            _ when On("!@#$%^&*()", "_+{}|\0:\"~<>?", value) is { } shifted => (shifted, true),
            _ => null,
        };

        static uint? On(string digits, string signs, int value)
        {
            if (value > char.MaxValue)
            {
                return null;
            }

            var character = (char)value;
            var at = digits.IndexOf(character, StringComparison.Ordinal);
            if (at >= 0)
            {
                return 0x1e + (uint)at;
            }

            at = signs.IndexOf(character, StringComparison.Ordinal);
            return at >= 0 ? 0x2d + (uint)at : null;
        }
    }

    /// <summary>A finger that is down. Upstream's <c>Finger</c>, which lifts when it is dropped.</summary>
    private sealed class FingerOnScreen(Hid hid, Point at, Edge edge) : IDisposable
    {
        private Point _at = at;
        private bool _lifted;

        /// <summary>
        /// Moves along a line. <paramref name="way"/> says how far along it is after each share of the time, and
        /// <paramref name="moved"/> runs after each move.
        /// </summary>
        public void Travel(Point from, Point to, TimeSpan over, Func<double, double> way, Call call, Action moved)
        {
            var started = Call.Now;
            var next = started;
            while (true)
            {
                next += s_move;
                var pause = next - Call.Now;
                call.Wait(pause > TimeSpan.Zero ? pause : TimeSpan.Zero);
                var share = over == TimeSpan.Zero ? 1.0 : Math.Min((Call.Now - started) / over, 1.0);
                var along = way(share);
                Go(new Point(from.X + ((to.X - from.X) * along), from.Y + ((to.Y - from.Y) * along)));
                moved();
                if (share >= 1.0)
                {
                    return;
                }
            }
        }

        public void Go(Point to)
        {
            _at = to;
            hid.Touch(to, Phase.Move, edge);
        }

        public void Lift()
        {
            _lifted = true;
            hid.Touch(_at, Phase.Up, edge);
        }

        [SlopwatchSuppress("SW003", "As upstream: a finger that cannot be lifted leaves the failure that stopped it")]
        public void Dispose()
        {
            if (_lifted)
            {
                return;
            }

            _lifted = true;
            try
            {
                hid.Touch(_at, Phase.Up, edge);
            }
            catch (DriverFailureException)
            {
                // The failure that stopped the gesture is the one to report.
            }
        }
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint xpc_mach_send_get_right(nint value);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_deallocate(uint task, uint name);

    [DllImport(SystemPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_msg(
        uint[] message,
        int option,
        uint send,
        uint receive,
        uint receiveName,
        uint timeout,
        uint notify
    );
#pragma warning restore SYSLIB1054
}
