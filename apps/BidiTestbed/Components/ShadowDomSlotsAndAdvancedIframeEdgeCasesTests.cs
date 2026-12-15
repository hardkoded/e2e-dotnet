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
        await App.OpenAsync("/components");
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

    [Fact(Skip = "Needs hardkoded/e2e-dotnet#3721")]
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

    [Fact(Skip = "Needs hardkoded/e2e-dotnet#3720 (tester-army/e2e#3023)")]
    public async Task Supports_pointer_drag_on_link_image_cards_same_point_link_drag_safety_offscreen_nested_wrapper_drag_and_iframe_HTML5_DnD()
    {
        var dropZone = Screen.GetByLabel("Pointer link drop zone");
        var status = Screen.GetByRole("status", "Pointer link drag status");
        var componentsUrl = new Regex(@"/components$");

        // Pointer-driven wrapper cards holding default-draggable <a> and <img> fall back to pointer drag cleanly.
        await Screen.GetByTestId("pointer-link-card").DragToAsync(dropZone);
        await Expect.That(status).ToHaveTextAsync("dropped-pointer-link-card");

        await Screen.GetByTestId("pointer-img-card").DragToAsync(dropZone);
        await Expect.That(status).ToHaveTextAsync("dropped-pointer-img-card");

        // Direct default-draggable <a> and <img> pointer-driven cards also fall back to pointer drag cleanly.
        await Screen.GetByTestId("direct-pointer-link").DragToAsync(dropZone);
        await Expect.That(status).ToHaveTextAsync("dropped-direct-pointer-link");

        await Screen.GetByTestId("direct-pointer-img").DragToAsync(dropZone);
        await Expect.That(status).ToHaveTextAsync("dropped-direct-pointer-img");

        // Plain <a href> dragged to the same point, 1px away, farther inside the same link, or across to another box must not navigate.
        var plainLink = Screen.GetByTestId("plain-nav-link");
        await plainLink.DragToAsync(Screen.GetByTestId("plain-nav-link-target"));
        await BidiContext.Expect.ToHaveUrlAsync(componentsUrl);
        await plainLink.DragToAsync(Screen.GetByTestId("plain-nav-link-1px"));
        await BidiContext.Expect.ToHaveUrlAsync(componentsUrl);
        await plainLink.DragToAsync(Screen.GetByTestId("plain-nav-link-far"));
        await BidiContext.Expect.ToHaveUrlAsync(componentsUrl);
        await plainLink.DragToAsync(dropZone);
        await BidiContext.Expect.ToHaveUrlAsync(componentsUrl);

        // Same-origin and cross-origin iframe HTML5 dragTo run inside their shared frame document.
        var sameDnd = ScreenMembers.FrameLocator("#iframe-dnd");
        await sameDnd.GetByTestId("frame-drag-card").DragToAsync(sameDnd.GetByLabel("Frame drop zone"));
        await Expect.That(sameDnd.GetByRole("status", "Frame DnD status")).ToHaveTextAsync("dropped:frame-item");

        var crossDnd = ScreenMembers.FrameLocator("#cross-iframe-dnd");
        await crossDnd.GetByTestId("frame-drag-card").DragToAsync(crossDnd.GetByLabel("Frame drop zone"));
        await Expect.That(crossDnd.GetByRole("status", "Frame DnD status")).ToHaveTextAsync("dropped:frame-item");

        // Wrapper inside an outer draggable card holding an explicit draggable="true" child dragged to an offscreen target:
        // source capture before target scrolling must drop inner-card, not outer-card.
        await Screen.GetByTestId("nested-offscreen-wrap").DragToAsync(Screen.GetByTestId("offscreen-html-drop"));
        await Expect
            .That(Screen.GetByRole("status", "Nested offscreen drag status"))
            .ToHaveTextAsync("dropped:inner-card");

        // Direct default-draggable <a> pointer card dragged to an offscreen pointer drop zone:
        // target scrolling during htmlDrag must not leave pointer fallback pressing at stale source coordinates.
        await Screen.GetByTestId("direct-pointer-link").DragToAsync(Screen.GetByTestId("offscreen-pointer-drop"));
        await Expect.That(status).ToHaveTextAsync("dropped-offscreen-direct-pointer-link");
    }
}
