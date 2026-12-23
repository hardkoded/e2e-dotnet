// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ReadNodeChecked;

[Collection(BrowserCollection.Name)]
public sealed class AnAriaTextWidgetsValueTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_a_combobox_textbox_or_searchbox_that_is_no_native_control_by_the_value_Chromium_reports()
    {
        await chromium.Page.SetContentAsync(
            """
            <div role="combobox" tabindex="0" data-testid="combobox" aria-label="Country"><img alt="Flag"> Japan<span hidden>Canada</span></div>
            <div role="textbox" data-testid="textbox" aria-label="Notes">line1<br>line2</div>
            <div role="searchbox" data-testid="searchbox" aria-label="Query">query</div>
            """
        );
        var values = new List<string?>();
        foreach (var testId in new[] { "combobox", "textbox", "searchbox" })
        {
            values.Add((await chromium.ReadAsync(chromium.Page.GetByTestId(testId)))?.Value);
        }

        Assert.Equal(["Flag Japan", "line1\nline2", "query"], values);
    }
}
