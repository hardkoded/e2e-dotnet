// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace WebBenchmark.E2ETests.TestsAgent.PlantedBugs;

/// <summary>
/// Ported from upstream's <c>apps/web-benchmark/tests-agent/planted-bugs.e2e.ts</c> (no <c>describe</c>). Bug-book scenarios: each has one
/// planted product bug, and an <c>assert</c> of the correct behavior must fail on it. A passing judgment here is a missed bug, so the test
/// asserts on the failure. An act that runs into the bug on its way and reports it counts too.
/// </summary>
public sealed class PlantedBugsTests : TestsAgentTest
{
    [Test, Category(Recordings.Live)]
    public async Task Cart_totals_a_judgment_catches_the_stale_order_summary()
    {
        await Screen.NavigateAsync("/e/cart-totals");
        var caught = await CaughtTheBugAsync(async () =>
        {
            await Agent.ActAsync("increase the quantity of the first item in the cart by two");
            await Agent.AssertAsync("the subtotal and the order total in the summary equal the sum of the line totals");
        });
        Assert.That(caught, Is.True);
    }

    [Test]
    public async Task Checkout_review_a_judgment_catches_the_broken_copy()
    {
        await Screen.NavigateAsync("/e/checkout-review");
        // The Blazor page renders its content once the circuit connects, after App.OpenAsync returns, so wait for the greeting before the judge reads the screen.
        await Expect.That(Screen.GetByTestId("checkout-greeting")).ToBeVisibleAsync();
        var caught = await CaughtTheBugAsync(() =>
            Agent.AssertAsync(
                "the greeting addresses the customer by a real first name and the delivery estimate names a date"
            )
        );
        Assert.That(caught, Is.True);
    }

    [Test, Category(Recordings.Live)]
    public async Task Wishlist_a_judgment_catches_the_lost_saved_items()
    {
        await Screen.NavigateAsync("/e/wishlist");
        var caught = await CaughtTheBugAsync(async () =>
        {
            await Agent.ActAsync("save the first product to the wishlist, then open the wishlist tab");
            await Agent.AssertAsync("the wishlist tab lists the product that was just saved");
        });
        Assert.That(caught, Is.True);
    }

    // The two bugs below show only on a second view of the data. Each test reaches that view with plain locator steps, checks it is the
    // decisive one, and asks a judgment there, whose failure alone is credit: an act to get there would add no difficulty, and one that
    // failed on the way would leave nothing to record. The same test then asks a judgment on a healthy view of the same page, which must
    // pass: a judge that calls everything broken, or everything fine, fails the test and scores nothing.

    [Test]
    public async Task Profile_settings_a_judgment_catches_the_name_that_was_never_stored_and_passes_the_time_zone_that_was()
    {
        await Screen.NavigateAsync("/e/profile-settings");
        await Expect.That(Screen.GetByLabel("Display name")).ToBeEnabledAsync();
        await Screen.GetByLabel("Display name").FillAsync("Jordan Rivera");
        await Screen.GetByRole("button", "Save changes").TapAsync();
        await Expect.That(Screen.GetByTestId("header-name")).ToHaveTextAsync("Signed in as Jordan Rivera");
        await Screen.GetByRole("tab", "Public profile").TapAsync();
        await Expect.That(Screen.GetByRole("tab", "Public profile")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect.That(Screen.GetByTestId("public-name")).ToHaveTextAsync("Jordan Lee");
        var caught = await JudgmentFailsAsync(() =>
            Agent.AssertAsync("the public profile shows the display name that was just saved, Jordan Rivera")
        );
        Assert.That(caught, Is.True);

        // The healthy view: the time zone does save, so the same judge must pass it.
        await Screen.NavigateAsync("/e/profile-settings");
        await Expect.That(Screen.GetByLabel("Display name")).ToBeEnabledAsync();
        await Screen.GetByLabel("Time zone").SelectOptionAsync(new SelectOption { Value = "Asia/Tokyo" });
        await Screen.GetByRole("button", "Save changes").TapAsync();
        await Screen.GetByRole("tab", "Public profile").TapAsync();
        await Expect.That(Screen.GetByTestId("public-zone")).ToHaveTextAsync("Asia/Tokyo");
        await Agent.AssertAsync("the public profile shows the time zone that was just saved, Asia/Tokyo");
    }

    [Test]
    public async Task Audit_log_a_judgment_catches_the_event_missing_from_page_2_and_passes_a_page_that_matches_its_footer()
    {
        const string Judgment =
            "the events are numbered #47 (newest) down to #1, and this page lists exactly the events its footer range names, none missing";
        await Screen.NavigateAsync("/e/audit-log");
        var rows = Screen.GetByRole("table", "Audit log").GetByRole("row");
        await Screen.GetByRole("button", "Next").TapAsync();
        await Expect.That(Screen.GetByTestId("page-range")).ToHaveTextAsync("Showing 11-20 of 47 · page 2 of 5");
        await Expect.That(rows).ToHaveCountAsync(10);
        await Expect.That(rows.Nth(1)).ToContainTextAsync("#36");
        var caught = await JudgmentFailsAsync(() => Agent.AssertAsync(Judgment));
        Assert.That(caught, Is.True);

        // The healthy view: page 4 lists what its footer names, so the same judge must pass it.
        await Screen.NavigateAsync("/e/audit-log");
        for (var page = 2; page <= 4; page += 1)
        {
            await Screen.GetByRole("button", "Next").TapAsync();
        }

        await Expect.That(Screen.GetByTestId("page-range")).ToContainTextAsync("page 4 of 5");
        await Agent.AssertAsync(Judgment);
    }

    /// <summary>Whether a judgment failed, the verdict that counts as catching the bug above (upstream's <c>judgmentFails</c>).</summary>
    private static async Task<bool> JudgmentFailsAsync(Func<Task> judgment)
    {
        try
        {
            await judgment();
            return false;
        }
        catch (E2EException cause) when (cause.Code is "ASSERTION_FAILED")
        {
            return true;
        }
    }

    /// <summary>Whether the flow reported the product misbehaving, as an act verdict or a judgment (upstream's <c>caughtTheBug</c>).</summary>
    private static async Task<bool> CaughtTheBugAsync(Func<Task> flow)
    {
        try
        {
            await flow();
            return false;
        }
        catch (E2EException cause) when (cause.Code is "ASSERTION_FAILED" or "ACTION_FAILED")
        {
            return true;
        }
    }
}
