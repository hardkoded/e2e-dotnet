// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Tabs;

/// <summary>Upstream's <c>describe('tabs, popups, and multi-screen control')</c> of <c>apps/bidi-testbed/tests/tabs.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class TabsPopupsAndMultiScreenControlTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/tabs");
    }

    [Fact]
    public async Task Manages_popups_via_waitForScreen_background_tab_actions_activation_and_close()
    {
        var popup = await BidiContext.WaitForScreenAsync(() => Screen.GetByRole("button", "Open popup").TapAsync());
        await Expect.Poll(() => popup.TitleAsync()).ToBeAsync("Popup Receipt · BiDi Testbed");
        Assert.Contains(
            "/tabs/popup?via=button",
            await popup.Members<BidiScreenMembers>().UrlAsync(),
            StringComparison.Ordinal
        );

        // Opening a popup leaves the original tab active.
        Assert.Equal(
            new[] { true, false },
            new[] { await BidiContext.Screen.IsActiveAsync(), await popup.IsActiveAsync() }
        );
        Assert.Equal(2, (await BidiContext.ScreensAsync()).Count);

        // Matcher form finds the already-open popup.
        Assert.Same(
            popup,
            await BidiContext.WaitForScreenAsync(
                new ScreenMatcher { Title = new Regex("Popup Receipt"), Url = new Regex("via=button") }
            )
        );

        // Act on the background popup without activating it first.
        await popup.GetByLabel("Receipt note").FillAsync("order-99");
        await popup.GetByRole("button", "Confirm receipt").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Opener status")).ToHaveTextAsync("confirmed:order-99");

        // Activate the popup, then act on the background opener screen.
        await popup.ActivateAsync();
        Assert.Equal(
            new[] { false, true },
            new[] { await BidiContext.Screen.IsActiveAsync(), await popup.IsActiveAsync() }
        );
        await BidiContext.Expect.ToHaveTitleAsync("Popup Receipt · BiDi Testbed");

        await Screen.GetByRole("button", "Main tab ping").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Main tab ping")).ToHaveTextAsync("1");

        // Close the popup and verify the opener regains active state.
        await popup.CloseAsync();
        Assert.True(await popup.IsClosedAsync());
        Assert.Single(await BidiContext.ScreensAsync());
        await BidiContext.Expect.ToHaveTitleAsync("Tabs · BiDi Testbed");
    }

    [Fact]
    public async Task Opens_a_new_screen_with_context_newScreen_and_navigates_it_independently()
    {
        var blank = await BidiContext.NewScreenAsync();
        var members = blank.Members<BidiScreenMembers>();
        await members.GotoAsync("/navigation?step=second-tab");
        await Expect.Poll(() => blank.TitleAsync()).ToBeAsync("Navigation · second-tab");
        Assert.Contains("/navigation?step=second-tab", await members.UrlAsync(), StringComparison.Ordinal);

        var token = await members.EvaluateAsync("() => window.__bidiTest.token");
        Assert.True(token?.GetString()?.Length > 0);

        // Original screen remains at /tabs.
        Assert.Contains("/tabs", await ScreenMembers.UrlAsync(), StringComparison.Ordinal);
        await blank.CloseAsync();
        Assert.True(await blank.IsClosedAsync());
    }

    [Fact]
    public async Task Waits_for_a_delayed_popup_opened_by_a_timer()
    {
        var delayed = await BidiContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open delayed popup (180ms)").TapAsync()
        );
        await Expect
            .Poll(async () =>
                (await delayed.Members<BidiScreenMembers>().UrlAsync()).Contains(
                    "/tabs/popup?via=delayed",
                    StringComparison.Ordinal
                )
            )
            .ToBeAsync(true);
        await delayed.CloseAsync();
    }

    [Fact]
    public async Task Opens_a_target_blank_link_and_syncs_localStorage_updates_back_to_the_opener()
    {
        var tab = await BidiContext.WaitForScreenAsync(() =>
            Screen.GetByRole("link", "Open link in new tab").TapAsync()
        );
        await Expect
            .Poll(async () =>
                (await tab.Members<BidiScreenMembers>().UrlAsync()).Contains(
                    "/tabs/popup?via=link",
                    StringComparison.Ordinal
                )
            )
            .ToBeAsync(true);
        await tab.GetByLabel("Receipt note").FillAsync("synced");
        await tab.GetByRole("button", "Broadcast via storage").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Opener status")).ToContainTextAsync("storage:synced-");
        await tab.CloseAsync();
    }
}
