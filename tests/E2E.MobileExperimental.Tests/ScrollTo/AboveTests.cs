// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.ScrollTo;

namespace E2E.MobileExperimental.Tests.ScrollTo;

/// <summary><c>describe('above')</c> of <c>packages/mobile-experimental/tests/unit/scroll-to.test.ts</c>.</summary>
public sealed class AboveTests
{
    [Fact]
    public void Cuts_the_region_off_at_the_keyboard_and_leaves_it_whole_with_none_or_one_below_it()
    {
        var region = new Rect(0, 100, 400, 800);
        Assert.Equal(region with { Height = 400 }, Subject.Above(region, 500));
        Assert.Equal(region, Subject.Above(region, null));
        Assert.Equal(region, Subject.Above(region, 1_000));
    }
}
