// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.ScrollTo;

namespace E2E.MobileExperimental.Tests.ScrollTo;

/// <summary><c>describe('regionSignature')</c> of <c>packages/mobile-experimental/tests/unit/scroll-to.test.ts</c>.</summary>
public sealed class RegionSignatureTests
{
    [Fact]
    public void Changes_when_a_row_in_the_region_moves_and_not_when_only_a_row_outside_it_does()
    {
        var region = new Rect(0, 100, 390, 400);
        var before = Signature(region, Row("A", 120), Row("Outside", 600));
        Assert.Equal(before, Signature(region, Row("A", 120), Row("Outside", 640)));
        Assert.NotEqual(before, Signature(region, Row("A", 90), Row("Outside", 600)));
    }

    [Fact]
    public void Tells_apart_pages_of_a_gallery_that_differ_only_in_their_test_id()
    {
        var region = new Rect(0, 0, 390, 844);
        static Node Page(string identifier) => Row("Photo", 100, "Image") with { Identifier = identifier };
        Assert.NotEqual(Signature(region, Page("photo-1")), Signature(region, Page("photo-2")));
    }

    [Fact]
    public void Leaves_out_a_spinner_which_turns_on_its_own_and_rounds_boxes_to_whole_points()
    {
        var region = new Rect(0, 0, 390, 844);
        var baseline = Signature(region, Row("A", 120));
        Assert.Equal(baseline, Signature(region, Row("A", 120.3), Row("Loading", 300, "ActivityIndicator")));
    }

    private static string Signature(Rect region, params Node[] nodes) =>
        Subject.RegionSignature(Project(nodes).Index, region);

    private static Node Row(string label, double y, string role = "Cell") =>
        new(role)
        {
            Depth = 0,
            Label = label,
            Rect = new Rect(0, y, 390, 44),
        };
}
