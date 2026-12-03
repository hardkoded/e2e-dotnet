// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Tests.AgentScreenUpdate;

namespace E2E.Tests.AgentScreenFold;

/// <summary><c>describe('ScreenPresenter with fold')</c> of <c>agent-screen-fold.test.ts</c>.</summary>
public sealed class ScreenPresenterWithFoldTests
{
    private const string More = "Read the rest in code.";

    private static readonly string[] Big =
    [
        "#w1 window \"Files\"",
        " #l1 list",
        .. FoldListingTests.Rows(20),
        " #b1 button \"Open\"",
    ];

    private static ScreenPresenter Folding(string more = More) =>
        new(new ScreenPresenterOptions { Fold = new ScreenFoldOptions(more) });

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Shows_a_whole_screen_folded_says_how_many_nodes_it_shows_and_how_to_read_the_rest()
    {
        var text = Folding().Initial(ScreenPresenterTests.Screen("b1", Big));
        Assert.Equal("Current screen (revision b1, 43 nodes, 19 shown):", text.Split('\n')[0]);
        Assert.Contains("  … 12 more rows like these (24 lines folded)", text, StringComparison.Ordinal);
        Assert.EndsWith("\n" + More, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_a_screen_nothing_folds_as_it_is_without_the_note()
    {
        string[] small = ["#w1 window \"Calc\"", .. FoldListingTests.Keys(20)];
        Assert.Equal(
            $"Current screen (revision b1, 21 nodes):\n{string.Join('\n', small)}",
            Folding().Initial(ScreenPresenterTests.Screen("b1", small))
        );
    }

    [Fact]
    public void Shows_a_screen_whole_when_folding_would_not_make_it_shorter()
    {
        string[] small = ["#w1 window \"Calc\"", .. FoldListingTests.Keys(20), " #s1 splitter [disabled hidden]"];
        Assert.Equal(
            $"Current screen (revision b1, 22 nodes):\n{string.Join('\n', small)}",
            Folding().Initial(ScreenPresenterTests.Screen("b1", small))
        );
    }

    [Fact]
    public void Reports_a_change_to_a_folded_node_by_its_id()
    {
        var presenter = Folding();
        presenter.Initial(ScreenPresenterTests.Screen("b1", Big));
        var changed = Big.Select(line =>
            line.Replace("#c10 cell \"10\"", "#c10 cell \"ten\"", StringComparison.Ordinal)
        );
        Assert.Contains(
            "changed #c10 cell \"ten\" (was: #c10 cell \"10\")",
            presenter.Update(ScreenPresenterTests.Screen("b2", changed)),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Folds_the_whole_screen_an_action_result_falls_back_to_when_most_of_the_screen_changed()
    {
        var presenter = Folding();
        presenter.Initial(ScreenPresenterTests.Screen("b1", Big));
        var replaced = Big.Select(line =>
            line.Replace("#r", "#s", StringComparison.Ordinal).Replace("#c", "#d", StringComparison.Ordinal)
        );
        var text = presenter.Update(ScreenPresenterTests.Screen("b2", replaced));
        Assert.Contains("Current screen (revision b2, 43 nodes, 19 shown):", text, StringComparison.Ordinal);
        Assert.Contains("  … 12 more rows like these (24 lines folded)", text, StringComparison.Ordinal);
        Assert.EndsWith("\n" + More, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Never_shows_a_screen_over_the_cap_whole_though_its_folded_listing_and_note_are_no_shorter()
    {
        string[] shortLines =
        [
            "#w1 window",
            .. Enumerable.Range(0, 259).Select(index => $" #{N(index)} {(index % 2 == 0 ? "group" : "region")}"),
        ];
        // A note as long as the one MCP gives makes the folded text the longer one.
        var text = Folding(new string('n', 200)).Initial(ScreenPresenterTests.Screen("b1", shortLines));
        Assert.True(text.Length > $"Current screen (revision b1, 260 nodes):\n{string.Join('\n', shortLines)}".Length);
        Assert.Equal("Current screen (revision b1, 260 nodes, 249 shown):", text.Split('\n')[0]);
        Assert.Contains("\n… 11 more lines not shown.\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Never_shows_a_screen_over_the_cap_whole_though_folding_brings_it_under_the_cap_and_its_fold_line_and_note_are_no_shorter()
    {
        string[] shortLines =
        [
            "#w1 window",
            .. Enumerable.Range(0, 240).Select(index => $" #{N(index)} {(index % 2 == 0 ? "group" : "region")}"),
            .. Enumerable.Range(0, 14).Select(index => $" #t{N(index)} row"),
        ];
        var text = Folding(new string('n', 200)).Initial(ScreenPresenterTests.Screen("b1", shortLines));
        Assert.True(text.Length > $"Current screen (revision b1, 255 nodes):\n{string.Join('\n', shortLines)}".Length);
        Assert.Equal("Current screen (revision b1, 255 nodes, 249 shown):", text.Split('\n')[0]);
        Assert.Contains("\n … 6 more rows like these (6 lines folded)\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("not shown", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Leaves_a_presenter_made_without_fold_listing_every_node()
    {
        Assert.Equal(
            $"Current screen (revision b1, 43 nodes):\n{string.Join('\n', Big)}",
            new ScreenPresenter().Initial(ScreenPresenterTests.Screen("b1", Big))
        );
    }
}
