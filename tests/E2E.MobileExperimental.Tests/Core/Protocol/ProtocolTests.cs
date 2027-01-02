// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.Artifacts;
using CoreProtocol = E2E.MobileExperimental.Core.Android.Protocol;
using CoreRange = E2E.MobileExperimental.Core.Android.Range;
using CoreTree = E2E.MobileExperimental.Core.Android.Tree;
using DriverFailureException = E2E.MobileExperimental.Core.DriverFailureException;

namespace E2E.MobileExperimental.Tests.Core.Protocol;

/// <summary>Writes what the Java side writes.</summary>
internal sealed class Wire
{
    private readonly List<byte> _bytes = [];

    public byte[] Bytes => [.. _bytes];

    public Wire Int(int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        _bytes.AddRange(bytes);
        return this;
    }

    public Wire Byte(byte value)
    {
        _bytes.Add(value);
        return this;
    }

    public Wire Short(ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        _bytes.AddRange(bytes);
        return this;
    }

    public Wire Text(string value)
    {
        var encoded = Encoding.UTF8.GetBytes(value);
        Short(Reader.New).Int(encoded.Length);
        _bytes.AddRange(encoded);
        return this;
    }

    public Wire Ints(params int[] values)
    {
        foreach (var value in values)
        {
            Int(value);
        }

        return this;
    }

    public Wire Nulls(int count)
    {
        for (var at = 0; at < count; at++)
        {
            Short(Reader.Null);
        }

        return this;
    }
}

/// <summary>Upstream's <c>android/protocol/tests.rs</c>.</summary>
public sealed class ProtocolTests
{
    [Fact]
    public void A_request_is_length_id_operation_and_arguments()
    {
        var arguments = new Arguments().Int(-2).Float(1.5).Flag(true).Text("é");
        byte[] expected = [0, 0, 0, 16, 0, 0, 1, 2, 9, 255, 255, 255, 254, 0x3f, 0xc0, 0, 0, 1, .. "é"u8];
        Assert.Equal(expected, CoreProtocol.Request(0x102, Operation.SetText, arguments));
    }

    [Fact]
    public void A_reply_is_read_once_all_of_it_arrived()
    {
        byte[] whole = [0, 0, 0, 8, 0, 0, 0, 5, 3, 1, .. "no"u8, 0, 0];
        for (var part = 0; part < 12; part++)
        {
            Assert.Null(CoreProtocol.Reply(whole.AsSpan(0, part)));
        }

        var refused = new Reply(5, true, null, (Refusal.NoField, "no"));
        Assert.Equal((refused, 12), CoreProtocol.Reply(whole));
        // A length no reply has.
        Assert.Throws<DriverFailureException>(() => CoreProtocol.Reply([0xff, 0xff, 0xff, 0xff]));
    }

    /// <summary>
    /// Two windows: one whose root has two children, the second with text the first already sent, and one that did not answer.
    /// </summary>
    private static byte[] Tree()
    {
        static Wire Node(Wire wire, uint bits, params int[] bounds) =>
            wire.Int((int)bits).Int(-2).Ints(bounds).Short(0);

        var wire = new Wire().Ints(1080, 2400, 420, 0).Int(12).Int(-1).Byte(1).Short(2);
        wire.Int(7).Byte(1).Byte(1).Int(3).Ints(0, 0, 1080, 2400).Ints(0, 0, 1080, 2400).Text("App").Byte(1);
        Node(wire, Bits.Visible, 0, 0, 1080, 2400).Text("android.view.View").Text("dev.app").Nulls(4).Short(2);
        Node(wire, Bits.Visible | Bits.Extras, 0, 0, 10, 10).Short(1).Short(2).Nulls(1).Text("Zażółć").Nulls(2);
        wire.Nulls(1).Text("on").Byte(1).Text("Archive").Short(0);
        Node(wire, 0, 0, 10, 10, 20).Short(1).Short(2).Nulls(1).Short(3).Nulls(2).Short(0);
        return wire.Int(8).Byte(3).Byte(0).Int(4).Ints(0, 0, 1080, 63).Ints(0, 0, 0, 0).Nulls(1).Byte(0).Bytes;
    }

    [Fact]
    public void A_tree_is_read_with_its_depths_and_repeated_strings()
    {
        var reader = new Reader(Tree());
        CoreTree tree = reader.Tree();
        Assert.True(reader.Bytes.IsEmpty);
        Assert.Equal((12u, null, true), (tree.QuietMs, tree.UnseenMs, tree.ContentHidden));
        Assert.Equal(2, tree.Windows.Count);
        var (app, silent) = (tree.Windows[0], tree.Windows[1]);
        Assert.Equal((7, true, "App", 0), (app.Id, app.Active, app.Title, silent.Nodes.Count));
        var read = app.Nodes.Select(node => (node.Depth, node.Class, node.Package, node.Text));
        var (view, package) = ("android.view.View", "dev.app");
        Assert.Equal([(0u, view, package, null), (1u, view, package, "Zażółć"), (1u, view, package, "Zażółć")], read);
        Assert.Equal(0xffff_fffeu, app.Nodes[2].View);
        Assert.Equal("on", app.Nodes[1].State);
        Assert.Equal(["Archive"], app.Nodes[1].Actions);
    }

    [Fact]
    public void A_node_with_a_range_is_read_with_it()
    {
        var wire = new Wire().Ints(1080, 2400, 420, 0).Int(-1).Int(-1).Byte(0).Short(1);
        wire.Int(7).Byte(1).Byte(1).Int(0).Ints(0, 0, 1080, 2400).Ints(0, 0, 1080, 2400).Nulls(1).Byte(1);
        wire.Int((int)(Bits.Visible | Bits.Range)).Int(1).Ints(0, 0, 10, 10).Short(0).Nulls(6);
        foreach (var value in new[] { 1.0f, 5.0f, 4.5f })
        {
            wire.Int(BitConverter.SingleToInt32Bits(value));
        }

        wire.Short(0);
        var reader = new Reader(wire.Bytes);
        CoreTree tree = reader.Tree();
        Assert.True(reader.Bytes.IsEmpty);
        Assert.Equal(new CoreRange(1.0f, 5.0f, 4.5f), tree.Windows[0].Nodes[0].Range);
    }

    [Fact]
    public void An_answer_cut_off_anywhere_is_an_error()
    {
        var bytes = Tree();
        for (var length = 0; length < bytes.Length; length++)
        {
            var reader = new Reader(bytes.AsMemory(0, length));
            Assert.Throws<DriverFailureException>(() => reader.Tree());
        }

        // A string that was never sent.
        Assert.Throws<DriverFailureException>(() => new Reader(new byte[] { 0, 9 }).Text());
    }

    /// <summary>The constants of <c>Core.java</c> and <c>Refusal.java</c>, which nothing else compares with these.</summary>
    [Fact]
    public void Both_sides_number_the_operations_and_refusals_alike()
    {
        static string Read(string file) =>
            File.ReadAllText(
                Path.Combine(ArtifactsTests.AndroidServerDirectory(), "java", "dev", "e2e", "android", file)
            );
        static byte Number(string source, string name)
        {
            var found = source.IndexOf($" {name} = ", StringComparison.Ordinal);
            Assert.True(found >= 0, $"{name} is not in the Java source");
            var from = found + name.Length + 4;
            return byte.Parse(
                string.Concat(source.Skip(from).TakeWhile(char.IsAsciiDigit)),
                CultureInfo.InvariantCulture
            );
        }

        var core = Read("Core.java");
        (string Name, Operation Operation)[] operations =
        [
            ("HELLO", Operation.Hello),
            ("TREE", Operation.Tree),
            ("TOUCH", Operation.Touch),
            ("DRAG", Operation.Drag),
            ("HOVER", Operation.Hover),
            ("KEY", Operation.Key),
            ("TYPE", Operation.Type),
            ("FOCUS", Operation.Focus),
            ("SET_TEXT", Operation.SetText),
            ("PASTE", Operation.Paste),
            ("SHOT", Operation.Shot),
            ("SETTLE", Operation.Settle),
            ("CLIP_GET", Operation.ReadClipboard),
            ("CLIP_SET", Operation.WriteClipboard),
            ("LOCK_STATE", Operation.LockState),
            ("LOCALE_GET", Operation.ReadLocale),
            ("LOCALE_SET", Operation.WriteLocale),
            ("FOREGROUND", Operation.Foreground),
            ("APP", Operation.App),
            ("APPS", Operation.Apps),
            ("PERMISSIONS", Operation.Permissions),
            ("KEYBOARD", Operation.Keyboard),
            ("NEWEST_APP", Operation.NewestApp),
        ];
        foreach (var (name, operation) in operations)
        {
            Assert.Equal((name, (byte)operation), (name, Number(core, name)));
        }

        var refusal = Read("Refusal.java");
        (string Name, Refusal Refusal)[] refusals =
        [
            ("FAILED", Refusal.Failed),
            ("NOT_INSTALLED", Refusal.NotInstalled),
            ("NO_FIELD", Refusal.NoField),
            ("TEXT_REFUSED", Refusal.TextRefused),
            ("UNSPELLABLE", Refusal.Unspellable),
        ];
        foreach (var (name, expected) in refusals)
        {
            Assert.Equal((name, expected), (name, Refusal.FromStatus(Number(refusal, name))));
        }
    }

    /// <summary>The bits of <c>Tree.java</c>, which nothing else compares with these.</summary>
    [Fact]
    public void Both_sides_number_the_bits_of_a_node_alike()
    {
        var source = File.ReadAllText(
            Path.Combine(ArtifactsTests.AndroidServerDirectory(), "java", "dev", "e2e", "android", "Tree.java")
        );
        uint Bit(string name)
        {
            var found = source.IndexOf($" {name} = 1", StringComparison.Ordinal);
            Assert.True(found >= 0, $"{name} is not in the Java source");
            var rest = source[(found + name.Length + 5)..];
            var shift = rest.StartsWith(" << ", StringComparison.Ordinal)
                ? string.Concat(rest.Skip(4).TakeWhile(char.IsAsciiDigit))
                : "";
            return 1u << (shift.Length == 0 ? 0 : int.Parse(shift, CultureInfo.InvariantCulture));
        }

        (string Name, uint Expected)[] named =
        [
            ("CLICKABLE", Bits.Clickable),
            ("ENABLED", Bits.Enabled),
            ("FOCUSED", Bits.Focused),
            ("CHECKABLE", Bits.Checkable),
            ("CHECKED", Bits.Checked),
            ("SELECTED", Bits.Selected),
            ("PASSWORD", Bits.Password),
            ("EDITABLE", Bits.Editable),
            ("VISIBLE", Bits.Visible),
            ("SCROLLABLE", Bits.Scrollable),
            ("LONG_CLICKABLE", Bits.LongClickable),
            ("HEADING", Bits.Heading),
            ("HINT_SHOWING", Bits.HintShowing),
            ("FOCUSABLE", Bits.Focusable),
            ("MORE_ABOVE", Bits.MoreAbove),
            ("MORE_BELOW", Bits.MoreBelow),
            ("PARTIAL", Bits.Partial),
            ("EXTRAS", Bits.Extras),
            ("MIXED", Bits.Mixed),
            ("EXPANDED", Bits.Expanded),
            ("COLLAPSED", Bits.Collapsed),
            ("RANGE", Bits.Range),
        ];
        foreach (var (name, expected) in named)
        {
            Assert.Equal((name, expected), (name, Bit(name)));
        }
    }
}
