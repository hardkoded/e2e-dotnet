// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.FramesAndShadow;

/// <summary>Upstream's <c>describe('frames and Shadow DOM')</c> of <c>apps/bidi-testbed/tests/frames-and-shadow.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class FramesAndShadowDomTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/frames");
    }

    [Fact]
    public async Task Locates_and_acts_inside_same_origin_nested_and_cross_origin_iframes()
    {
        var inner = ScreenMembers.FrameLocator("#inner-frame");
        await inner.GetByLabel("Frame note").FillAsync("from parent");
        await inner.GetByRole("button", "Apply inner").TapAsync();
        await Expect.That(inner.GetByRole("status", "Inner frame status")).ToHaveTextAsync("inner:from parent");

        var nested = inner.FrameLocator("#nested-frame");
        await nested.GetByRole("button", "Deep action").TapAsync();
        await Expect.That(nested.GetByRole("status", "Nested frame status")).ToHaveTextAsync("deep-clicked");

        var cross = ScreenMembers.FrameLocator("#cross-frame");
        await cross.GetByLabel("Cross input").FillAsync("across origins");
        await cross.GetByRole("button", "Cross submit").TapAsync();
        await Expect.That(cross.GetByRole("status", "Cross-origin status")).ToHaveTextAsync("cross:across origins");
    }

    [Fact]
    public async Task Interacts_with_Open_Shadow_DOM_controls_and_refuses_aria_disabled_shadow_hosts()
    {
        await Screen.GetByLabel("Shadow note").FillAsync("inside shadow");
        await Screen.GetByRole("button", "Save shadow").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Shadow output")).ToHaveTextAsync("inside shadow");

        var failure = await RefusedAsync(() =>
            Screen
                .GetByRole("button", "Shadow disabled action")
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(400) })
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Contains("disabled", failure.Message, StringComparison.Ordinal);
    }
}
