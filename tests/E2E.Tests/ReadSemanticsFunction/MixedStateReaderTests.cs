// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSemanticsFunction;

/// <summary>
/// Port-only: the shared reader's mixed state (<see cref="ReadSemantics.Function"/>, upstream's <c>isMixed</c> in
/// <c>in-page/read-semantics.ts</c>) reads the element's effective role. The web engine resolves role queries through Playwright, whose
/// role selector evaluates mixed itself, so no upstream <c>it</c> reaches this field in the port; the tree engines read it from here.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class MixedStateReaderTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_mixed_state_by_effective_role_on_role_overridden_inputs_and_indeterminate_radios()
    {
        await chromium.Page.SetContentAsync(
            """
            <input type="checkbox" role="button" aria-pressed="mixed" data-testid="button-checkbox-mixed">
            <button aria-pressed="MIXED" data-testid="button-mixed">Toggle</button>
            <input type="checkbox" role="button" aria-pressed="true" data-testid="button-checkbox-pressed">
            <input type="checkbox" data-testid="checkbox-indeterminate">
            <input type="radio" data-testid="radio-indeterminate">
            <div role="checkbox" aria-checked="mixed" data-testid="aria-checkbox-mixed"></div>
            <div role="button" aria-pressed="mixed" data-testid="aria-button-mixed"></div>
            <div role="radio" aria-checked="MIXED" data-testid="aria-radio-mixed"></div>
            <div aria-checked="mixed" data-testid="no-role-mixed"></div>
            <div role="generic" aria-checked="mixed" data-testid="generic-mixed"></div>
            <script>
              document.querySelector('[data-testid="button-checkbox-pressed"]').indeterminate = true;
              document.querySelector('[data-testid="checkbox-indeterminate"]').indeterminate = true;
              document.querySelector('[data-testid="radio-indeterminate"]').indeterminate = true;
            </script>
            """
        );
        var (nodes, _) = await chromium.CaptureAllAsync();
        var byTestId = nodes.Where(node => node.TestId is not null).ToDictionary(node => node.TestId!);
        Assert.True(byTestId["button-checkbox-mixed"].Mixed);
        Assert.True(byTestId["button-mixed"].Mixed);
        Assert.False(byTestId["button-checkbox-pressed"].Mixed);
        Assert.True(byTestId["checkbox-indeterminate"].Mixed);
        Assert.True(byTestId["radio-indeterminate"].Mixed);
        Assert.True(byTestId["aria-checkbox-mixed"].Mixed);
        Assert.True(byTestId["aria-button-mixed"].Mixed);
        Assert.True(byTestId["aria-radio-mixed"].Mixed);
        Assert.False(byTestId["no-role-mixed"].Mixed);
        Assert.False(byTestId["generic-mixed"].Mixed);
    }
}
