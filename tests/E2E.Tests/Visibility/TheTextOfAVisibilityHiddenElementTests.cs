// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.Visibility;

/// <summary>Upstream's <c>describe('the text of a visibility: hidden element')</c> of <c>visibility.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class TheTextOfAVisibilityHiddenElementTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Is_what_a_visible_descendant_shows_as_innerText_reads_it_and_the_DOM_text_when_nothing_in_it_shows_or_it_is_not_rendered()
    {
        var page = await chromium.NewPageAsync();
        try
        {
            await page.SetContentAsync(
                """
                <div id="kpi" style="visibility:hidden">$3150 <span style="visibility:visible">Pending</span></div>
                <p id="veiled" style="visibility:hidden">Saved<script>void 0</script></p>
                <div id="unrendered" hidden style="visibility:hidden">Shipping help. <noscript>Enable JavaScript to track your order.</noscript></div>
                <form id="named" style="visibility:hidden">Saved<input type="hidden" name="innerText"></form>
                """
            );
            async Task<string?> TextOfAsync(string selector) =>
                (
                    await page.Locator(selector)
                        .EvaluateAsync<JsonElement>(
                            ReadSemantics.Function,
                            new { mode = new { kind = "node" }, testIdAttribute = "data-testid" }
                        )
                )
                    .GetProperty("text")
                    .GetString();
            Assert.Equal("Pending", await TextOfAsync("#kpi"));
            Assert.Equal("Saved", await TextOfAsync("#veiled"));
            Assert.Equal("Shipping help. Enable JavaScript to track your order.", await TextOfAsync("#unrendered"));
            Assert.Equal("Saved", await TextOfAsync("#named"));
        }
        finally
        {
            await page.CloseAsync();
        }
    }
}
