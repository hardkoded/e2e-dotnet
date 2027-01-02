// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

// The frames between the driver and its server on the device. `AndroidServer/java/dev/e2e/android/Core.java` is the other
// side, and both ends ship in one build, so the format carries no version. Upstream's `android/protocol.rs`.

/// <summary>What the server is asked to do.</summary>
internal enum Operation : byte
{
    Hello = 1,
    Tree = 2,
    Touch = 3,
    Drag = 4,
    Hover = 5,
    Key = 6,
    Type = 7,
    Focus = 8,
    SetText = 9,
    Paste = 10,
    Shot = 11,
    Settle = 12,
    ReadClipboard = 13,
    WriteClipboard = 14,
    LockState = 15,
    ReadLocale = 16,
    WriteLocale = 17,
    Foreground = 18,
    App = 19,
    Apps = 20,
    Permissions = 21,
    Keyboard = 22,
    NewestApp = 23,
    Bind = 24,
}

/// <summary>The status of a refusal, when it is one the driver acts on.</summary>
internal enum Refusal
{
    Failed,
    NotInstalled,
    NoField,
    TextRefused,
    Unspellable,
}

/// <summary>The methods of upstream's <c>Refusal</c>.</summary>
internal static class RefusalMethods
{
    extension(Refusal refusal)
    {
        public static Refusal FromStatus(byte status) =>
            status switch
            {
                2 => Refusal.NotInstalled,
                3 => Refusal.NoField,
                4 => Refusal.TextRefused,
                5 => Refusal.Unspellable,
                _ => Refusal.Failed,
            };

        public DriverErrorCode Code() =>
            refusal switch
            {
                Refusal.NotInstalled => DriverErrorCode.AppNotInstalled,
                Refusal.NoField or Refusal.TextRefused => DriverErrorCode.ElementNotActionable,
                _ => DriverErrorCode.EngineFailure,
            };
    }
}

/// <summary>The arguments of a request, in network byte order.</summary>
internal sealed class Arguments
{
    private readonly List<byte> _bytes = [];

    /// <summary>The arguments as they go out. .NET-only: the field of upstream's tuple struct.</summary>
    public IReadOnlyList<byte> Bytes => _bytes;

    public Arguments Int(int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Milliseconds, or a count, capped where Java's <c>int</c> ends.</summary>
    public Arguments Count(uint value) => Int((int)Math.Min(value, int.MaxValue));

    public Arguments Float(double value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteSingleBigEndian(bytes, (float)value);
        _bytes.AddRange(bytes);
        return this;
    }

    public Arguments Flag(bool value)
    {
        _bytes.Add(value ? (byte)1 : (byte)0);
        return this;
    }

    /// <summary>Text runs to the end of the request, so it comes last.</summary>
    public Arguments Text(string value)
    {
        _bytes.AddRange(Encoding.UTF8.GetBytes(value));
        return this;
    }
}

/// <summary>A reply holds <see cref="Answer"/> when the operation succeeded, and <see cref="Refused"/> when it did not.</summary>
/// <param name="Id">The id of the request.</param>
/// <param name="Delivered">Input reached the device, whether or not the operation succeeded.</param>
/// <param name="Answer">The <c>Ok</c> side of upstream's <c>outcome</c>.</param>
/// <param name="Refused">The <c>Err</c> side of upstream's <c>outcome</c>.</param>
internal sealed record Reply(uint Id, bool Delivered, byte[]? Answer, (Refusal Refusal, string Message)? Refused)
{
    public bool Equals(Reply? other) =>
        other is not null
        && Id == other.Id
        && Delivered == other.Delivered
        && Refused == other.Refused
        && (
            Answer is null
                ? other.Answer is null
                : other.Answer is not null && Answer.AsSpan().SequenceEqual(other.Answer)
        );

    public override int GetHashCode() => HashCode.Combine(Id, Delivered, Refused, Answer?.Length);
}

/// <summary>The free functions of upstream's <c>android/protocol.rs</c>.</summary>
internal static class Protocol
{
    /// <summary>Larger than any uncompressed screen is as a PNG.</summary>
    private const int MostReply = 256 << 20;

    /// <summary>Length, id, operation, arguments. The length counts what follows it.</summary>
    public static byte[] Request(uint id, Operation operation, Arguments arguments)
    {
        var payload = arguments.Bytes;
        var frame = new byte[9 + payload.Count];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)payload.Count + 5);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), id);
        frame[8] = (byte)operation;
        for (var at = 0; at < payload.Count; at++)
        {
            frame[9 + at] = payload[at];
        }

        return frame;
    }

    /// <summary>The first whole reply of <paramref name="bytes"/>, and how many bytes it took.</summary>
    public static (Reply Reply, int Length)? Reply(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4)
        {
            return null;
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(bytes);
        if (length is < 6 or > MostReply)
        {
            throw new DriverFailureException(
                DriverFailure.Engine($"the server on the device sent a frame of {length} bytes")
            );
        }

        var rest = bytes[4..];
        if (rest.Length < (int)length)
        {
            return null;
        }

        var frame = rest[..(int)length];
        var id = BinaryPrimitives.ReadUInt32BigEndian(frame);
        var (status, delivered) = (frame[4], frame[5] != 0);
        var answer = frame[6..];
        var reply =
            status == 0
                ? new Reply(id, delivered, answer.ToArray(), null)
                : new Reply(id, delivered, null, (Refusal.FromStatus(status), Encoding.UTF8.GetString(answer)));
        return (reply, 4 + (int)length);
    }
}

/// <summary>Screen pixels.</summary>
internal readonly record struct Bounds(int Left, int Top, int Right, int Bottom);

/// <summary>The default display as the user sees it, so its size turns with it.</summary>
/// <param name="Width">Pixels.</param>
/// <param name="Height">Pixels.</param>
/// <param name="DensityDpi">Dots per inch.</param>
/// <param name="Rotation">Quarter turns from the device's natural orientation, as <c>Surface.ROTATION_*</c> counts them.</param>
internal readonly record struct Display(int Width, int Height, int DensityDpi, int Rotation);

internal sealed record Hello(
    uint Sdk,
    string Release,
    string Model,
    string Characteristics,
    string? Avd,
    string? FactoryLocale,
    string Hosting,
    Display Display
);

internal sealed record Window
{
    public int Id { get; init; }

    /// <summary>An <c>AccessibilityWindowInfo.TYPE_*</c>.</summary>
    public byte Kind { get; init; }

    public bool Active { get; init; }

    /// <summary>Windows with a higher one are in front.</summary>
    public int Layer { get; init; }

    public Bounds Bounds { get; init; }

    /// <summary>The box of what takes touches, which a window can keep smaller than itself.</summary>
    public Bounds Touchable { get; init; }

    public string? Title { get; init; }

    /// <summary>Depth first; empty when the window's app did not answer.</summary>
    public IReadOnlyList<Node> Nodes { get; init; } = [];
}

internal sealed record Node
{
    public uint Depth { get; init; }

    public uint Bits { get; init; }

    /// <summary>The same for as long as the view behind the node lives.</summary>
    public uint View { get; init; }

    public Bounds Bounds { get; init; }

    /// <summary>The place among its siblings in which it is drawn, later ones over earlier ones.</summary>
    public ushort DrawingOrder { get; init; }

    public string? Class { get; init; }

    public string? Package { get; init; }

    public string? ResourceId { get; init; }

    public string? Text { get; init; }

    public string? Description { get; init; }

    public string? Hint { get; init; }

    public string? RoleDescription { get; init; }

    /// <summary>What the control says of itself in words, other than whether it is checked.</summary>
    public string? State { get; init; }

    public IReadOnlyList<string> Actions { get; init; } = [];

    public Range? Range { get; init; }

    public bool Has(uint bit) => (Bits & bit) != 0;
}

/// <summary>
/// Where a slider, a progress bar, or a rating stands, as <c>AccessibilityNodeInfo.RangeInfo</c> has it. Its methods,
/// upstream's <c>tree.rs</c>, are in <c>Tree.cs</c>.
/// </summary>
internal readonly partial record struct Range(float Min, float Max, float Current);

/// <summary>The bits of a node, as <c>Tree.java</c> sets them.</summary>
internal static class Bits
{
    public const uint Clickable = 1;
    public const uint Enabled = 1 << 1;
    public const uint Focused = 1 << 2;
    public const uint Checkable = 1 << 3;
    public const uint Checked = 1 << 4;
    public const uint Selected = 1 << 5;
    public const uint Password = 1 << 6;
    public const uint Editable = 1 << 7;
    public const uint Visible = 1 << 8;
    public const uint Scrollable = 1 << 9;
    public const uint LongClickable = 1 << 10;
    public const uint Heading = 1 << 11;
    public const uint HintShowing = 1 << 12;
    public const uint Focusable = 1 << 13;
    public const uint MoreAbove = 1 << 14;
    public const uint MoreBelow = 1 << 15;

    /// <summary>Children were left out.</summary>
    public const uint Partial = 1 << 16;
    public const uint Extras = 1 << 17;
    public const uint Mixed = 1 << 18;

    /// <summary>What the control opens is open.</summary>
    public const uint Expanded = 1 << 19;

    /// <summary>What the control opens is closed. A control that opens nothing has neither.</summary>
    public const uint Collapsed = 1 << 20;

    /// <summary>A range follows.</summary>
    public const uint Range = 1 << 21;
}

/// <summary>The screen as the server read it. Its meaning, upstream's <c>tree.rs</c>, is in <c>Tree.cs</c>.</summary>
/// <param name="Display">The default display.</param>
/// <param name="QuietMs">How long nothing was drawn and no input went out; null while nothing watches the screen.</param>
/// <param name="UnseenMs">
/// How long ago the picture last changed, when it did since the last input and frames may still come that look the same.
/// </param>
/// <param name="ContentHidden">A window forbids captures of itself (<c>FLAG_SECURE</c>).</param>
/// <param name="Windows">Every window.</param>
internal sealed partial record Tree(
    Display Display,
    uint? QuietMs,
    uint? UnseenMs,
    bool ContentHidden,
    IReadOnlyList<Window> Windows
);

internal readonly record struct Settled(bool IsSettled, uint Frames);

/// <param name="Locked">The device is locked.</param>
/// <param name="Awake">The display is on.</param>
/// <param name="Credential">The lock asks for a PIN, a pattern, or a password.</param>
internal readonly record struct LockState(bool Locked, bool Awake, bool Credential);

internal sealed record Foreground(string? Package, string? Label, uint? Pid, bool IsHome);

internal sealed record App(string Package, string? Label, string? Version, bool System);

/// <summary>Reads the answers. A string that came before is an index into the ones already read.</summary>
internal sealed class Reader(ReadOnlyMemory<byte> bytes)
{
    internal const ushort Null = 0xffff;
    internal const ushort New = 0xfffe;
    private const int MostStrings = 0xfff0;

    private readonly List<string> _strings = [];

    /// <summary>What is not read yet.</summary>
    internal ReadOnlyMemory<byte> Bytes { get; private set; } = bytes;

    private ReadOnlySpan<byte> Take(long count)
    {
        if (count > Bytes.Length)
        {
            throw new DriverFailureException(
                DriverFailure.Engine("the server on the device sent an answer that ends early")
            );
        }

        var taken = Bytes.Span[..(int)count];
        Bytes = Bytes[(int)count..];
        return taken;
    }

    private byte Byte() => Take(1)[0];

    public bool Flag() => Byte() != 0;

    private ushort Short() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));

    public int Int() => BinaryPrimitives.ReadInt32BigEndian(Take(4));

    private uint Unsigned() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));

    private float Float() => BinaryPrimitives.ReadSingleBigEndian(Take(4));

    private Bounds Bounds() => new(Int(), Int(), Int(), Int());

    public string? Text()
    {
        var index = Short();
        switch (index)
        {
            case Null:
                return null;
            case New:
                var length = Unsigned();
                var text = Encoding.UTF8.GetString(Take(length));
                if (_strings.Count < MostStrings)
                {
                    _strings.Add(text);
                }

                return text;
            default:
                return index < _strings.Count
                    ? _strings[index]
                    : throw new DriverFailureException(
                        DriverFailure.Engine($"the server on the device named a string it never sent: {index}")
                    );
        }
    }

    /// <summary>A text that says something: an empty one counts as absent.</summary>
    private string? Filled() => Text() is { Length: > 0 } text ? text : null;

    private Display Display() => new(Int(), Int(), Int(), Int());

    private static uint UnsignedAbs(int value) => (uint)Math.Abs((long)value);

    private static uint? NotNegative(int value) => value >= 0 ? (uint)value : null;

    public Hello Hello() =>
        new(UnsignedAbs(Int()), Text() ?? "", Text() ?? "", Text() ?? "", Filled(), Filled(), Text() ?? "", Display());

    public Tree Tree()
    {
        var display = Display();
        var quietMs = NotNegative(Int());
        var unseenMs = NotNegative(Int());
        var contentHidden = Flag();
        var count = Short();
        var windows = new List<Window>();
        for (var at = 0; at < count; at++)
        {
            windows.Add(Window());
        }

        return new Tree(display, quietMs, unseenMs, contentHidden, windows);
    }

    private Window Window()
    {
        var window = new Window
        {
            Id = Int(),
            Kind = Byte(),
            Active = Flag(),
            Layer = Int(),
            Bounds = Bounds(),
            Touchable = Bounds(),
            Title = Filled(),
        };
        if (!Flag())
        {
            return window;
        }

        var nodes = new List<Node>();
        // The children still to come at each level, so a deep tree needs no deep stack.
        List<ushort> left = [1];
        while (left.Count > 0)
        {
            if (left[^1] == 0)
            {
                left.RemoveAt(left.Count - 1);
                continue;
            }

            left[^1]--;
            var (node, children) = Node((uint)left.Count - 1);
            nodes.Add(node);
            left.Add(children);
        }

        return window with
        {
            Nodes = nodes,
        };
    }

    private (Node Node, ushort Children) Node(uint depth)
    {
        var node = new Node
        {
            Depth = depth,
            Bits = Unsigned(),
            View = Unsigned(),
            Bounds = Bounds(),
            DrawingOrder = Short(),
            Class = Filled(),
            Package = Filled(),
            ResourceId = Filled(),
            Text = Filled(),
            Description = Filled(),
            Hint = Filled(),
        };
        if (node.Has(Android.Bits.Extras))
        {
            var roleDescription = Filled();
            var state = Filled();
            var actions = new List<string>();
            for (var count = Byte(); count > 0; count--)
            {
                if (Filled() is { } action)
                {
                    actions.Add(action);
                }
            }

            node = node with { RoleDescription = roleDescription, State = state, Actions = actions };
        }

        if (node.Has(Android.Bits.Range))
        {
            node = node with { Range = new Range(Float(), Float(), Float()) };
        }

        return (node, Short());
    }

    public Settled Settled() => new(Flag(), UnsignedAbs(Int()));

    public LockState LockState() => new(Flag(), Flag(), Flag());

    public Foreground Foreground()
    {
        var (package, label) = (Filled(), Filled());
        var pid = NotNegative(Int()) is { } found and not 0 ? found : (uint?)null;
        return new Foreground(package, label, pid, Flag());
    }

    public App App() => new(Text() ?? "", Filled(), Filled(), Flag());

    public List<T> List<T>(Func<Reader, T> read)
    {
        var count = Int();
        var items = new List<T>();
        for (var at = 0; at < count; at++)
        {
            items.Add(read(this));
        }

        return items;
    }

    /// <summary>The width and height that come before a picture, and the picture.</summary>
    public (uint Width, uint Height, ReadOnlyMemory<byte> Picture) Picture() =>
        (UnsignedAbs(Int()), UnsignedAbs(Int()), Bytes);
}
