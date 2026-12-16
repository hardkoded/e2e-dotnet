// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebBenchmark.E2ETests.Fixtures;

namespace WebBenchmark.E2ETests.OrderHistory;

/// <summary>Ported from <c>describe('order history')</c> in upstream's <c>apps/web-benchmark/tests/order-history.e2e.ts</c>.</summary>
public sealed class OrderHistoryTests : BenchmarkTest
{
    [SetUp]
    public async Task OpenTheOrderHistory() => await Screen.NavigateAsync("/e/order-history");

    [Test]
    public async Task Overview_and_settings_render_their_panels()
    {
        await Expect.That(Screen.GetByTestId("overview-panel")).ToContainTextAsync("Welcome back, Alex");
        await Screen.GetByRole("button", "Settings").TapAsync();
        await Expect.That(Screen.GetByTestId("overview-panel")).ToBeHiddenAsync();
        await Expect.That(Screen.GetByTestId("settings-panel")).ToContainTextAsync("Email: alex@example.com");
        await Screen.GetByRole("button", "Overview").TapAsync();
        await Expect
            .That(Screen.GetByTestId("overview-panel"))
            .ToContainTextAsync("You have 3 orders and 1 active subscription.");
    }

    [Test]
    public async Task The_orders_tab_never_leaves_its_loading_state_planted_bug()
    {
        await Screen.GetByRole("button", "Orders").TapAsync();
        var orders = Screen.GetByTestId("orders-panel");
        var loader = orders.GetByText("Loading your orders...");
        await Expect.That(loader).ToBeVisibleAsync();

        // Stuck, not slow: a second later the loader is still up and no order came.
        var stuck = await Assert.ThrowsAsync<TestException>(async () =>
            await Expect.That(loader).ToBeHiddenAsync(timeout: TimeSpan.FromSeconds(1))
        );
        Assert.That(stuck?.Code, Is.EqualTo("ASSERTION_FAILED"));
        await Expect.That(orders.GetByRole("listitem")).ToHaveCountAsync(0);

        await Screen.GetByRole("button", "Settings").TapAsync();
        await Expect.That(Screen.GetByTestId("settings-panel")).ToBeVisibleAsync();
        await Screen.GetByRole("button", "Orders").TapAsync();
        await Expect.That(orders).ToHaveTextAsync("Loading your orders...");
    }
}
