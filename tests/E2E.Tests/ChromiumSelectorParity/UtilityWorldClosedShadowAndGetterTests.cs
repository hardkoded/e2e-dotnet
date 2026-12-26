// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ChromiumSelectorParity;

/// <summary>
/// .NET-only: the port runs Playwright's utility world (upstream's isolated world) for queries past page-defined getters, including on a
/// document with a closed shadow root, which the utility world reaches through the closed-root bridge (issue #4451).
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class UtilityWorldClosedShadowAndGetterTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _engine = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        _page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    private async Task<string[]> IdsAsync(LocatorExpression expression) =>
        [.. (await _engine.LocateAsync(expression, Timeout, CancellationToken.None)).Select(node => node.TestId!)];

    [Fact]
    public async Task Matches_queries_in_a_closed_shadow_root_past_getters_the_page_defines()
    {
        await _page.SetContentAsync(
            """
            <div id="host"></div>
            <input type="button" id="light-visa" data-testid="light-visa" value="Light visa">
            <div id="zero-host"></div>
            <div id="label-host"></div>
            <script>
              const lightVisa = document.getElementById('light-visa');
              Object.defineProperty(lightVisa, 'value', { configurable: true, get: () => 'pm_1' });
              const root = document.getElementById('host').attachShadow({ mode: 'closed' });
              root.innerHTML =
                '<input type="button" id="visa" data-testid="visa" value="Visa ending 1234">' +
                '<input id="amount" data-testid="amount" value="12">' +
                '<button data-testid="save">Save</button>';
              const visa = root.querySelector('#visa');
              Object.defineProperty(visa, 'value', { configurable: true, get: () => 'pm_1' });
              Object.defineProperty(root.querySelector('#amount'), 'value', { configurable: true, get: () => 'liar' });
              const labelRoot = document.getElementById('label-host').attachShadow({ mode: 'closed' });
              labelRoot.innerHTML = '<label for="card">Card number</label><input id="card" data-testid="card">';
              Object.defineProperty(HTMLLabelElement.prototype, 'control', { configurable: true, get: () => null });
              const zeroRoot = document.getElementById('zero-host').attachShadow({ mode: 'closed' });
              zeroRoot.innerHTML =
                '<button data-testid="zero" style="width:0;height:0;padding:0;border:0;overflow:hidden">Zero</button>';
              Element.prototype.getBoundingClientRect = function () {
                return { x: 0, y: 0, width: 40, height: 20, top: 0, left: 0, right: 40, bottom: 20 };
              };
            </script>
            """
        );

        Assert.Equal(
            ["visa"],
            await IdsAsync(
                LocatorExpression.ForRole("button", TextMatch.FromString("Visa ending 1234"), new RoleOptions())
            )
        );
        Assert.Equal(
            ["visa"],
            await IdsAsync(
                LocatorExpression.ForRole(
                    "button",
                    TextMatch.FromString("Visa ending 1234"),
                    new RoleOptions { Exact = true }
                )
            )
        );
        Assert.Equal(["light-visa"], await IdsAsync(WebLocators.SelectorNode("""role=button[name="Light visa"]""")));
        Assert.Equal(
            ["visa"],
            await IdsAsync(
                LocatorExpression.For("text", TextMatch.FromString("Visa ending 1234"), new TextMatchOptions(), "text")
            )
        );
        Assert.Equal(
            ["amount"],
            await IdsAsync(
                LocatorExpression.For(
                    "displayValue",
                    TextMatch.FromString("12"),
                    new TextMatchOptions(),
                    "displayValue"
                )
            )
        );
        Assert.Equal(
            ["save"],
            await IdsAsync(
                LocatorExpression.ForRole("button", TextMatch.FromString("Save"), new RoleOptions { Visible = true })
            )
        );
        Assert.Empty(
            await IdsAsync(
                LocatorExpression.ForRole("button", TextMatch.FromString("Zero"), new RoleOptions { Visible = true })
            )
        );
        Assert.Equal(
            ["card"],
            await IdsAsync(
                LocatorExpression.For(
                    "label",
                    TextMatch.FromString("Card number"),
                    new TextMatchOptions { Exact = true },
                    "label"
                )
            )
        );
    }

    [Fact]
    public async Task Matches_a_name_or_label_regex_against_the_text_upstream_reads()
    {
        var longName = new string('a', 257);
        await _page.SetContentAsync(
            $"""
            <button data-testid="long" aria-label="{longName}">x</button>
            <button data-testid="glyph" aria-label="&#xE000;Save">x</button>
            <label>First  Name<input data-testid="first"></label>
            <div role="button" data-testid="hidden"><button id="inner" data-testid="inner">Send</button></div>
            <label for="inner">Public<span hidden> secret</span></label>
            """
        );

        Task<string[]> RawAsync(string selector) => IdsAsync(WebLocators.SelectorNode(selector));
        Assert.Equal(["long"], await RawAsync($"""role=button[name="{longName}"]"""));
        Assert.Empty(await RawAsync($"""role=button[name="{longName[1..]}"]"""));
        Assert.Equal(["glyph"], await RawAsync("""role=button[name=/\uE000/]"""));
        Assert.Empty(await RawAsync("""role=button[name="Save"]"""));
        Assert.Equal(
            ["glyph"],
            await IdsAsync(
                LocatorExpression.ForRole("button", TextMatch.FromString("Save"), new RoleOptions { Exact = true })
            )
        );
        Assert.Equal(["hidden", "inner"], await RawAsync("""role=button[include-hidden=true][name="Public secret"]"""));
        Assert.Equal(
            ["first"],
            await IdsAsync(
                LocatorExpression.For(
                    "label",
                    TextMatch.FromRegex(new System.Text.RegularExpressions.Regex("First {2}Name")),
                    new TextMatchOptions(),
                    "label"
                )
            )
        );
    }

    [Fact]
    public async Task Replays_closed_roots_to_a_later_utility_world_and_keeps_an_unbridged_main_world_untracked()
    {
        await _page.Context.AddInitScriptAsync(DocumentScripts.ClosedShadowRootsBridgeInitScript);
        await _page.ReloadAsync();
        await _page.EvaluateAsync(
            "() => { const host = document.body.appendChild(document.createElement('div'));"
                + " host.attachShadow({ mode: 'closed' }).innerHTML = '<button>Inside</button>'; }"
        );
        var cdp = await _page.Context.NewCDPSessionAsync(_page);
        var frameId = (await cdp.SendAsync("Page.getFrameTree"))!
            .Value.GetProperty("frameTree")
            .GetProperty("frame")
            .GetProperty("id")
            .GetString()!;
        var count = $"({PageScript.SearchRootsSelectorEngineSource})().queryAll(document, 'button').length";
        foreach (var worldName in new[] { "first", "after-reconnect" })
        {
            var world = await cdp.SendAsync(
                "Page.createIsolatedWorld",
                new() { ["frameId"] = frameId, ["worldName"] = worldName }
            );
            var result = await cdp.SendAsync(
                "Runtime.evaluate",
                new()
                {
                    ["expression"] = count,
                    ["contextId"] = world!.Value.GetProperty("executionContextId").GetInt32(),
                    ["returnByValue"] = true,
                }
            );
            Assert.Equal(1, result!.Value.GetProperty("result").GetProperty("value").GetInt32());
        }

        var unbridged = await _page.Context.Browser!.NewPageAsync();
        await unbridged.EvaluateAsync($"() => {{ ({PageScript.SearchRootsSelectorEngineSource})(); }}");
        Assert.False(await unbridged.EvaluateAsync<bool>(PageScript.TracksClosedShadowRoots));
        await unbridged.CloseAsync();
    }
}
