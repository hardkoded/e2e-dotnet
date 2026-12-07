// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;

namespace E2E.Tests.AgentScreenFold;

/// <summary><c>describe('foldListing')</c> of <c>agent-screen-fold.test.ts</c>.</summary>
public sealed class FoldListingTests
{
    internal static string[] Rows(int count, int depth = 2) =>
        [
            .. Enumerable
                .Range(0, count)
                .Select(index =>
                    $"{new string(' ', depth)}#r{N(index)} row \"Row {N(index)}\"\n{new string(' ', depth + 1)}#c{N(index)} cell \"{N(index)}\""
                ),
        ];

    internal static string[] Keys(int count) =>
        [.. Enumerable.Range(0, count).Select(index => $" #k{N(index)} button \"{N(index)}\"")];

    internal static string[] Lines(IEnumerable<string> lines) => [.. lines];

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Counts_hidden_nodes_instead_of_listing_them_and_folds_a_long_run_of_siblings()
    {
        string[] listing =
        [
            "#w1 window \"Files\"",
            " #l1 list",
            .. Rows(20),
            "  #h1 row \"Old\" [hidden]",
            "   #h2 cell \"old\" [hidden]",
            " #b1 button \"Open\" [focused]",
        ];
        var folded = ScreenFold.FoldListing(string.Join('\n', listing));
        Assert.Equal(
            string.Join(
                '\n',
                [
                    "#w1 window \"Files\"",
                    " #l1 list",
                    .. Rows(20).Take(6),
                    "  … 12 more rows like these (24 lines folded)",
                    .. Rows(20).Skip(18),
                    "  … 2 hidden nodes (scrolled out or collapsed)",
                    " #b1 button \"Open\" [focused]",
                ]
            ),
            folded.Text
        );
        Assert.Equal(19, folded.Shown);
        Assert.Equal(45, folded.Total);
        Assert.False(folded.OverLimit);
    }

    [Fact]
    public void Keeps_a_focused_or_selected_member_of_a_folded_run_listed_and_folds_the_stretches_on_either_side_of_it()
    {
        var marked = Rows(20)
            .Select(line =>
                line.Replace("#r10 row \"Row 10\"", "#r10 row \"Row 10\" [selected]", StringComparison.Ordinal)
                    .Replace("#c14 cell \"14\"", "#c14 cell \"14\" [focused]", StringComparison.Ordinal)
            )
            .ToArray();
        var listing = Lines(["#w1 window \"Files\"", " #l1 list", .. marked]);
        Assert.Equal(
            string.Join(
                '\n',
                [
                    "#w1 window \"Files\"",
                    " #l1 list",
                    .. marked.Take(6),
                    "  … 4 more rows like these (8 lines folded)",
                    marked[10],
                    "  … 3 more rows like these (6 lines folded)",
                    marked[14],
                    "  … 3 more rows like these (6 lines folded)",
                    .. marked.Skip(18),
                ]
            ),
            ScreenFold.FoldListing(string.Join('\n', listing)).Text
        );
    }

    [Fact]
    public void Keeps_nothing_listed_for_a_state_so_many_nodes_carry_that_it_marks_none_of_them()
    {
        var everywhere = Rows(20)
            .Select(line =>
                Regex.Replace(
                    line,
                    "(#c\\d+ cell \"\\d+\")$",
                    "$1 [focused]",
                    RegexOptions.None,
                    TimeSpan.FromSeconds(1)
                )
            )
            .ToArray();
        var folded = ScreenFold
            .FoldListing(string.Join('\n', Lines(["#w1 window \"Files\"", " #l1 list", .. everywhere])))
            .Text.Split('\n');
        Assert.Contains("  … 12 more rows like these (24 lines folded)", folded);
    }

    [Theory]
    [InlineData("hidden siblings")]
    [InlineData("descendants of a hidden node")]
    public void Keeps_a_visible_selection_when_hidden_nodes_are_selected(string hiddenCase)
    {
        string[] hidden =
            hiddenCase == "hidden siblings"
                ? Enumerable.Range(1, 3).Select(id => $"  #h{N(id)} row [selected hidden]").ToArray()
                : ["  #h1 row [hidden]", "   #h2 cell [selected]", "   #h3 cell [selected]", "   #h4 cell [selected]"];
        var marked = Rows(20)
            .Select(line =>
                line.Replace("#r10 row \"Row 10\"", "#r10 row \"Row 10\" [selected]", StringComparison.Ordinal)
            )
            .ToArray();
        var folded = ScreenFold.FoldListing(
            string.Join('\n', Lines(["#w1 window \"Files\"", " #l1 list", .. marked, .. hidden]))
        );
        Assert.Contains("  #r10 row \"Row 10\" [selected]", folded.Text.Split('\n'));
        Assert.Contains($"  … {N(hidden.Length)} hidden nodes (scrolled out or collapsed)", folded.Text);
        Assert.Equal(42 + hidden.Length, folded.Total);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Keeps_selected_rows_only_if_at_most_three_visible_rows_carry_the_mark(int count)
    {
        var marked = Rows(20)
            .Select(
                (line, index) =>
                    index >= 9 && index < 9 + count
                        ? line.Replace("\n", " [selected]\n", StringComparison.Ordinal)
                        : line
            )
            .ToArray();
        var folded = ScreenFold.FoldListing(string.Join('\n', Lines(["#w1 window \"Files\"", " #l1 list", .. marked])));
        Assert.Equal(
            count == 3 ? 3 : 0,
            Regex.Matches(folded.Text, "\\[selected\\]", RegexOptions.None, TimeSpan.FromSeconds(1)).Count
        );
    }

    [Fact]
    public void Keeps_a_run_of_controls_such_as_a_keypad_or_a_soft_keyboard_whole_up_to_60_and_folds_a_longer_one()
    {
        var keypad = string.Join('\n', Lines(["#w1 window \"Calc\"", .. Keys(60)]));
        var whole = ScreenFold.FoldListing(keypad);
        Assert.Equal(keypad, whole.Text);
        Assert.Equal(61, whole.Shown);
        Assert.Equal(61, whole.Total);
        Assert.False(whole.OverLimit);
        var long_ = ScreenFold.FoldListing(string.Join('\n', Lines(["#w1 window \"Calc\"", .. Keys(61)])));
        Assert.Contains(" … 53 more buttons like these (53 lines folded)", long_.Text.Split('\n'));
        Assert.Equal(9, long_.Shown);
        var keyboard = string.Join(
            '\n',
            Lines([
                "#w1 window \"Sign up\"",
                " #k1 keyboard",
                .. Enumerable.Range(0, 32).Select(index => $"  #y{N(index)} key \"{(char)(97 + (index % 26))}\""),
            ])
        );
        Assert.Equal(keyboard, ScreenFold.FoldListing(keyboard).Text);
    }

    [Fact]
    public void Keeps_a_short_run_and_a_run_broken_by_another_role_whole()
    {
        var listing = string.Join(
            '\n',
            Lines([
                "#w1 window \"Files\"",
                " #l1 list",
                .. Rows(12),
                "  #s1 separator",
                .. Rows(12)
                    .Select(line =>
                        line.Replace("#r", "#q", StringComparison.Ordinal).Replace("#c", "#d", StringComparison.Ordinal)
                    ),
            ])
        );
        Assert.Equal(listing, ScreenFold.FoldListing(listing).Text);
    }

    [Fact]
    public void Folds_a_run_of_role_less_text_holders_as_nodes()
    {
        var texts = Enumerable.Range(0, 13).Select(index => $"  #t{N(index)} text=\"line {N(index)}\"");
        var folded = ScreenFold.FoldListing(
            string.Join('\n', Lines(["#d1 document \"Doc\"", " #p1 paragraph", .. texts]))
        );
        Assert.Contains("  … 5 more nodes like these (5 lines folded)", folded.Text.Split('\n'));
    }

    [Fact]
    public void Counts_a_hidden_root_and_everything_under_it_though_nothing_under_it_is_marked_hidden()
    {
        var listing = Lines([
            "#w1 window \"Old\" [hidden]",
            .. Rows(20, 1),
            "#w2 window \"New\"",
            " #b1 button \"Open\"",
        ]);
        var folded = ScreenFold.FoldListing(string.Join('\n', listing));
        Assert.Equal(
            string.Join(
                '\n',
                ["#w2 window \"New\"", " #b1 button \"Open\"", "… 41 hidden nodes (scrolled out or collapsed)"]
            ),
            folded.Text
        );
        Assert.Equal(2, folded.Shown);
        Assert.Equal(43, folded.Total);
        Assert.False(folded.OverLimit);
    }

    [Fact]
    public void Caps_the_listing_at_250_lines_its_cap_line_and_the_truncation_marker_included()
    {
        const string marker = "[observation truncated at the resolved observation byte limit]";
        var body = Enumerable
            .Range(0, 300)
            .Select(index =>
                $" #g{N(index)} {(index % 2 == 0 ? "group" : "region")} \"{N(index)}\"\n  #x{N(index)} button \"x\""
            );
        var listing = Lines(["#w1 window \"Big\"", .. body, marker]);
        var folded = ScreenFold.FoldListing(string.Join('\n', listing));
        var lines = folded.Text.Split('\n');
        Assert.Equal(250, lines.Length);
        Assert.Equal("… 353 more lines not shown.", lines[248]);
        Assert.Equal(marker, lines[249]);
        Assert.Equal(248, folded.Shown);
        Assert.Equal(601, folded.Total);
        Assert.Equal(
            250,
            ScreenFold.FoldListing(string.Join('\n', listing.Take(listing.Length - 1))).Text.Split('\n').Length
        );
    }

    [Fact]
    public void Caps_the_listing_at_24000_characters_its_cap_line_included()
    {
        var wide = new string('x', 500);
        var body = Enumerable
            .Range(0, 100)
            .Select(index =>
                $" #g{N(index)} {(index % 2 == 0 ? "group" : "region")} \"{N(index)}\"\n  #t{N(index)} text=\"{wide}\""
            );
        var listing = Lines(["#w1 window \"Long\"", .. body]);
        foreach (var width in (int[])[0, 1, 50, 94, 200])
        {
            var folded = ScreenFold.FoldListing(
                string.Join(
                    '\n',
                    listing.Select(line =>
                        line.Replace("\"Long\"", $"\"{new string('L', width)}\"", StringComparison.Ordinal)
                    )
                )
            );
            Assert.True(folded.Text.Length <= 24_000);
            Assert.Matches(
                new Regex("^… \\d+ more lines not shown\\.\\z", RegexOptions.None, TimeSpan.FromSeconds(1)),
                folded.Text.Split('\n').Last()
            );
        }
    }
}
