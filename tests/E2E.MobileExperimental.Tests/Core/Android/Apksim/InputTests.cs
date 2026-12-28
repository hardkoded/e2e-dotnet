// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>tests</c> of <c>android/apksim/input.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class InputTests
{
    [FactUnix]
    public void A_line_end_is_a_key_and_a_slow_text_goes_out_by_characters()
    {
        static IEnumerable<string> Shown(string text, bool slow) =>
            ApksimSession.Pieces(text, slow).Select(piece => piece ?? "<enter>");
        Assert.Equal(["a b", "<enter>", "c", "<enter>"], Shown("a b\r\nc\n", false));
        Assert.Equal(["z", "ż", "👋"], Shown("zż👋", true));
        Assert.Empty(ApksimSession.Pieces("", false));
    }

    [FactUnix]
    public void A_masked_field_is_whole_when_it_has_as_many_signs()
    {
        Assert.True(ApksimSession.IsWhole("•••", "abc") && ApksimSession.IsWhole("abc", "abc"));
        Assert.False(ApksimSession.IsWhole("••", "abc"));
        Assert.False(ApksimSession.IsWhole("", "abc"));
        Assert.False(ApksimSession.IsWhole("ab", "abc"));
        Assert.True(ApksimSession.IsWhole("123-456", "123456"));
        Assert.False(ApksimSession.IsWhole("123-456", "12345678"));
    }

    [FactUnix]
    public void A_cleared_field_is_whole_only_when_it_is_empty()
    {
        Assert.True(ApksimSession.IsWhole("", ""));
        Assert.All((string[])["abc", "-", "•••"], left => Assert.False(ApksimSession.IsWhole(left, "")));
    }
}
