// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSelectorDetection;

/// <summary>
/// .NET-only: the <c>e2e-role-name</c> engine, which reads a form's accessible name past a control named
/// <c>ariaLabelledByElements</c> for a raw <c>role=form</c> selector whose name is a regular expression, an unquoted string, or uses an
/// operator (e2e-inc/e2e#3958). Upstream's Chromium engine reads form names itself; no upstream <c>it</c> covers those filter forms.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FormNameQueryTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _engine = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        try
        {
            var page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
            await page.SetContentAsync(
                """
                <form data-testid="shadowed"><input name="ariaLabelledByElements"><input name="ariaLabelledByElements"></form>
                <form data-testid="named" aria-label="Named"><input></form>
                <span id="billing-label">Billing details</span>
                <form data-testid="billing" aria-labelledby="billing-label">
                  <input name="ariaLabelledByElements"><input name="ariaLabelledByElements">
                </form>
                <form data-testid="billing-review" aria-label="Billing review">
                  <input name="ariaLabelledByElements"><input name="ariaLabelledByElements">
                </form>
                <form data-testid="checkout" aria-label="Checkout">
                  <input name="ariaLabelledByElements"><input name="ariaLabelledByElements">
                </form>
                """
            );
        }
        catch
        {
            await _engine.DisposeAsync();
            throw;
        }
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    private async Task<string[]> LocateIdsAsync(string selector)
    {
        var nodes = await _engine.LocateAsync(WebLocators.SelectorNode(selector), Timeout, CancellationToken.None);
        return [.. nodes.Select(node => node.TestId!)];
    }

    [Fact]
    public async Task Reads_a_form_name_through_a_regular_expression_filter_when_named_controls_shadow_ariaLabelledByElements()
    {
        Assert.Equal(["billing", "billing-review"], await LocateIdsAsync("role=form[name=/^Billing/]"));
        Assert.Equal(["billing", "billing-review"], await LocateIdsAsync("role=form[name=/^billing/i]"));
        Assert.Equal(["billing", "billing-review"], await LocateIdsAsync("internal:role=form[name=/^Billing/i]"));
    }

    [Fact]
    public async Task Reads_a_form_name_through_an_unquoted_string_filter_when_named_controls_shadow_ariaLabelledByElements()
    {
        Assert.Equal(["checkout"], await LocateIdsAsync("role=form[name=Checkout]"));
        Assert.Empty(await LocateIdsAsync("role=form[name=checkout]"));
        Assert.Equal(["checkout"], await LocateIdsAsync("internal:role=form[name=Checkout]"));
        Assert.Equal(["billing", "billing-review"], await LocateIdsAsync("role=form[name^=Billing]"));
        Assert.Equal(["billing", "billing-review"], await LocateIdsAsync("role=form[name*=illing]"));
    }
}
