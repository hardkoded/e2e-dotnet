// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Mobile;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.ScrollAndTap;

/// <summary>
/// The test of upstream's <c>scroll-and-tap.e2e.ts</c>, which sits outside a <c>describe</c> (e2e-inc/e2e#3325). A
/// successful tap step can merely stop a gliding list (e2e-inc/e2e#3165), so it checks the application's press result
/// after every tap, not just the input step.
/// </summary>
public sealed class ScrollAndTapTests : BenchmarkTest
{
    /// <summary>Upstream's per-test <c>timeout</c> of 300 000 ms.</summary>
    protected override TimeSpan TestTimeout => TimeSpan.FromMilliseconds(300_000);

    // iOS only, as upstream's `platforms: ['ios']`.
    [Test]
    public async Task ScrollUntilVisible_delivers_each_tap_after_long_scrolls_in_both_directions()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "upstream runs this test on iOS only");
        await OpenScenarioAsync("Tap After Scroll");
        var list = Screen.GetByTestId("scroll-tap-list");
        var pressed = Screen.GetByTestId("scroll-tap-last-pressed");
        var pressCount = Screen.GetByTestId("scroll-tap-press-count");
        var counterBox = await pressCount.BoundingBoxAsync();
        var listBox = await list.BoundingBoxAsync();
        if (counterBox is null || listBox is null)
        {
            throw new InvalidOperationException("The press feedback and list must be visible");
        }
        Assert.That(counterBox.Y + counterBox.Height, Is.LessThanOrEqualTo(listBox.Y));
        await Expect.That(pressCount).ToHaveTextAsync("Presses: 0");
        int[] targets = [40, 5, 45, 10, 50, 15, 55, 20, 60, 25];
        var previous = 0;
        foreach (var row in targets)
        {
            var target = Screen.GetByTestId($"row-{row}");
            await list.ScrollUntilVisibleAsync(
                target,
                new ScrollUntilVisibleOptions { Direction = row > previous ? ScrollDirection.Down : ScrollDirection.Up }
            );
            await target.TapAsync();
            await Expect.That(pressed).ToHaveTextAsync($"Pressed: row-{row}");
            previous = row;
        }
        await Expect.That(pressCount).ToHaveTextAsync($"Presses: {targets.Length}");
    }
}
