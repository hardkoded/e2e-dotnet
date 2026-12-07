// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.Refusals;

/// <summary>Upstream's <c>test.describe('refusals')</c> of <c>controls.e2e.ts</c>: what a device refuses, asked on the home list's Login Form row.</summary>
public sealed class RefusalsTests : BenchmarkTest
{
    [Test]
    public async Task Verbs_a_device_never_declares_are_refused_before_the_engine()
    {
        var row = Screen.GetByTestId("Login Form");
        Func<Task>[] attempts =
        [
            () => row.SelectOptionAsync("Small"),
            () => row.ScrollIntoViewAsync(),
            () => row.SecondaryTapAsync(),
            () => row.SetInputFilesAsync("assets/icon.png"),
        ];
        foreach (var attempt in attempts)
        {
            var refused = await Assert.ThrowsAsync<TestException>(async () => await attempt());
            Assert.That(refused?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
            Assert.That(refused?.Message, Does.Contain("is not available on this target"));
        }
    }

    [Test]
    public async Task Keys_the_soft_keyboard_cannot_send_are_refused_by_the_engine()
    {
        var row = Screen.GetByTestId("Login Form");
        await Expect.That(row).ToBeVisibleAsync();
        var modifier = await Assert.ThrowsAsync<TestException>(async () => await row.PressAsync("Control+a"));
        Assert.That(modifier?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
        Assert.That(modifier?.Message, Does.Contain("cannot hold Control"));
        var named = await Assert.ThrowsAsync<TestException>(async () => await row.PressAsync("Escape"));
        Assert.That(named?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
        Assert.That(named?.Message, Does.Contain("cannot press Escape"));
        var tab = await Assert.ThrowsAsync<TestException>(async () => await row.PressAsync("Tab"));
        Assert.That(tab?.Code, Is.EqualTo("UNSUPPORTED_CAPABILITY"));
        Assert.That(tab?.Message, Does.Contain("cannot press Tab"));
    }

    [Test]
    public async Task A_missing_locator_fails_as_not_found_once_its_timeout_passes()
    {
        await Expect.That(Screen.GetByTestId("Login Form")).ToBeVisibleAsync();
        var missing = await Assert.ThrowsAsync<TestException>(async () =>
            await Screen
                .GetByTestId("no-such-control")
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(missing?.Code, Is.EqualTo("LOCATOR_NOT_FOUND"));
    }
}
