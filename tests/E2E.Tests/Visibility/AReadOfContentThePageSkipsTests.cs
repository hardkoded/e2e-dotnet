// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.Visibility;

[Collection(BrowserCollection.Name)]
public sealed class AReadOfContentThePageSkipsTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_the_text_of_content_visibility_auto_rows_and_lays_out_skipped_content_once_not_once_for_each_element_read()
    {
        var rows = string.Concat(
            Enumerable
                .Range(0, 60)
                .Select(index =>
                    $"""
                        <div style="content-visibility:auto;contain-intrinsic-size:auto 40px" data-testid="row {index}"><button>Act {index}</button></div>
                        <details><summary>More {index}</summary><p>Body <button data-testid="inner-{index}">Inner {index}</button></p></details>
                        """
                )
        );
        var page = await chromium.NewPageAsync();
        try
        {
            await page.SetContentAsync(
                $"""<div style="height:3000px"></div><section data-testid="rows">{rows}</section>"""
            );
            var cdp = await page.Context.NewCDPSessionAsync(page);
            await cdp.SendAsync("Performance.enable");
            async Task<double> LayoutsAsync() =>
                (await cdp.SendAsync("Performance.getMetrics"))!
                    .Value.GetProperty("metrics")
                    .EnumerateArray()
                    .Single(metric => metric.GetProperty("name").GetString() == "LayoutCount")
                    .GetProperty("value")
                    .GetDouble();
            var before = await LayoutsAsync();
            var (nodes, _) = await chromium.CaptureAllAsync(10_000, page);
            var after = await LayoutsAsync();
            await cdp.DetachAsync();
            var buttons = nodes.Where(node => node.Role == "button").ToList();
            Assert.Contains(("Act 59", false, "Act 59"), buttons.Select(node => (node.Name!, node.Hidden, node.Text!)));
            Assert.Equal("Act 59", nodes.Single(node => node.TestId == "row 59").Text);
            Assert.Contains("Act 59", nodes.Single(node => node.TestId == "rows").Text!, StringComparison.Ordinal);
            Assert.Contains(("inner-59", true), buttons.Select(node => (node.TestId!, node.Hidden)));
            Assert.True(after - before < 10, $"{after - before} layouts");
        }
        finally
        {
            await page.CloseAsync();
        }
    }

    [Fact]
    public async Task Reads_past_a_custom_element_whose_own_checkVisibility_throws_or_answers_for_something_else()
    {
        var page = await chromium.NewPageAsync();
        try
        {
            await page.SetContentAsync(
                """
                <probe-host><button>Inside</button></probe-host>
                <probe-switch role="switch" aria-checked="false" tabindex="0">Weekend notifications</probe-switch>
                <script>
                  customElements.define('probe-host', class extends HTMLElement {
                    checkVisibility() { throw new Error('page checkVisibility'); }
                  });
                  customElements.define('probe-switch', class extends HTMLElement {
                    checkVisibility() { return false; }
                  });
                </script>
                """
            );
            var (nodes, _) = await chromium.CaptureAllAsync(10_000, page);
            Assert.Equal(
                [("Inside", false)],
                nodes.Where(node => node.Role == "button").Select(node => (node.Name!, node.Hidden))
            );
            Assert.Equal(
                [("Weekend notifications", false)],
                nodes.Where(node => node.Role == "switch").Select(node => (node.Name!, node.Hidden))
            );
        }
        finally
        {
            await page.CloseAsync();
        }
    }
}
