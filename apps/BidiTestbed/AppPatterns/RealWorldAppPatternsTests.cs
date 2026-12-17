// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.AppPatterns;

/// <summary>Upstream's <c>describe('real-world app patterns')</c> of <c>apps/bidi-testbed/tests/app-patterns.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class RealWorldAppPatternsTests : TestbedTest
{
    private static ActionOptions Within(int milliseconds) =>
        new() { Timeout = TimeSpan.FromMilliseconds(milliseconds) };

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/app-patterns");
    }

    [Fact]
    public async Task Handles_async_skeleton_loaders_mid_action_DOM_re_renders_and_optimistic_checkboxes()
    {
        await Screen.GetByRole("button", "Load feed").TapAsync();
        await Expect.That(Screen.GetByRole("button", "Open feed item")).ToBeVisibleAsync();
        await Screen.GetByRole("button", "Open feed item").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Feed status")).ToHaveTextAsync("opened-item");

        // Mid-action DOM replacement: tap retries through a detached node replaced right after locate until click lands.
        await Screen.GetByRole("button", "Start re-render storm").TapAsync();
        await Screen.GetByRole("button", "Stable target").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Re-render status")).ToHaveTextAsync("1:2");

        // Checking an optimistic todo that removes its own row succeeds.
        await Screen.GetByLabel("Complete and archive task").CheckAsync();
        await Expect.That(Screen.GetByRole("status", "Todo archive status")).ToHaveTextAsync("archived");

        // Checking a checkbox whose click handler cancels and detaches it unchecked fails.
        var refused = await RefusedAsync(() => Screen.GetByLabel("Rejected detached task").CheckAsync(Within(500)));
        Assert.Equal("ACTION_FAILED", refused.Code);
        Assert.Contains("unchecked", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Waits_for_animated_slide_in_drawer_before_clicking()
    {
        await Screen.GetByRole("button", "Open drawer").TapAsync();
        await Screen.GetByRole("button", "Drawer action").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Drawer status")).ToHaveTextAsync("drawer-clicked");
    }

    [Fact]
    public async Task Drives_ARIA_combobox_with_async_options_and_dropdown_menu_with_outside_click_and_Escape()
    {
        var combo = Screen.GetByLabel("City search");
        await combo.FillAsync("se");
        await Expect.That(Screen.GetByRole("option", "Seoul")).ToBeVisibleAsync();
        await Expect.That(Screen.GetByRole("option", "Seattle")).ToBeVisibleAsync();
        await combo.PressAsync("ArrowDown");
        await combo.PressAsync("Enter");
        await Expect.That(Screen.GetByRole("status", "Selected city")).ToHaveTextAsync("selected:Seattle");
        await Expect.That(combo).ToHaveValueAsync("Seattle");

        // Dropdown open -> dismiss with Escape -> reopen -> dismiss with outside click -> reopen -> pick item.
        var trigger = Screen.GetByRole("button", "More options");
        var menu = Screen.GetByRole("menu", "More options menu");
        var dropdown = Screen.GetByRole("status", "Dropdown status");
        await trigger.TapAsync();
        await Expect.That(menu).ToBeVisibleAsync();
        await Screen.Keyboard.PressAsync("Escape");
        await Expect.That(menu).ToBeHiddenAsync();
        await Expect.That(dropdown).ToHaveTextAsync("dismissed-escape");

        await trigger.TapAsync();
        await Expect.That(menu).ToBeVisibleAsync();
        await Screen.GetByRole("button", "Outside area").TapAsync();
        await Expect.That(menu).ToBeHiddenAsync();
        await Expect.That(dropdown).ToHaveTextAsync("dismissed-outside");

        await trigger.TapAsync();
        await menu.GetByRole("menuitem", "Archive item").TapAsync();
        await Expect.That(dropdown).ToHaveTextAsync("picked:archive");
    }

    [Fact]
    public async Task Clicks_SVG_icon_buttons_interactive_SVG_shapes_transformed_controls_and_wrapped_inline_links()
    {
        var status = Screen.GetByRole("status", "SVG and transform status");
        await Screen.GetByRole("button", "Star item").TapAsync();
        await Expect.That(status).ToHaveTextAsync("svg-btn");

        await Screen.GetByRole("button", "Q1 bar").TapAsync();
        await Expect.That(status).ToHaveTextAsync("bar-q1");

        await Screen.GetByRole("button", "Q2 bar").TapAsync();
        await Expect.That(status).ToHaveTextAsync("bar-q2");

        await Screen.GetByRole("button", "Scaled button").TapAsync();
        await Expect.That(status).ToHaveTextAsync("scaled-clicked");

        await Screen.GetByRole("link", "multi word wrapped inline link").TapAsync();
        await Expect.That(status).ToHaveTextAsync("wrapped-link-clicked");
    }

    [Fact]
    public async Task Scrolls_past_sticky_header_occlusion_to_click_a_covered_item()
    {
        // Scroll row 12 directly underneath the sticky header at the top of the viewport.
        await EvaluateAsync<bool>(
            """
            () => {
              const btn = document.getElementById('sticky-item-12');
              const header = document.getElementById('sticky-header');
              if (btn && header) {
                const rect = btn.getBoundingClientRect();
                window.scrollTo({ top: window.scrollY + rect.top - 10, behavior: 'instant' });
              }
              return true;
            }
            """
        );
        await Screen.GetByRole("button", "Select row 12").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Sticky action status")).ToHaveTextAsync("row-12");
    }
}
