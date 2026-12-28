// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.ScrollTo;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.ScrollTo;

/// <summary><c>describe('clipTo')</c> of <c>packages/mobile-experimental/tests/unit/scroll-to.test.ts</c>.</summary>
public sealed class ClipToTests
{
    [Fact]
    public void Keeps_the_part_of_a_box_on_the_screen_and_nothing_of_one_off_it()
    {
        var size = new ViewportSize(390, 844);
        Assert.Equal(new Rect(0, 700, 390, 144), Subject.ClipTo(new Rect(-10, 700, 420, 400), size));
        Assert.Equal(0, Subject.ClipTo(new Rect(0, 900, 390, 40), size).Height);
    }
}
