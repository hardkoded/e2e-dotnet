// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Mobile;
using E2E.NUnit;
using MobileBenchmark.E2ETests.Fixtures;

namespace MobileBenchmark.E2ETests.SwipeKeyboard;

/// <summary>
/// The test of upstream's <c>swipe-keyboard.e2e.ts</c>, which sits outside a <c>describe</c>: <c>locator.swipe()</c> on a
/// list while the soft keyboard is up runs in the part of the list above the keyboard instead of failing where the
/// gesture lands under it (e2e-inc/e2e#2864).
/// </summary>
public sealed class SwipeKeyboardTests : BenchmarkTest
{
    // iOS only: the Android emulator in CI draws no soft keyboard, so the swipe could pass without a keyboard up.
    [Test]
    public async Task Swipe_a_results_list_while_the_keyboard_is_up()
    {
        Assume.That(Platform, Is.EqualTo(MobilePlatform.Ios), "the Android emulator in CI draws no soft keyboard");
        await OpenScenarioAsync("Debounced Search");
        await Screen.GetByTestId("search-input").FillAsync("e");
        await Expect.That(Screen.GetByTestId("result-Echo Environment")).ToBeAttachedAsync();
        await Expect.That(Screen.GetByTestId("result-Alpha Report")).ToBeVisibleAsync();
        await Expect.Poll(() => ((MobileKeyboard)Screen.Keyboard).IsShownAsync()).ToBeAsync(true);
        await Screen.GetByTestId("search-results").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Up });
    }
}
