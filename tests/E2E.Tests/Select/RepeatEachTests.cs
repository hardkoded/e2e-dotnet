// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.Select.SelectKit;

namespace E2E.Tests.Select;

/// <summary>Upstream's <c>describe('repeatEach')</c> (<c>tests/unit/select.test.ts</c>).</summary>
public sealed class RepeatEachTests
{
    [Fact]
    public void Runs_every_runnable_ordinary_pair_n_times_adjacent_and_numbered_and_setups_or_left_out_pairs_once()
    {
        var col = CollectionOf(
            "tests/a.e2e.ts",
            new Decl("login") { Sessions = ["user"] },
            new Decl("a") { Session = "user" },
            new Decl("b") { Tags = ["slow"] },
            new Decl("c") { Skip = true }
        );
        var once = Selector.Select(col, ConfigOf(), new SelectionFilters { ExcludeTags = ["slow"] });
        Assert.Same(once, Selector.RepeatEach(once, 1));
        var thrice = Selector.RepeatEach(once, 3);
        Assert.Equal(
            [
                ("login", Disposition.Run, 0),
                ("a", Disposition.Run, 0),
                ("a", Disposition.Run, 1),
                ("a", Disposition.Run, 2),
                ("b", Disposition.Filtered, 0),
                ("c", Disposition.Skip, 0),
            ],
            thrice.Pairs.Select(pair => (pair.Test.Title, pair.Disposition, pair.Repeat))
        );
        Assert.Equal(thrice.Pairs, thrice.PerTarget[0].Pairs);
    }
}
