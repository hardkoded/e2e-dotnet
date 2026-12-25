// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ReadSelectorDetection;

/// <summary>
/// .NET-only: the <c>e2e-state</c> engine, which reads <c>checked</c> and <c>selected</c> past getters the page defines when a semantic
/// query holds Playwright's role selector in the page's main world. Upstream's Chromium engine matches roles itself, and its tests of page
/// getters cover raw selectors and actions only.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class NativeStateQueryTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _engine = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        try
        {
            await SetUpPageAsync();
        }
        catch
        {
            await _engine.DisposeAsync();
            throw;
        }
    }

    private async Task SetUpPageAsync()
    {
        var page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await page.SetContentAsync(
            """
            <main>
              <input type="checkbox" aria-label="Liar" data-testid="liar">
              <input type="checkbox" aria-label="Real" data-testid="real" checked>
              <input type="checkbox" aria-label="Some" data-testid="some">
              <div role="checkbox" aria-checked="TRUE" aria-label="Aria" data-testid="aria">x</div>
              <select size="2" aria-label="Plan"><option data-testid="basic">Basic</option><option selected data-testid="pro">Pro</option></select>
              <div role="tablist"><button role="tab" aria-selected="true" data-testid="tab">A</button></div>
            </main>
            """
        );
        await page.EvaluateAsync(
            """
            () => {
              const lie = (id, name, value) =>
                Object.defineProperty(document.querySelector(`[data-testid=${id}]`), name, { configurable: true, get: () => value });
              lie('liar', 'checked', true);
              lie('real', 'checked', false);
              lie('basic', 'selected', true);
              lie('pro', 'selected', false);
              document.querySelector('[data-testid=some]').indeterminate = true;
            }
            """
        );
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    private async Task<string[]> IdsAsync(LocatorExpression expression)
    {
        var nodes = await _engine.LocateAsync(expression, Timeout, CancellationToken.None);
        return [.. nodes.Select(node => node.TestId!)];
    }

    private static LocatorExpression ByRole(string role, RoleOptions options) =>
        LocatorExpression.ForRole(role, null, options);

    [Fact]
    public async Task Reads_the_native_states_for_a_role_query()
    {
        Assert.Equal(["real", "aria"], await IdsAsync(ByRole("checkbox", new RoleOptions { Checked = true })));
        Assert.Equal(["liar"], await IdsAsync(ByRole("checkbox", new RoleOptions { Checked = false })));
        Assert.Equal(["pro"], await IdsAsync(ByRole("option", new RoleOptions { Selected = true })));
        Assert.Equal(["basic"], await IdsAsync(ByRole("option", new RoleOptions { Selected = false })));
        Assert.Equal(["tab"], await IdsAsync(ByRole("tab", new RoleOptions { Selected = true })));
    }

    [Fact]
    public async Task Reads_the_native_states_for_a_raw_selector_under_a_visible_query()
    {
        var main = LocatorExpression.ForRole("main", null, new RoleOptions { Visible = true });
        Assert.Equal(
            ["real", "aria"],
            await IdsAsync(WebLocators.SelectorNode("role=checkbox[\"checked\"=true]", main))
        );
    }

    [Fact]
    public async Task Reads_the_elements_property_when_the_page_deleted_the_prototype_getter()
    {
        // Deleted before the first query creates the engine; the control's own property is then all there is to read.
        await WebEngineAdapter
            .SurfaceOf(_engine)!
            .Page()
            .EvaluateAsync("() => { delete HTMLInputElement.prototype.checked; }");
        // visible keeps the query in the page's main world, where e2e-state reads; off it, Playwright's utility world reads natively.
        Assert.Equal(
            ["liar", "aria"],
            await IdsAsync(ByRole("checkbox", new RoleOptions { Checked = true, Visible = true }))
        );
        Assert.Equal(["pro"], await IdsAsync(ByRole("option", new RoleOptions { Selected = true, Visible = true })));
        Assert.Equal(["real", "aria"], await IdsAsync(ByRole("checkbox", new RoleOptions { Checked = true })));
    }

    [Theory]
    [InlineData("role=checkbox[checked=true]", new[] { "real", "aria" })]
    [InlineData("role=checkbox[checked=mixed]", new[] { "some" })]
    [InlineData("role=option[selected]", new[] { "pro" })]
    public async Task Reads_the_native_states_for_a_raw_selector_under_a_semantic_query(
        string selector,
        string[] expected
    )
    {
        var main = LocatorExpression.ForRole("main", null, new RoleOptions());
        Assert.Equal(expected, await IdsAsync(WebLocators.SelectorNode(selector, main)));
    }
}
