// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.StackTransitions;

/// <summary>
/// The tests of upstream's <c>stack-transitions.e2e.ts</c>, which sit outside a <c>describe</c>. Both are partial: the benchmark
/// screen pushes its steps where upstream fades between them (issue #4369). The tab is tapped at its centre point, since the iOS
/// runner refuses a tap on the tab node.
/// </summary>
public sealed class StackTransitionsTests : BenchmarkTest
{
    [Test]
    public async Task Partial_A_tap_right_after_a_push_reaches_the_pushed_step_whose_button_sits_where_the_old_one_was()
    {
        await OpenScenarioAsync("Stack Transitions");
        await Screen.GetByTestId("stack-continue").TapAsync();
        await Screen.GetByTestId("stack-continue").Last().TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Step two complete");
    }

    [Test]
    public async Task Partial_A_tap_right_after_a_push_without_a_header_reaches_the_pushed_step_whose_bounds_match_the_old_one()
    {
        await OpenScenarioAsync("Stack Transitions");
        await TapTabAtPointAsync("tab-plain");
        await Screen.GetByTestId("plain-continue").TapAsync();
        await Screen.GetByTestId("plain-continue").Last().TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Step two complete");
    }
}
