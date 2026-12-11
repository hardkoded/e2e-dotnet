// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Locate;

/// <summary>Ported from <c>describe('a selector')</c> in upstream's <c>packages/electron/tests/integration/locate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ASelectorTests(LocateWindow fixture) : IClassFixture<LocateWindow>
{
    private TestWindow Opened => fixture.Opened;

    private Task<IReadOnlyList<SemanticNode>> Locate(LocatorExpression expression) => fixture.LocateAsync(expression);

    [Fact]
    public async Task Finds_an_element_the_reader_does_not_read_the_heads_a_column_a_canvass_fallback_content()
    {
        await Opened.SetContentAsync(
            """
            <html><head><title>Invoices</title><meta name="theme-color" content="#123456"></head><body>
                  <table><colgroup><col data-testid="amount"></colgroup><tr><td>1</td></tr></table>
                  <canvas><button id="fallback">Redraw</button></canvas></body></html>
            """
        );
        Assert.Equal(["Invoices"], (await Locate(LocateWindow.Css("head > title"))).Select(node => node.Text));
        Assert.Equal(
            ["#123456"],
            (await Locate(LocateWindow.Css("meta[name=\"theme-color\"]"))).Select(node => node.Attributes?["content"])
        );
        Assert.Single(await Locate(LocateWindow.TestId("amount")));
        Assert.Equal(["Redraw"], (await Locate(LocateWindow.Css("#fallback"))).Select(node => node.Name));
        // Only what a locator asks for is listed: the title's text is no match for a text query of its own.
        Assert.Empty(await Locate(LocateWindow.Text("Invoices")));
    }

    [Fact]
    public async Task Answers_the_documents_element_as_a_node_its_operations_take()
    {
        await Opened.SetContentAsync("""<html style="color: rgb(1, 2, 3)"><body><p>Text</p></body></html>""");
        var html = (await Locate(LocateWindow.Css("html")))[0];
        Assert.NotEqual(E2E.Electron.Windows.RootId, html.Ref.Id);
        var (_, node) = fixture.Windows.Bind(html.Ref);
        var backend = await fixture.DevTools.BackendNodeOfAsync(fixture.Window.Page, node);
        var style = await fixture.DevTools.CallOnAsync<Dictionary<string, string>>(
            fixture.Window.Page,
            backend,
            "readStyle",
            (object)new[] { "color" }
        );
        Assert.Equal("rgb(1, 2, 3)", style!["color"]);
        var intersection = await fixture.DevTools.CallOnAsync(fixture.Window.Page, backend, "viewportIntersection");
        Assert.True(intersection.GetProperty("ratio").GetDouble() > 0);
    }
}
