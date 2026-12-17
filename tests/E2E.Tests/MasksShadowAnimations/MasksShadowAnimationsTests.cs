// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.MasksShadowAnimations;

/// <summary>
/// Ported from <c>packages/web/tests/integration/masks-shadow-animations.test.ts</c> upstream: mask placement stops animations inside
/// shadow roots too, and restores endless ones afterwards.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class MasksShadowAnimationsTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private const string PlayState = "() => window.passwordAnimation.playState";

    [Fact]
    public async Task Cancels_an_endless_animation_inside_a_shadow_root_while_masks_are_placed_and_resumes_it_after()
    {
        var page = chromium.Page;
        await page.SetContentAsync("<div id=\"host\"></div>");
        await page.EvaluateAsync(
            """
            () => {
              const shadow = document.getElementById('host').attachShadow({ mode: 'open' });
              const input = document.createElement('input');
              input.type = 'password';
              shadow.append(input);
              const animation = input.animate([{ transform: 'translateX(0)' }, { transform: 'translateX(100px)' }], { duration: 1000, iterations: Infinity });
              Object.assign(window, { passwordAnimation: animation });
            }
            """
        );
        var state = await page.EvaluateAsync<MaskState>(Masks.PlaceMasks, "input[type=password i]");
        Assert.Equal(1, state.Count);
        Assert.Equal("idle", await page.EvaluateAsync<string>(PlayState));
        await page.EvaluateAsync<MaskState>(Masks.RemoveMasks, "input[type=password i]");
        Assert.Equal("running", await page.EvaluateAsync<string>(PlayState));
    }
}
