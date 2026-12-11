// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Electron.Tests.NodeOps.NodeOpsWindow;
using Ops = E2E.Electron.InPage.NodeOps;

namespace E2E.Electron.Tests.NodeOps;

/// <summary>Ported from <c>describe('queryAll')</c> in upstream's <c>packages/electron/tests/integration/node-ops.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class QueryAllTests(NodeOpsWindow fixture) : IClassFixture<NodeOpsWindow>
{
    private TestWindow Window => fixture.Window;

    private Task<JsonElement> Run(int node, string name, params object?[] args) => fixture.Run(node, name, args);

    private Task<int> Element(string selector) => fixture.Element(selector);

    [Fact]
    public async Task Matches_in_the_document_and_in_every_open_shadow_root_one_root_at_a_time()
    {
        await Window.SetContentAsync("""<p class="hit">1</p><div id="host"></div>""");
        await Window.InPageAsync<object>(
            """
            () => {
              const root = document.querySelector('#host').attachShadow({ mode: 'open' });
              root.innerHTML = '<p class="hit">2</p><div id="nested"></div>';
              root.querySelector('#nested').attachShadow({ mode: 'open' }).innerHTML = '<p class="hit">3</p>';
              document.body.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' }).innerHTML = '<p class="hit">hidden</p>';
            }
            """
        );
        var texts = await Window.InPageAsync<string[]>(
            $"() => {{ {Ops.QueryAll} return queryAll('.hit').map((found) => found.textContent); }}"
        );
        Assert.Equal(["1", "2", "3"], texts!.Order(StringComparer.Ordinal).ToArray());
        // A selector that crosses a root matches nothing: each root is matched on its own.
        var crossing = await Window.InPageAsync<int>(
            $"() => {{ {Ops.QueryAll} return queryAll('#host .hit').length; }}"
        );
        Assert.Equal(0, crossing);
    }

    [Fact]
    public async Task Reads_computed_styles_and_how_much_of_a_box_its_scrollers_and_the_window_leave_in_view()
    {
        await Window.SetContentAsync(
            """
                  <body style="margin:0">
                  <p id="styled" style="color:rgb(255, 0, 0);font-weight:700">S</p>
                  <div style="width:100px;height:100px;overflow:hidden;position:relative">
                    <div id="half" style="width:100px;height:100px;margin-top:50px"></div>
                    <div id="scrolled-out" style="width:100px;height:50px;margin-top:500px"></div>
                    <div id="fixed" style="position:fixed;left:0;top:0;width:10px;height:10px"></div>
                  </div>
                  <div id="below" style="margin-top:5000px;width:10px;height:10px"></div>
                  <span id="boxless" style="display:none">N</span>
            """
        );
        AssertEqual(
            """{"color":"rgb(255, 0, 0)","font-weight":"700"}""",
            await Run(await Element("#styled"), Ops.ReadStyle, (object)new[] { "color", "font-weight" })
        );
        AssertEqual("""{"intersects":true,"ratio":0.5}""", await Run(await Element("#half"), Ops.ViewportIntersection));
        AssertEqual(
            """{"intersects":false,"ratio":0}""",
            await Run(await Element("#scrolled-out"), Ops.ViewportIntersection)
        );
        // A fixed box is the window's to clip, whatever scroller it sits in.
        AssertEqual("""{"intersects":true,"ratio":1}""", await Run(await Element("#fixed"), Ops.ViewportIntersection));
        AssertEqual("""{"intersects":false,"ratio":0}""", await Run(await Element("#below"), Ops.ViewportIntersection));
        AssertEqual(
            """{"intersects":false,"ratio":0}""",
            await Run(await Element("#boxless"), Ops.ViewportIntersection)
        );
    }
}
