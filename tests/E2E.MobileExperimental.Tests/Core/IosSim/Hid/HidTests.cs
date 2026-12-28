// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Hid;

/// <summary>Upstream's <c>ios_sim/hid.rs</c> tests.</summary>
public sealed class HidTests
{
    private const uint SendRightKind = 0;
    private const uint ReceiveRightKind = 1;
    private const uint MakeSend = 20;

    private static readonly ViewportSize s_screen = new(390, 844);

    private static Point At(double x, double y) => new(x, y);

    private static uint Word(Message message, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(message.Bytes.AsSpan(offset));

    private static double Float(Message message, int offset) =>
        BinaryPrimitives.ReadDoubleLittleEndian(message.Bytes.AsSpan(offset));

    [Fact]
    public void a_touch_is_a_hand_and_a_finger_at_a_share_of_the_screen()
    {
        var message = Message.Touch(At(0.25, 0.75), Phase.Down, Edge.None, 0x1_0000_0002);
        Assert.Equal(0x160u, message.Address(0xabc, 2));
        Assert.Equal(
            (0x160u, 0xabcu, 0xa0u, (byte)2),
            (Word(message, 0x04), Word(message, 0x08), Word(message, 0x18), message.Bytes[0x1c])
        );
        var (hand, finger) = (Message.Header, Message.Header + Message.Payload);
        foreach (var part in new[] { hand, finger })
        {
            // An event and its time.
            Assert.Equal((0x0bu, 2u, 1u), (Word(message, part), Word(message, part + 4), Word(message, part + 8)));
            Assert.Equal((0.25, 0.75), (Float(message, part + 0x1c), Float(message, part + 0x24)));
            // It touches.
            Assert.Equal(
                (3u, 1u, 1u),
                (Word(message, part + 0x18), Word(message, part + 0x44), Word(message, part + 0x48))
            );
        }

        Assert.Equal((0x0040_0002u, 1u), (Word(message, hand + 0x10), Word(message, finger + 0x10)));
        // A finger alone has a size.
        Assert.Equal((0.0, 1.5), (Float(message, hand + 0x58), Float(message, finger + 0x58)));
    }

    [Fact]
    public void a_move_and_a_lift_differ_from_a_touch_in_their_mask_and_state()
    {
        static (uint, uint) State(Phase phase, Edge edge)
        {
            var message = Message.Touch(At(0.5, 0.5), phase, edge, 1);
            return (Word(message, Message.Header + 0x18), Word(message, Message.Header + 0x44));
        }

        Assert.Equal((4u, 1u), State(Phase.Move, Edge.None));
        Assert.Equal((3u, 0u), State(Phase.Up, Edge.None));
        Assert.Equal((0x0104_0004u, 1u), State(Phase.Move, Edge.Bottom));
    }

    [Fact]
    public void keys_and_buttons_name_their_page_usage_and_direction()
    {
        var key = Message.Key(0x04, true, 1);
        Assert.Equal(0xc0u, key.Address(1, 1));
        static uint[] Fields(Message message) =>
            [.. new[] { 0x10, 0x14, 0x18, 0x1c, 0x20, 0x24 }.Select(offset => Word(message, Message.Header + offset))];
        Assert.Equal([0x2710u, 1, 0x64, 0x04, 0xcd, 0], Fields(key));
        Assert.Equal([0x2711u, 2, 0x33, 0x40, 0, 0x0c], Fields(Message.OfUsage(CoreHid.Home, false, 1)));
        var select = CoreHid.RemoteUsage(RemoteKey.Select);
        Assert.NotNull(select);
        Assert.Equal([0x2711u, 1, 0x33, 0x89, 0, 0x01], Fields(Message.OfUsage(select.Value, true, 1)));
    }

    [Fact]
    public void a_hardware_keyboard_selects_all_with_one_command()
    {
        Assert.Single(CoreHid.Selecting(true)); // a web page loses the second of two
        // Nothing takes Command+A without one.
        Assert.All(CoreHid.Selecting(false), chord => Assert.NotEqual(0x04u, chord.Usage));
    }

    [Fact]
    public void every_printable_ascii_character_has_a_key_of_its_own()
    {
        var keys = Enumerable
            .Range(' ', '~' - ' ' + 1)
            .Select(character => CoreHid.UsKey(new Rune(character)))
            .ToList();
        Assert.All(keys, key => Assert.NotNull(key));
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(
            [(0x04u, true), (0x27u, false), (0x27u, true), (0x33u, false), (0x38u, true)],
            "A0);?".EnumerateRunes().Select(rune => CoreHid.UsKey(rune)!.Value)
        );
        Assert.All("é\0😀".EnumerateRunes(), rune => Assert.Null(CoreHid.UsKey(rune)));
    }

    [Fact]
    public void a_point_turns_back_to_the_upright_screen()
    {
        var screen = new ViewportSize(390, 844);
        Point Turned(Orientation orientation) => CoreHid.Upright(new Point(100, 30), orientation, screen);
        Assert.Equal(new Point(100, 30), Turned(Orientation.Portrait));
        Assert.Equal(new Point(290, 814), Turned(Orientation.PortraitUpsideDown));
        Assert.Equal(new Point(360, 100), Turned(Orientation.LandscapeLeft));
        Assert.Equal(new Point(30, 744), Turned(Orientation.LandscapeRight));
    }

    [FactMac]
    public void a_send_right_is_given_back_when_its_message_failed_too()
    {
        var task = CoreHid.TaskSelf();
        uint Refs(uint port)
        {
            Assert.Equal(0, mach_port_get_refs(task, port, SendRightKind, out var refs));
            return refs;
        }

        Assert.Equal(0, mach_port_allocate(task, ReceiveRightKind, out var name));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(0, mach_port_insert_right(task, name, name, MakeSend));
        }

        Assert.Equal(2u, Refs(name));
        static void Failing(uint name)
        {
            using var port = new SendRight(name);
            throw new DriverFailureException(DriverFailure.Engine($"{port.Name} took no message"));
        }

        Assert.Throws<DriverFailureException>(() => Failing(name));
        Assert.Equal(1u, Refs(name));
        using var owned = new SendRight(name);
        Assert.Equal(name, owned.IntoName());
        owned.Dispose();
        Assert.Equal(1u, Refs(name)); // its new owner has it
        _ = mach_port_mod_refs(task, name, ReceiveRightKind, -1);
    }

    [Fact]
    public void a_slowed_finger_goes_all_the_way_and_stops()
    {
        Assert.Equal((0.0, 1.0), (CoreHid.Slowed(0.0), CoreHid.Slowed(1.0)));
        var steps = Enumerable
            .Range(0, 50)
            .Select(at => CoreHid.Slowed((at + 1) / 50.0) - CoreHid.Slowed(at / 50.0))
            .ToList();
        Assert.All(steps, step => Assert.True(step > 0));
        Assert.True(steps[49] < steps[0] / 20.0, string.Join(", ", steps));
    }

    [Fact]
    public void a_pause_in_drawing_tells_of_a_stall_unless_the_finger_hardly_moved()
    {
        static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);
        // Half a screen in the time of a step. The list still has 12 points to go in the last 60 ms.
        Assert.True(CoreHid.OutranCreep(400, Ms(400), Ms(200), Ms(60)));
        Assert.True(CoreHid.OutranCreep(400, Ms(400), Ms(400), Ms(60)));
        // The end of a slow swipe is less than a pixel in that time, and its middle is not.
        Assert.False(CoreHid.OutranCreep(300, Ms(2000), Ms(2000), Ms(60)));
        Assert.True(CoreHid.OutranCreep(300, Ms(2000), Ms(1000), Ms(60)));
        // One that was held up since it was fast has all of that to catch up on.
        Assert.True(CoreHid.OutranCreep(300, Ms(2000), Ms(2000), Ms(600)));
    }

    [Fact]
    public void only_a_swipe_that_comes_in_from_an_edge_is_an_edge_swipe()
    {
        static Edge EdgeOf(Point from, Point to) => CoreHid.EdgeOf(from, to, s_screen);
        Assert.Equal(Edge.Bottom, EdgeOf(At(195, 843), At(195, 300)));
        Assert.Equal(Edge.Top, EdgeOf(At(195, 2), At(195, 300)));
        Assert.Equal(Edge.Left, EdgeOf(At(1, 400), At(300, 410)));
        Assert.Equal(Edge.Right, EdgeOf(At(389, 400), At(100, 400)));
        // Along an edge, out of the screen, or from inside it.
        Assert.Equal(Edge.None, EdgeOf(At(1, 700), At(1, 200)));
        Assert.Equal(Edge.None, EdgeOf(At(195, 843), At(195, 844)));
        Assert.Equal(Edge.None, EdgeOf(At(195, 700), At(195, 300)));
    }

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_allocate(uint task, uint right, out uint name);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_insert_right(uint task, uint name, uint port, uint kind);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_get_refs(uint task, uint name, uint right, out uint refs);

    [DllImport("/usr/lib/libSystem.B.dylib")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int mach_port_mod_refs(uint task, uint name, uint right, int change);
#pragma warning restore SYSLIB1054
}
