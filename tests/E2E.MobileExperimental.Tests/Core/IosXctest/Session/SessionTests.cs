// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreSession = E2E.MobileExperimental.Core.IosXctest.Session;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Session;

/// <summary>Upstream's <c>ios_xctest/session.rs</c> tests.</summary>
public sealed class SessionTests
{
    [Fact]
    public void Long_text_is_split_after_a_space_and_loses_nothing()
    {
        Assert.Equal(["one ", "two ", "three"], CoreSession.SplitText("one two three", 5));
        Assert.Equal(["abc", "def", "gh"], CoreSession.SplitText("abcdefgh", 3));
        const string Family = "ab \U0001F469\u200d\U0001F469\u200d\U0001F467";
        Assert.Equal(["ab ", Family[3..]], CoreSession.SplitText(Family, 6));
        Assert.Empty(CoreSession.SplitText("", 5));
    }

    [Fact]
    public void An_alert_is_answered_by_its_labels_and_then_by_its_layout()
    {
        static (int?, int?) Both(params string[] labels) =>
            (CoreSession.Answer(labels, AlertAction.Accept), CoreSession.Answer(labels, AlertAction.Dismiss));
        // The one a simulator's driver presses as well.
        Assert.Equal((1, 2), Both("Allow Once", "Allow While Using App", "Don\u2019t Allow"));
        Assert.Equal((0, 0), Both("OK"));
        // Labels in a language it does not know.
        Assert.Equal((1, 0), Both("Abbrechen", "Weiter"));
        Assert.Equal((0, 2), Both("Eins", "Zwei", "Abbrechen"));
        Assert.Equal((null, null), Both());
    }

    [Fact]
    public void A_field_keeps_old_text_only_when_its_end_is_still_there()
    {
        static Typed Compare(string now, string old, string text) => CoreSession.Compare(now, old, text);
        Assert.Equal(
            [Typed.KeptOld, Typed.KeptOld],
            [Compare("newtext", "old text", "new"), Compare("old", "old", "new")]
        );
        Assert.Equal(
            [Typed.Whole, Typed.Whole, Typed.Whole],
            [Compare("new", "old", "new"), Compare("", "old", "new\n"), Compare("new", "", "new\n")]
        );
        // The field dropped every key.
        Assert.Equal([Typed.Nothing, Typed.Nothing], [Compare("", "old", "new"), Compare("", "", "123")]);
        // The app formats what was typed.
        Assert.Equal(Typed.Whole, Compare("(555) 123", "777", "555123"));
        Assert.Equal(
            (Typed.LostKeys, Typed.Start("test")),
            (Compare("tster", "", "tester"), Compare("test", "", "tester"))
        );
        Assert.Equal(Typed.Unsure("ada"), Compare("ada", "", "Ada"));
    }

    [Fact]
    public void The_size_of_an_image_is_in_its_header()
    {
        var png = new byte[24];
        ((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13]).CopyTo(png);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), 1206);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), 2622);
        Assert.Equal((1206u, 2622u), CoreSession.ImageSize(png));
        byte[] jpeg =
        [
            0xff,
            0xd8,
            0xff,
            0xe0,
            0,
            4,
            (byte)'a',
            (byte)'b',
            0xff,
            0xc0,
            0,
            0x11,
            8,
            0x0a,
            0x3e,
            0x04,
            0xb6,
            3,
        ];
        Assert.Equal((1206u, 2622u), CoreSession.ImageSize(jpeg));
        Assert.Null(CoreSession.ImageSize(jpeg.AsSpan(0, 12)));
        Assert.Null(CoreSession.ImageSize([]));
    }
}
