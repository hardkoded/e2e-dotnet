// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.FlowsLists;

/// <summary>
/// The tests of upstream's <c>flows-lists.e2e.ts</c>, which sit outside a <c>describe</c>: the scenario flows that scroll,
/// gesture, or wait: lists, the catalog, swipes, long presses, refreshes, and the web view.
/// </summary>
public sealed class FlowsListsTests : BenchmarkTest
{
    [Test]
    public async Task Infinite_scroll_reaches_the_target_item()
    {
        await OpenScenarioAsync("Infinite Scroll List");
        var target = Screen.GetByTestId("item-137");
        await Screen.ScrollUntilVisibleAsync(
            target,
            new ScrollUntilVisibleOptions
            {
                Direction = ScrollDirection.Down,
                Timeout = TimeSpan.FromMilliseconds(120_000),
            }
        );
        await target.TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Found item 137");
    }

    [Test]
    public async Task Product_catalog_adds_exactly_two_of_the_right_variant()
    {
        await OpenScenarioAsync("Product Catalog");
        await Screen.GetByTestId("product-trail-mix-500").TapAsync();
        await Screen.GetByTestId("quantity-increase").TapAsync();
        await Expect.That(Screen.GetByTestId("quantity-value")).ToHaveTextAsync("2");
        await Screen.GetByTestId("add-to-cart").TapAsync();
        await Screen.GetByTestId("open-cart").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Order ready: 2 × Trail Mix 500 g");
    }

    [Test]
    public async Task Gestures_long_press_then_swipe_left()
    {
        await OpenScenarioAsync("Gestures");
        await Screen
            .GetByTestId("long-press-target")
            .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(1200) });
        await Expect.That(Screen.GetByText("Step 2 of 3")).ToBeVisibleAsync();
        // `Direction` is the scroll direction: content to the right comes into view when the finger moves left.
        await Screen
            .GetByTestId("swipe-target")
            .SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Right,
                    Distance = 0.65,
                    Duration = TimeSpan.FromMilliseconds(150),
                }
            );
        await Expect.That(Screen.GetByText("Step 3 of 3")).ToBeVisibleAsync();
    }

    // `DoubleTapAsync()` is two presses 284 to 285 ms apart on iOS with agent-device 0.21.13 (controls.e2e.ts counts the
    // taps that arrive), against the scenario's 300 ms window; Android lands the pair inside it.
    [Test]
    public async Task Gestures_double_tap_completes_the_flow()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Android), "iOS lands the pair about 285 ms apart.");
        await OpenScenarioAsync("Gestures");
        await Screen
            .GetByTestId("long-press-target")
            .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(1200) });
        await Screen
            .GetByTestId("swipe-target")
            .SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Right,
                    Distance = 0.65,
                    Duration = TimeSpan.FromMilliseconds(150),
                }
            );
        await Screen.GetByTestId("double-tap-target").DoubleTapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("All gestures completed");
    }

    // The footer Continue button is a decoy until the terms are accepted; the accept button sits in the tree off screen
    // from the first snapshot.
    [Test]
    public async Task Sticky_chrome_accept_below_the_fold_then_continue()
    {
        await OpenScenarioAsync("Sticky Chrome Target");
        await Screen.GetByTestId("continue-button").TapAsync();
        await Expect.That(Screen.GetByText("Accept the terms at the bottom first")).ToBeVisibleAsync();
        var accept = Screen.GetByTestId("accept-terms");
        await Expect.That(accept).Not.ToBeInViewportAsync();
        await Screen.ScrollUntilVisibleAsync(
            accept,
            new ScrollUntilVisibleOptions { Direction = ScrollDirection.Down }
        );
        await Expect.That(accept).ToBeInViewportAsync();
        // A device reports only the visible part of a box, so no share of it can be measured.
        var refused = await Assert.ThrowsAsync<ConfigurationException>(async () =>
            await Expect.That(accept).ToBeInViewportAsync(ratio: 0.5)
        );
        Assert.That(refused?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
        await accept.TapAsync();
        await Expect.That(Screen.GetByText("Terms accepted ✓")).ToBeVisibleAsync();
        await Screen.GetByTestId("continue-button").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Terms accepted");
    }

    [Test]
    public async Task Async_states_load_pull_to_refresh_claim_through_the_toast()
    {
        await OpenScenarioAsync("Async States");
        await Expect.That(Screen.GetByTestId("initial-loading")).ToBeVisibleAsync();
        var content = Screen.GetByText("Pull down to refresh and reveal your reward");
        await Expect.That(content).ToBeVisibleAsync();
        // Pull to refresh is a long drag down from the top: a fast swipe toward the content above, scoped to the scroll
        // view so it spans most of it. A slow host drops the gesture now and then, so it is repeated until the reward is
        // on screen.
        var list = Screen.GetByTestId("reward-scroll");
        var claim = Screen.GetByTestId("claim-button");
        await Expect
            .Poll(
                async () =>
                {
                    if (await claim.IsVisibleAsync())
                    {
                        return true;
                    }

                    await list.SwipeAsync(
                        new SwipeOptions
                        {
                            Direction = ScrollDirection.Up,
                            Distance = 0.65,
                            Duration = TimeSpan.FromMilliseconds(150),
                        }
                    );
                    return false;
                },
                new PollOptions { Timeout = TimeSpan.FromMilliseconds(20_000) }
            )
            .ToBeAsync(true);
        // The toast is gone within a couple of seconds, shorter than a snapshot round trip on a slow machine; the message
        // it leaves behind is the claim. A tap that lands while the scroll view still settles from the refresh stops the
        // scroll instead of pressing the button, so a button still up with no toast gets another tap; claiming twice
        // claims once. That tap is bounded: the button leaves the moment a claim lands.
        var toast = Screen.GetByTestId("toast");
        var claimed = Screen.GetByTestId("success-message");
        await claim.TapAsync();
        await Expect
            .Poll(
                async () =>
                {
                    if (await claimed.IsVisibleAsync())
                    {
                        return true;
                    }

                    if (await claim.IsVisibleAsync() && !await toast.IsVisibleAsync())
                    {
                        await claim.TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1_000) });
                    }

                    return false;
                },
                new PollOptions { Timeout = TimeSpan.FromMilliseconds(10_000) }
            )
            .ToBeAsync(true);
        await Expect.That(claimed).ToHaveTextAsync("Reward claimed");
    }

    // Row 512 is about 40 screens down and ScrollUntilVisible pages one screen per swipe, so the test needs more than the
    // default budget. Only the rows on screen enter the tree, so the count is a screenful, never the 600 loaded.
    [Test]
    public async Task Huge_virtualized_list_reaches_row_512()
    {
        SetTimeout(TimeSpan.FromMilliseconds(300_000));
        await OpenScenarioAsync("Huge Virtualized List");
        var rows = Screen.GetByTestId("huge-list").GetByText(new Regex(@"^Row \d{4}$"));
        await Expect.That(rows.First()).ToHaveTextAsync("Row 0001");
        var onScreen = await rows.CountAsync();
        Assert.That(onScreen, Is.GreaterThan(0));
        Assert.That(onScreen, Is.LessThan(600));
        var target = Screen.GetByTestId("row-512");
        await Screen.ScrollUntilVisibleAsync(
            target,
            new ScrollUntilVisibleOptions
            {
                Direction = ScrollDirection.Down,
                Timeout = TimeSpan.FromMilliseconds(240_000),
            }
        );
        await target.TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Found Row 0512");
    }

    // The web page's semantics project into the native tree: the input is a textbox, the checkbox a switch, the button a
    // button, all named by their labels. On Android the field and the checkbox reach the tree unnamed: their `<label for>`
    // is a labelled-by relation agent-device 0.21.15 does not carry, so the flow runs on iOS until it does.
    [Test]
    public async Task Web_view_coupon_form_applies_the_code_shown_on_the_page()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "Android does not carry the <label for> relation.");
        await OpenScenarioAsync("WebView Accessibility");
        // The page renders after the native screen; its semantics reach the tree a few seconds later on a loaded machine.
        await Expect.That(Screen.GetByText("TA-BENCH-50")).ToBeVisibleAsync(timeout: TimeSpan.FromMilliseconds(20_000));
        await Screen.GetByRole("textbox", "Coupon code").FillAsync("TA-BENCH-50");
        await Screen.GetByRole("switch", "I accept the terms").TapAsync();
        await Screen.GetByRole("button", "Apply coupon").TapAsync();
        await Expect.That(Screen.GetByTestId("success-message")).ToHaveTextAsync("Coupon applied");
    }
}
