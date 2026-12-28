// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using static E2E.MobileExperimental.Tests.Locate.LocateHelpers;

namespace E2E.MobileExperimental.Tests.Locate;

/// <summary><c>describe('Android resource ids without their package')</c> of <c>packages/mobile-experimental/tests/unit/locate.test.ts</c>.</summary>
public sealed class AndroidResourceIdsWithoutTheirPackageTests
{
    private const string App = AndroidAppPackage;

    [Fact]
    public void Finds_a_view_by_its_id_without_the_package_prefix() =>
        Assert.Equal([$"{App}:id/greet"], TestIds(Query("testid", "greet")));

    [Fact]
    public void Still_finds_a_view_by_its_full_resource_id() =>
        Assert.Equal([$"{App}:id/greet"], TestIds(Query("testid", $"{App}:id/greet")));

    [Fact]
    public void Answers_an_id_the_app_set_without_a_prefix_as_before() =>
        Assert.Equal(["greeting"], TestIds(Query("testid", "greeting")));

    [Fact]
    public void Leaves_the_prefix_off_any_package_but_the_framework()
    {
        Assert.Equal(["com.example.other:id/banner"], TestIds(Query("testid", "banner")));
        Assert.Empty(TestIds(Query("testid", "content")));
        Assert.Equal(["android:id/content"], TestIds(Query("testid", "android:id/content")));
    }

    [Fact]
    public void Prefers_a_full_match_so_a_bare_id_wins_over_a_prefixed_one_with_the_same_name()
    {
        Node[] nodes =
        [
            .. AndroidIdNodes,
            new("android.widget.Button")
            {
                Depth = 1,
                Identifier = "greet",
                Label = "Greet again",
            },
        ];
        Assert.Equal(["greet"], TestIds(Query("testid", "greet"), nodes: nodes));
    }

    [Fact]
    public void Answers_every_prefixed_id_with_the_name_when_none_matches_in_full_for_the_runner_to_refuse_as_ambiguous()
    {
        Node[] nodes =
        [
            .. AndroidIdNodes,
            new("android.widget.TextView")
            {
                Depth = 1,
                Identifier = $"{App}:id/clock",
                Label = "12:00",
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Identifier = "com.android.systemui:id/clock",
                Label = "9:41",
            },
        ];
        Assert.Equal(
            [$"{App}:id/clock", "com.android.systemui:id/clock"],
            TestIds(Query("testid", "clock"), nodes: nodes)
        );
    }

    [Fact]
    public void Tests_a_RegExp_against_the_id_without_the_prefix_too()
    {
        static LocatorExpression Pattern(string source) =>
            new() { Kind = "testid", Value = new Regex(source, RegexOptions.None, TimeSpan.FromSeconds(1)) };
        Assert.Equal([$"{App}:id/greet"], TestIds(Pattern("^greet$")));
        Assert.Equal([$"{App}:id/greet"], TestIds(Pattern(@"^dev\.e2e\.examples\.maui:id/gr")));
    }

    [Fact]
    public void Applies_to_scopes_and_has_filters()
    {
        var form = Query("testid", "form");
        Assert.Equal([$"{App}:id/greet"], TestIds(Query("testid", "greet") with { Parent = form }));
        var filtered = new LocatorExpression
        {
            Kind = "filter",
            Source = form,
            Has = Query("testid", "name"),
        };
        Assert.Equal([$"{App}:id/form"], TestIds(filtered));
    }

    [Fact]
    public void Leaves_iOS_identifiers_as_they_are_whatever_they_spell() =>
        Assert.Empty(TestIds(Query("testid", "greet"), Platform.Ios));
}
