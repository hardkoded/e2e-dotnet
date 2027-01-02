// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Visibility;

namespace E2E.Tests.ReadNodeRoles;

[Collection(BrowserCollection.Name)]
public sealed class RoleMappingTests
{
    private const string Pixel = "data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAAAAAAALAAAAAABAAEAAAIBRAA7";

    private const string Nbsp = " ";

    // An empty block lays out to no height and is hidden; the role fixtures below are about roles, so their empty elements get a box.
    private const string EmptyBoxes = "[data-testid]:empty { min-width: 1px; min-height: 1px }";

    [Fact]
    public async Task Uses_the_first_recognized_role_token_and_falls_back_to_native_semantics()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <button role="unknown button" data-testid="fallback">Save</button>
                <button role="unknown widget" data-testid="native">Submit</button>
                <a href="/next" role="unknown button link" data-testid="first">Continue</a>
                <div role="unknown img" aria-label="Chart" data-testid="image" style="width:10px;height:10px"></div>
                <div role="unknown{Nbsp}button" aria-label="Not a role" data-testid="nbsp" style="width:10px;height:10px"></div>
                <table role="unknown grid"><tr><td data-testid="grid-cell">Cell</td></tr></table>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal(("button", "Save"), (nodes["fallback"].Role, nodes["fallback"].Name));
        Assert.Equal(("button", "Submit"), (nodes["native"].Role, nodes["native"].Name));
        Assert.Equal(("button", "Continue"), (nodes["first"].Role, nodes["first"].Name));
        Assert.Equal(("image", "Chart"), (nodes["image"].Role, nodes["image"].Name));
        Assert.Equal(("gridcell", "Cell"), (nodes["grid-cell"].Role, nodes["grid-cell"].Name));
        Assert.Contains("nbsp", nodes.Keys);
        Assert.Null(nodes["nbsp"].Role);

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(
                ["Save", "Submit", "Continue"],
                await session.Screen.GetByRole("button").AllTextContentsAsync()
            );
            Assert.Equal(["Cell"], await session.Screen.GetByRole("gridcell").AllTextContentsAsync());
        });
    }

    [Fact]
    public async Task Treats_an_opaque_background_as_paint_whatever_its_blue_channel()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <div data-testid="red" style="width:40px;height:40px;background-color:rgb(255,0,0)"></div>
                <div data-testid="black" style="width:40px;height:40px;background-color:rgb(0,0,0)"></div>
                <div data-testid="green" style="width:40px;height:40px;background-color:rgb(0,128,0)"></div>
                <div data-testid="blue" style="width:40px;height:40px;background-color:rgb(0,0,255)"></div>
                <div data-testid="clear" style="width:40px;height:40px;background-color:rgba(255,0,0,0)"></div>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal("box", nodes["red"].Role);
        Assert.Equal("box", nodes["black"].Role);
        Assert.Equal("box", nodes["green"].Role);
        Assert.Equal("box", nodes["blue"].Role);
        Assert.Null(nodes.GetValueOrDefault("clear")?.Role);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("closed")]
    public async Task Scopes_nested_shadow_landmarks_to_their_outer_article(string mode)
    {
        using var site = await TinySite.StartAsync(
            Page(
                $$"""
                <article><div id="card"></div></article>
                <div id="page"></div>
                <script>
                  const card = document.querySelector("#card").attachShadow({ mode: "{{mode}}" });
                  card.innerHTML = '<div id="nested"></div>';
                  card.querySelector("#nested").attachShadow({ mode: "{{mode}}" }).innerHTML =
                    '<header aria-label="Card" data-testid="card-header">Card</header><footer aria-label="Card footer" data-testid="card-footer">Foot</footer>';
                  document.querySelector("#page").attachShadow({ mode: "{{mode}}" }).innerHTML =
                    '<header aria-label="Page" data-testid="page-header">Page</header><footer aria-label="Page footer" data-testid="page-footer">Legal</footer>';
                </script>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Contains("card-header", nodes.Keys);
        Assert.Contains("card-footer", nodes.Keys);
        Assert.Null(nodes["card-header"].Role);
        Assert.Null(nodes["card-footer"].Role);
        Assert.Equal("banner", nodes["page-header"].Role);
        Assert.Equal("contentinfo", nodes["page-footer"].Role);

        if (mode == "open")
        {
            var session = await WebSemanticsTests.StartSessionAsync(site.Url);
            await WebSemanticsTests.RunAsync(session, async () =>
            {
                await session.Screen.NavigateAsync("/");
                Assert.Equal(["page-header"], await TestIdsAsync(session.Screen.GetByRole("banner")));
                Assert.Equal(["page-footer"], await TestIdsAsync(session.Screen.GetByRole("contentinfo")));
            });
        }
    }

    [Fact]
    public async Task Reads_the_expanded_state_of_a_details_group_from_its_open_attribute()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <details open data-testid="open"><summary>Shipping</summary><p>Ships tomorrow.</p></details>
                <details data-testid="closed"><summary>Returns</summary><p>Within 30 days.</p></details>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal(("group", true), (nodes["open"].Role, nodes["open"].States?.Expanded));
        Assert.Equal(("group", false), (nodes["closed"].Role, nodes["closed"].States?.Expanded));
    }

    [Fact]
    public async Task Lists_the_fallback_an_object_renders_when_its_resource_fails_and_not_the_fallback_of_an_object_that_shows_its_resource()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <object data="/missing.pdf" type="application/pdf"><p>Preview unavailable. <a href="#done">Download the PDF</a></p></object>
                <object data="/missing-retry.pdf" type="application/pdf"><div><button style="float:left">Retry preview</button></div></object>
                <object data="{Pixel}" type="image/gif" width="10" height="10"><a href="#shown">Image fallback</a></object>
                """
            )
        );
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await E2E.Expect.That(session.Screen.GetByRole("link")).ToHaveTextAsync(["Download the PDF"]);
            await E2E.Expect.That(session.Screen.GetByRole("button")).ToHaveTextAsync(["Retry preview"]);
        });
        Assert.Equal(
            ["Download the PDF", "Retry preview"],
            (await CaptureAsync(site.Url)).Where(node => node.Role is "link" or "button").Select(node => node.Name)
        );
    }

    [Fact]
    public async Task Reports_ARIA_img_as_image_alongside_the_img_element()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <style>{EmptyBoxes}</style>
                <img src="{Pixel}" alt="Logo" data-testid="picture">
                <div role="img" aria-label="Chart" data-testid="drawn"></div>
                <svg role="img" aria-label="Icon" width="10" height="10" data-testid="vector"></svg>
                <img src="{Pixel}" alt="">
                """
            )
        );
        var tree = await CaptureAsync(site.Url);
        var nodes = ByTestId(tree);
        Assert.Equal(("image", "Logo"), (nodes["picture"].Role, nodes["picture"].Name));
        Assert.Equal(("image", "Chart"), (nodes["drawn"].Role, nodes["drawn"].Name));
        Assert.Equal(("image", "Icon"), (nodes["vector"].Role, nodes["vector"].Name));

        // An empty alt marks decoration: the element is not an image and, with nothing else to say, not a node.
        Assert.Equal(["Logo", "Chart", "Icon"], tree.Where(node => node.Role == "image").Select(node => node.Name));
        Assert.DoesNotContain(tree, node => node.Role == "presentation");
    }

    [Fact]
    public async Task Infers_row_headers_from_data_cell_neighbors_and_respects_explicit_scopes()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <table><tr><th data-testid="row">Item</th><td>Value</td></tr></table>
                <table><tr><td>Value</td><th data-testid="last-row">Item</th></tr></table>
                <table><tr><th data-testid="column">Item</th><th>Value</th></tr></table>
                <table><tr><th scope="col" data-testid="scoped-column">Item</th><td>Value</td></tr></table>
                <table><tr><th scope="row" data-testid="scoped-row">Item</th><th>Value</th></tr></table>
                <table><tr><th data-testid="empty-data">Item</th><td></td></tr></table>
                <table><tr><th data-testid="child-data">Item</th><td><input aria-label="Value"></td></tr></table>
                <table><tr><th data-testid="single">Item</th></tr></table>
                <table><tr><th data-testid="single-column">Item</th></tr><tr><td>Value</td></tr></table>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        AssertRoles(
            nodes,
            new()
            {
                ["row"] = "rowheader",
                ["last-row"] = "rowheader",
                ["column"] = "columnheader",
                ["scoped-column"] = "columnheader",
                ["scoped-row"] = "rowheader",
                ["empty-data"] = "columnheader",
                ["child-data"] = "rowheader",
                ["single"] = null,
                ["single-column"] = "columnheader",
            }
        );

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(
                ["row", "last-row", "scoped-row", "child-data"],
                await TestIdsAsync(session.Screen.GetByRole("rowheader"))
            );
        });
    }

    [Fact]
    public async Task Reports_an_inline_svg_as_an_image_named_by_its_title_child_as_Playwright_does()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <input aria-label="Message">
                <div class="send-btn"><svg viewBox="0 0 24 24" width="24" height="24" data-testid="bare"><path d="M2 3 L22 12 L2 21 Z"/></svg></div>
                <svg width="10" height="10" data-testid="titled"><title>Close</title></svg>
                <svg width="10" height="10" aria-label="Labelled" data-testid="labelled"><title>Ignored</title></svg>
                <svg width="10" height="10" aria-hidden="true" data-testid="decorative"></svg>
                <svg width="10" height="10" role="presentation"><title>Decor</title></svg>
                <a href="/home" data-testid="home"><svg width="10" height="10" role="none"><title>Home</title></svg></a>
                """
            )
        );
        var tree = await CaptureAsync(site.Url);
        var nodes = ByTestId(tree);
        Assert.Equal("image", nodes["bare"].Role);
        Assert.Null(nodes["bare"].Name);
        Assert.Equal(("image", "Close"), (nodes["titled"].Role, nodes["titled"].Name));
        Assert.Equal(("image", "Labelled"), (nodes["labelled"].Role, nodes["labelled"].Name));
        Assert.False(nodes.ContainsKey("decorative"));
        // A presentational svg's title names nothing, not even the link around it.
        Assert.Equal("link", nodes["home"].Role);
        Assert.Null(nodes["home"].Name);
        Assert.DoesNotContain(tree, node => node.Role is "presentation" or "none");

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["bare", "titled", "labelled"], await TestIdsAsync(session.Screen.GetByRole("img")));
            Assert.Equal(
                "titled",
                await session.Screen.GetByRole("img", "Close", exact: true).GetAttributeAsync("data-testid")
            );
        });
    }

    [Fact]
    public async Task Ignores_a_presentational_role_a_focusable_control_or_a_global_ARIA_attribute_contradicts_as_getByRole_does()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <style>{EmptyBoxes}</style>
                <button role="none" data-testid="button">Delete</button>
                <a href="/home" role="presentation" data-testid="link">Home</a>
                <div role="presentation" aria-label="Toolbar" data-testid="named"></div>
                <div role="presentation" aria-checked="true" data-testid="state">Decorative state</div>
                <p role="none" aria-label="Lead" data-testid="paragraph">Lead</p>
                <img src="{Pixel}" alt="" tabindex="0" data-testid="focusable">
                <img src="{Pixel}" alt="" aria-label="Named decoration" data-testid="aria">
                <img src="{Pixel}" alt="" title="Titled decoration" data-testid="titled">
                <img src="{Pixel}" alt="" aria-checked="true" data-testid="scoped">
                <img src="{Pixel}" alt="" data-testid="decorative">
                <h2 role="none" tabindex="0junk" data-testid="junk">Junk</h2>
                <h2 role="none" tabindex="&#160;0" data-testid="nbsp">Nbsp</h2>
                <h2 role="none" tabindex="-1" data-testid="negative">Negative</h2>
                <button role="none" disabled data-testid="disabled">Disabled</button>
                <fieldset disabled><button role="none" data-testid="in-fieldset">In fieldset</button></fieldset>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal(("button", "Delete"), (nodes["button"].Role, nodes["button"].Name));
        Assert.Equal(("link", "Home"), (nodes["link"].Role, nodes["link"].Name));
        Assert.NotEqual("presentation", nodes["named"].Role);
        Assert.Equal("presentation", nodes["state"].Role);
        Assert.Equal("none", nodes["paragraph"].Role);
        Assert.Equal("image", nodes["focusable"].Role);
        Assert.Equal("image", nodes["aria"].Role);
        Assert.Equal("image", nodes["titled"].Role);
        Assert.Equal("presentation", nodes["scoped"].Role);
        Assert.Equal("presentation", nodes["decorative"].Role);
        Assert.Equal("none", nodes["junk"].Role);
        Assert.Equal("heading", nodes["nbsp"].Role);
        Assert.Equal("heading", nodes["negative"].Role);
        Assert.Equal("none", nodes["disabled"].Role);
        Assert.Equal("none", nodes["in-fieldset"].Role);

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(["nbsp", "negative"], await TestIdsAsync(session.Screen.GetByRole("heading")));
            Assert.Equal(["focusable", "aria", "titled"], await TestIdsAsync(session.Screen.GetByRole("img")));
            Assert.Equal(["button"], await TestIdsAsync(session.Screen.GetByRole("button")));
        });
    }

    [Fact]
    public async Task Drops_the_roles_of_rows_cells_and_list_items_under_a_presentational_table_or_list_as_getByRole_does()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <table role="presentation"><tbody data-testid="body"><tr data-testid="row"><td data-testid="cell">Billing</td><th data-testid="header">Head</th></tr></tbody></table>
                <table role="none"><tr data-testid="bare-row"><td data-testid="bare-cell">Free</td></tr></table>
                <table role="presentation"><thead data-testid="head"><tr data-testid="head-row"><th>Item</th><th>Price</th></tr></thead><tfoot data-testid="foot"><tr data-testid="foot-row"><td>Total</td><td>9</td></tr></tfoot></table>
                <table><tbody role="presentation" data-testid="plain-body"><tr data-testid="plain-row"><td data-testid="plain-cell">Plain</td></tr></tbody></table>
                <table role="presentation"><tr role="row" data-testid="explicit-row"><td data-testid="under-explicit-row">Explicit</td></tr></table>
                <table role="presentation" aria-label="Named"><tr data-testid="named-row"><td>Named</td></tr></table>
                <table role="presentation" aria-live="polite"><tr data-testid="conflict-row"><td data-testid="conflict-cell">Live</td></tr></table>
                <table role="none" tabindex="0"><tr data-testid="focusable-row"><td>Focusable</td></tr></table>
                <ul role="none"><li data-testid="item">Home</li><li role="listitem" data-testid="explicit-item">Docs</li></ul>
                <ol role="presentation"><li data-testid="step">Step<ul><li data-testid="nested">Nested</li></ul></li></ol>
                <div role="presentation"><li data-testid="stray">Stray</li></div>
                <table role="presentation"><tr data-testid="lone-row"><th data-testid="lone-header">Only</th></tr></table>
                <table role="none" aria-label="Labelled"><tr data-testid="labelled-row"><td data-testid="labelled-cell">Labelled</td></tr></table>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        AssertRoles(
            nodes,
            new Dictionary<string, string?>
            {
                ["body"] = "presentation",
                ["row"] = "presentation",
                ["cell"] = "presentation",
                ["header"] = "presentation",
                ["bare-row"] = "none",
                ["bare-cell"] = "none",
                ["head"] = "presentation",
                ["head-row"] = "presentation",
                ["foot"] = "presentation",
                ["foot-row"] = "presentation",
                ["plain-body"] = "presentation",
                ["plain-row"] = "presentation",
                ["plain-cell"] = "presentation",
                ["explicit-row"] = "row",
                ["under-explicit-row"] = "presentation",
                ["named-row"] = "presentation",
                ["conflict-row"] = "row",
                ["conflict-cell"] = "cell",
                ["focusable-row"] = "row",
                ["item"] = "none",
                ["explicit-item"] = "listitem",
                ["step"] = "presentation",
                ["nested"] = "listitem",
                ["stray"] = "listitem",
                ["lone-row"] = "presentation",
                ["lone-header"] = null,
                ["labelled-row"] = "row",
                ["labelled-cell"] = "cell",
            }
        );

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal([null, null, null], await TestIdsAsync(session.Screen.GetByRole("rowgroup")));
            Assert.Equal(
                ["explicit-row", "conflict-row", "focusable-row", "labelled-row"],
                await TestIdsAsync(session.Screen.GetByRole("row"))
            );
            Assert.Equal(
                ["conflict-cell", null, "labelled-cell"],
                await TestIdsAsync(session.Screen.GetByRole("cell"))
            );
            Assert.Empty(await TestIdsAsync(session.Screen.GetByRole("columnheader")));
            Assert.Empty(await TestIdsAsync(session.Screen.GetByRole("rowheader")));
            Assert.Equal(
                ["explicit-item", "nested", "stray"],
                await TestIdsAsync(session.Screen.GetByRole("listitem"))
            );
        });
    }

    [Fact]
    public async Task Applies_a_presentational_role_inside_an_editing_host_where_only_the_host_is_focusable()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <div contenteditable aria-label="Editor" data-testid="editor">
                  <h2 role="presentation" data-testid="editor-heading">Title</h2>
                  <img alt="" src="{Pixel}" data-testid="editor-image">
                </div>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal(("textbox", "Editor"), (nodes["editor"].Role, nodes["editor"].Name));
        Assert.Equal("presentation", nodes["editor-heading"].Role);
        Assert.Equal("presentation", nodes["editor-image"].Role);

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(0, await session.Screen.GetByRole("heading").CountAsync());
        });
    }

    [Fact]
    public async Task Passes_the_composite_widget_roles_through_from_role_attributes_and_names_their_items_from_content()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <style>{EmptyBoxes}</style>
                <div role="tablist" aria-label="Filter" data-testid="tablist">
                  <button role="tab" aria-selected="true" data-testid="tab">All</button>
                </div>
                <div role="tabpanel" aria-label="All items" data-testid="tabpanel"></div>
                <div role="toolbar" aria-label="Formatting" data-testid="toolbar">
                  <button aria-pressed="true">Bold</button>
                </div>
                <div role="menubar" data-testid="menubar">
                  <div role="menuitem" data-testid="menuitem">File</div>
                </div>
                <div role="menu" aria-label="View" data-testid="menu">
                  <div role="menuitemcheckbox" aria-checked="true" data-testid="check">Show grid</div>
                  <div role="menuitemradio" aria-checked="false" data-testid="radio">Compact</div>
                </div>
                <div role="tree" aria-label="Files" data-testid="tree">
                  <div role="treeitem" aria-expanded="false" data-testid="treeitem">src</div>
                </div>
                <div role="grid" aria-label="Sheet" data-testid="grid">
                  <div role="rowgroup" data-testid="rowgroup">
                    <div role="row" data-testid="row">
                      <div role="rowheader" data-testid="rowheader">1</div>
                      <div role="gridcell" data-testid="gridcell">A1</div>
                    </div>
                  </div>
                </div>
                <div role="radiogroup" aria-label="Plan" data-testid="radiogroup"></div>
                <div role="tooltip" data-testid="tooltip">Saves the draft</div>
                <div role="separator" data-testid="separator"></div>
                <div role="progressbar" aria-label="Upload" aria-valuenow="40" data-testid="progressbar"></div>
                <div role="spinbutton" aria-label="Quantity" aria-valuenow="2" data-testid="spinbutton"></div>
                <div role="meter" aria-label="Disk" aria-valuenow="50" data-testid="meter"></div>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        AssertRoles(
            nodes,
            new()
            {
                ["tablist"] = "tablist",
                ["tab"] = "tab",
                ["tabpanel"] = "tabpanel",
                ["toolbar"] = "toolbar",
                ["menubar"] = "menubar",
                ["menuitem"] = "menuitem",
                ["menu"] = "menu",
                ["check"] = "menuitemcheckbox",
                ["radio"] = "menuitemradio",
                ["tree"] = "tree",
                ["treeitem"] = "treeitem",
                ["grid"] = "grid",
                ["rowgroup"] = "rowgroup",
                ["row"] = "row",
                ["rowheader"] = "rowheader",
                ["gridcell"] = "gridcell",
                ["radiogroup"] = "radiogroup",
                ["tooltip"] = "tooltip",
                ["separator"] = "separator",
                ["progressbar"] = "progressbar",
                ["spinbutton"] = "spinbutton",
                ["meter"] = "meter",
            }
        );
        Assert.Equal(("Show grid", true), (nodes["check"].Name, nodes["check"].States!.Checked));
        Assert.Equal(("Compact", false), (nodes["radio"].Name, nodes["radio"].States!.Checked));
        Assert.Equal(("src", false), (nodes["treeitem"].Name, nodes["treeitem"].States!.Expanded));
        Assert.Equal("Saves the draft", nodes["tooltip"].Name);
    }

    [Fact]
    public async Task Lists_a_glyph_from_before_or_after_as_a_box_but_not_an_empty_overlay_a_transparent_glyph_or_a_glyph_inside_a_listed_link()
    {
        var nodes = await VisibilitySupport.ObserveTreeAsync(
            """
            <style>
              span, i { display: inline-block; position: relative; width: 32px; height: 32px }
              .close::before { content: "\00d7" }
              .glyph::after { content: "\e001" }
              .ripple::before { content: ""; position: absolute; inset: 0; background: black; opacity: 0 }
              .faded::before { content: "\00d7"; opacity: 0 }
              .card { position: relative; width: 200px; height: 100px }
              .card i { position: absolute; top: 0; right: 0 }
            </style>
            <span class="close"></span>
            <span class="glyph"></span>
            <span class="ripple"></span>
            <span class="faded"></span>
            <a href="/leave" title="Sign out"><i class="glyph"></i></a>
            <div class="card"><a href="/dismiss" aria-label="Dismiss"><i class="close"></i></a></div>
            <div class="card"><a href="/close" aria-label="Close" aria-owns="owned"><i class="close" id="owned"></i></a></div>
            """
        );
        Assert.Equal(["box", "box", "link", "box", "link"], nodes.SelectMany(Shapes));

        // The port also lists a node with no box, flagged as such, where upstream's tree leaves it out and lists what it holds.
        static IEnumerable<string> Shapes(SemanticNode node)
        {
            var children = (node.Children ?? []).SelectMany(Shapes).ToList();
            return node.Rect is { Width: > 0, Height: > 0 } || children.Count == 0
                ? [string.Join(' ', children.Prepend(node.Role ?? ""))]
                : children;
        }
    }

    [Fact]
    public async Task Reads_role_expanded_pressed_and_disabled_without_case_sensitivity()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <div role="Button" tabindex="0" data-testid="role">Save</div>
                <button role="unknown MenuItem" data-testid="token">File</button>
                <button aria-expanded="True" data-testid="expanded">Menu</button>
                <button aria-expanded="FALSE" data-testid="collapsed">Details</button>
                <button aria-pressed="TrUe" data-testid="pressed">Bold</button>
                <button aria-pressed="FALSE" data-testid="unpressed">Italic</button>
                <div role="button" aria-disabled="TRUE" tabindex="0" data-testid="disabled">Delete</div>
                <div role="Article"><header data-testid="article-header">Card</header></div>
                <div role="feed region"><header data-testid="feed-header">Updates</header></div>
                <section role="tabpanel" aria-label="Dashboard"><header data-testid="tabpanel-header">Account home</header></section>
                <article role="tabpanel" aria-label="Activity"><footer data-testid="tabpanel-footer">Last sign-in</footer></article>
                <header data-testid="page-header">Site</header>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        Assert.Equal("button", nodes["role"].Role);
        Assert.Equal("menuitem", nodes["token"].Role);
        Assert.True(nodes["expanded"].States?.Expanded);
        Assert.False(nodes["collapsed"].States?.Expanded);
        Assert.True(nodes["pressed"].States?.Pressed);
        Assert.False(nodes["unpressed"].States?.Pressed);
        Assert.True(nodes["disabled"].States?.Disabled);
        Assert.Null(nodes["article-header"].Role);
        Assert.Equal("banner", nodes["feed-header"].Role);
        Assert.Equal("banner", nodes["tabpanel-header"].Role);
        Assert.Equal("contentinfo", nodes["tabpanel-footer"].Role);
        Assert.Equal("banner", nodes["page-header"].Role);

        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            Assert.Equal(1, await session.Screen.GetByRole("button", "Save").CountAsync());
            Assert.Equal(1, await session.Screen.GetByRole("menuitem", "File").CountAsync());
        });
    }

    [Fact]
    public async Task Lists_what_aria_owns_names_under_its_owner_the_way_Playwright_ariaSnapshot_does()
    {
        using var site = await TinySite.StartAsync(
            Page(
                """
                <div role="tree" aria-label="Pinned guides" aria-owns="pinned" data-testid="tree"></div>
                <div role="group" aria-label="A" id="a" aria-owns="b" data-testid="a"><button>In A</button></div>
                <div role="group" aria-label="B" id="b" aria-owns="a" data-testid="b"><button>In B</button></div>
                <div role="treeitem" id="pinned" aria-level="1" tabindex="0" data-testid="pinned">Deployment</div>
                <div role="group" aria-label="Actions"><button id="first">First</button><button>Second</button></div>
                <div hidden aria-owns="first"></div>
                <div role="group" aria-label="G" aria-owns="covered"><button>Own</button></div>
                <div aria-hidden="true"><button id="covered">Covered</button></div>
                <div role="group" aria-label="Picked" aria-owns="picked"><button>Clear</button></div>
                <select size="2" aria-label="Choices"><option id="picked">One</option><option>Two</option></select>
                <select size="2" aria-label="Late"><option id="late">Three</option><option>Four</option></select>
                <div role="group" aria-label="Later" aria-owns="late"><button>Reset</button></div>
                <button id="early">Early</button>
                <div role="tree" aria-label="Late tree" aria-owns="early"></div>
                """
            )
        );
        await using var engine = await WebSemanticsTests.OpenAsync(site.Url, new WebEngineOptions { Headless = true });
        var roots = (await engine.ObserveAsync(CancellationToken.None)).Roots;

        static string Shape(SemanticNode node) =>
            $"{node.Name}({string.Join(",", (node.Children ?? []).Select(Shape))})";
        Assert.Equal(
            [
                "Pinned guides(Deployment())",
                "A(In A(),B(In B()))",
                "Actions(First(),Second())",
                "G(Own())",
                "Picked(Clear(),One())",
                "Choices(Two())",
                "Late(Three(),Four())",
                "Later(Reset())",
                "Early()",
                "Late tree()",
            ],
            roots.Select(Shape)
        );
        Assert.NotEqual(true, roots[0].States?.Hidden);
    }

    [Fact]
    public async Task Derives_the_vocabulary_roles_from_HTML_semantics_the_way_HTML_AAM_does()
    {
        using var site = await TinySite.StartAsync(
            Page(
                $"""
                <style>{EmptyBoxes}</style>
                <header data-testid="page-header">Site</header>
                <nav data-testid="nav"></nav>
                <main data-testid="main">
                  <article data-testid="article"><header data-testid="article-header">Post</header></article>
                  <section aria-label="Pricing" data-testid="named-section"></section>
                  <section data-testid="plain-section">Unnamed</section>
                  <form aria-label="Sign in" data-testid="named-form"><input aria-label="User"></form>
                  <form data-testid="plain-form"><input aria-label="Query"></form>
                  <fieldset data-testid="fieldset"><legend>Notifications</legend></fieldset>
                  <details data-testid="details"><summary>More</summary>Body</details>
                  <figure data-testid="figure"><figcaption>Figure one</figcaption></figure>
                  <hr data-testid="rule">
                  <menu data-testid="menu"><li data-testid="menu-item">Cut</li></menu>
                  <progress value="3" max="10" aria-label="Upload" data-testid="progress"></progress>
                  <meter value="0.5" aria-label="Disk" data-testid="meter"></meter>
                  <input type="number" aria-label="Quantity" value="2" data-testid="number">
                  <table data-testid="table">
                    <caption>Scores</caption>
                    <thead data-testid="thead"><tr><th data-testid="col">Name</th></tr></thead>
                    <tbody data-testid="tbody"><tr><th scope="row" data-testid="rowhead">Ada</th><td data-testid="cell">1</td></tr></tbody>
                  </table>
                  <address data-testid="address">Somewhere</address>
                </main>
                <aside data-testid="aside">Related</aside>
                <footer data-testid="page-footer">Legal</footer>
                """
            )
        );
        var nodes = ByTestId(await CaptureAsync(site.Url));
        AssertRoles(
            nodes,
            new()
            {
                ["page-header"] = "banner",
                ["nav"] = "navigation",
                ["main"] = "main",
                ["article"] = "article",
                ["article-header"] = null,
                ["named-section"] = "region",
                ["plain-section"] = null,
                ["named-form"] = "form",
                ["plain-form"] = null,
                ["fieldset"] = "group",
                ["details"] = "group",
                ["figure"] = "figure",
                ["rule"] = "separator",
                ["menu"] = "list",
                ["menu-item"] = "listitem",
                ["progress"] = "progressbar",
                ["meter"] = "meter",
                ["number"] = "spinbutton",
                ["table"] = "table",
                ["thead"] = "rowgroup",
                ["col"] = "columnheader",
                ["tbody"] = "rowgroup",
                ["rowhead"] = "rowheader",
                ["cell"] = "cell",
                ["address"] = "group",
                ["aside"] = "complementary",
                ["page-footer"] = "contentinfo",
            }
        );
        Assert.Equal(("Quantity", "2"), (nodes["number"].Name, nodes["number"].Value));
        Assert.Equal("Upload", nodes["progress"].Name);

        // A legend, a figcaption, and a caption name their parent, so the node the reader
        // reports carries the name the role selector matched on.
        Assert.Equal("Notifications", nodes["fieldset"].Name);
        Assert.Equal("Figure one", nodes["figure"].Name);
        Assert.Equal("Scores", nodes["table"].Name);
        Assert.Null(nodes["details"].Name);
    }

    private static string Page(string body) => $"<!DOCTYPE html><html><body>{body}</body></html>";

    private static async Task<List<SemanticNode>> CaptureAsync(string url)
    {
        await using var engine = await WebSemanticsTests.OpenAsync(url, new WebEngineOptions { Headless = true });
        return WebSemanticsTests.Flatten((await engine.ObserveAsync(CancellationToken.None)).Roots).ToList();
    }

    private static Dictionary<string, SemanticNode> ByTestId(IEnumerable<SemanticNode> tree) =>
        tree.Where(node => node.TestId is not null).ToDictionary(node => node.TestId!);

    // As upstream's toEqual, an expected null role holds when the node is missing or has no role.
    private static void AssertRoles(Dictionary<string, SemanticNode> nodes, Dictionary<string, string?> expected)
    {
        Assert.Equal(
            expected.Where(entry => entry.Value is not null).OrderBy(entry => entry.Key, StringComparer.Ordinal),
            nodes
                .Where(entry => entry.Value.Role is not null)
                .Select(entry => KeyValuePair.Create(entry.Key, entry.Value.Role))
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
        );
    }

    private static async Task<List<string?>> TestIdsAsync(Locator locator)
    {
        var testIds = new List<string?>();
        foreach (var match in await locator.AllAsync())
        {
            testIds.Add(await match.GetAttributeAsync("data-testid"));
        }

        return testIds;
    }
}
