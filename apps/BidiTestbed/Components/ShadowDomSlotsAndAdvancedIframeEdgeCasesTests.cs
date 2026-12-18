// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Components;

/// <summary>Upstream's <c>describe('Shadow DOM, slots, and advanced iframe edge cases')</c> of <c>apps/bidi-testbed/tests/components.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class ShadowDomSlotsAndAdvancedIframeEdgeCasesTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/components");
    }

    [Fact]
    public async Task Interacts_with_Closed_Shadow_DOM_nested_Shadow_DOM_delegatesFocus_and_Shadow_contenteditable()
    {
        await Screen.GetByLabel("Closed shadow input").FillAsync("secret-shadow");
        await Screen.GetByRole("button", "Closed save").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Closed shadow status")).ToHaveTextAsync("closed:secret-shadow");

        await Screen.GetByRole("button", "Nested shadow button").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Nested shadow status")).ToHaveTextAsync("nested-clicked");

        var delegatedHost = Screen.GetByTestId("delegates-focus-host");
        var delegated = Screen.GetByLabel("Delegated input");
        await delegatedHost.FocusAsync();
        await Screen.Keyboard.TypeAsync("focused-via-shadow");
        await Expect.That(delegated).ToHaveValueAsync("focused-via-shadow");

        var shadowCe = Screen.GetByRole("textbox", "Shadow editor");
        await shadowCe.FillAsync("updated inside shadow");
        await Expect.That(shadowCe).ToHaveTextAsync("updated inside shadow");
    }

    [Fact]
    public async Task Interacts_with_srcdoc_dynamically_mounted_navigated_shadow_hosted_and_shadow_containing_iframes()
    {
        var srcdoc = ScreenMembers.FrameLocator("#srcdoc-frame");
        await srcdoc.GetByLabel("Srcdoc input").FillAsync("inline-doc");
        await srcdoc.GetByRole("button", "Srcdoc apply").TapAsync();
        await Expect.That(srcdoc.GetByRole("status", "Srcdoc status")).ToHaveTextAsync("sd:inline-doc");

        await Screen.GetByRole("button", "Mount dynamic iframe").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Dynamic frame status")).ToHaveTextAsync("loaded:nested");
        var dyn = ScreenMembers.FrameLocator("#dynamic-frame");
        await dyn.GetByRole("button", "Deep action").TapAsync();
        await Expect.That(dyn.GetByRole("status", "Nested frame status")).ToHaveTextAsync("deep-clicked");

        await Screen.GetByRole("button", "Navigate dynamic iframe").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Dynamic frame status")).ToHaveTextAsync("loaded:inner");
        await dyn.GetByLabel("Frame note").FillAsync("after-nav");
        await dyn.GetByRole("button", "Apply inner").TapAsync();
        await Expect.That(dyn.GetByRole("status", "Inner frame status")).ToHaveTextAsync("inner:after-nav");

        var inShadow = ScreenMembers.FrameLocator("#shadow-hosted-frame");
        await inShadow.GetByRole("button", "Deep action").TapAsync();
        await Expect.That(inShadow.GetByRole("status", "Nested frame status")).ToHaveTextAsync("deep-clicked");

        var shadowInFrame = ScreenMembers.FrameLocator("#shadow-in-iframe");
        await shadowInFrame.GetByRole("button", "Shadow inside iframe").TapAsync();
        await Expect.That(shadowInFrame.GetByRole("status", "Shadow in iframe status")).ToHaveTextAsync("sii-clicked");
    }

    [Fact]
    public async Task Scrolls_to_and_interacts_with_a_cross_origin_iframe_far_below_the_fold_including_keyboard_type()
    {
        var cross = ScreenMembers.FrameLocator("#cross-below-fold");
        var crossInput = cross.GetByLabel("Cross input");
        await crossInput.TapAsync();
        await Screen.Keyboard.TypeAsync("typed-cross-origin");
        await cross.GetByRole("button", "Cross submit").TapAsync();
        await Expect.That(cross.GetByRole("status", "Cross-origin status")).ToHaveTextAsync("cross:typed-cross-origin");

        await crossInput.FillAsync("replaced-cross");
        await cross.GetByRole("button", "Cross submit").TapAsync();
        await Expect.That(cross.GetByRole("status", "Cross-origin status")).ToHaveTextAsync("cross:replaced-cross");
    }
}
