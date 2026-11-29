// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.ScrollTo;

/// <summary>
/// The tests of upstream's <c>scroll-to.e2e.ts</c>, which sit outside a <c>describe</c>: <c>scrollTo</c> on the Huge
/// Virtualized List, 600 rows, about 45 screens, of which only those near the viewport are in the tree. Reaching an edge
/// is the only way to see the last row without paging past every one before it.
/// </summary>
public sealed class ScrollToTests : BenchmarkTest
{
    /// <summary>Upstream's per-test <c>timeout</c> of 180 000 ms.</summary>
    protected override TimeSpan TestTimeout => TimeSpan.FromMilliseconds(180_000);

    [Test]
    public async Task Screen_scrollTo_reaches_the_last_row_of_the_list_and_comes_back_to_the_first()
    {
        await OpenScenarioAsync("Huge Virtualized List");
        await Expect.That(Screen.GetByTestId("row-1")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByTestId("row-600")).ToBeHiddenAsync();

        await Screen.ScrollToAsync(
            ScrollEdge.Bottom,
            new ActionOptions { Timeout = TimeSpan.FromMilliseconds(90_000) }
        );
        await Expect.That(Screen.GetByTestId("row-600")).ToBeInViewportAsync();
        await Expect.That(Screen.GetByTestId("row-1")).ToBeHiddenAsync();

        await Screen.ScrollToAsync(ScrollEdge.Top, new ActionOptions { Timeout = TimeSpan.FromMilliseconds(90_000) });
        await Expect.That(Screen.GetByTestId("row-1")).ToBeInViewportAsync();
        await Expect.That(Screen.GetByText(new Regex("^All 600 rows are loaded"))).ToBeVisibleAsync();
    }

    [Test]
    public async Task Locator_scrollTo_scrolls_the_list_it_names()
    {
        await OpenScenarioAsync("Huge Virtualized List");
        var list = Screen.GetByTestId("huge-list");
        await list.ScrollToAsync(ScrollEdge.Bottom, new ActionOptions { Timeout = TimeSpan.FromMilliseconds(90_000) });
        await Expect.That(Screen.GetByTestId("row-600")).ToBeInViewportAsync();
        // Already there: it resolves after one drag that moves nothing.
        await list.ScrollToAsync(ScrollEdge.Bottom, new ActionOptions { Timeout = TimeSpan.FromMilliseconds(30_000) });
        await Expect.That(Screen.GetByTestId("row-600")).ToBeInViewportAsync();
    }
}
