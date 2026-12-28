// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Selector;

namespace E2E.MobileExperimental.Tests.Selector;

/// <summary><c>describe('term rules')</c> of <c>packages/mobile-experimental/tests/unit/selector.test.ts</c>.</summary>
public sealed class TermRulesTests
{
    private static readonly Rect s_rect = new(0, 100, 200, 40);

    private static readonly Node[] s_androidForm =
    [
        new("android.widget.FrameLayout")
        {
            Depth = 0,
            Hittable = false,
            Rect = new Rect(0, 0, 400, 800),
        },
        new("android.widget.EditText")
        {
            Depth = 1,
            Identifier = "email",
            Hittable = false,
            Rect = s_rect,
        },
        new("android.widget.EditText")
        {
            Depth = 1,
            Identifier = "locked",
            Enabled = false,
            Hittable = false,
            Rect = s_rect,
        },
        new("android.widget.Button")
        {
            Depth = 1,
            Identifier = "Submit",
            Label = "Submit",
            Hittable = true,
            Rect = s_rect,
        },
        new("android.view.View")
        {
            Depth = 1,
            Identifier = "spacer",
            Rect = new Rect(0, 0, 0, 0),
        },
    ];

    [Fact]
    public void Reads_editable_as_a_fillable_type_that_is_enabled()
    {
        Assert.Equal(["email"], Ids("editable"));
        Assert.DoesNotContain("email", Ids("editable=false"));
    }

    [Fact]
    public void Reads_visible_as_hittable_or_a_non_empty_frame()
    {
        Assert.Equal(["spacer"], Ids("hidden"));
        Assert.Equal([null, "email", "locked", "Submit"], Ids("visible"));
    }

    [Fact]
    public void Matches_hittable_only_on_a_node_that_reports_it() => Assert.Equal(["Submit"], Ids("hittable"));

    [Fact]
    public void Matches_every_term_of_an_alternative_and_enabled_by_the_node_flag()
    {
        Assert.Equal(["locked"], Ids("enabled=false"));
        Assert.Equal(["email"], Ids("role=text-field enabled=true"));
    }

    private static IEnumerable<string?> Ids(string selector) =>
        Subject
            .CompileSelector(selector, Platform.Android)(Project(s_androidForm).Index)
            .Select(entry => entry.Raw.Identifier);
}
