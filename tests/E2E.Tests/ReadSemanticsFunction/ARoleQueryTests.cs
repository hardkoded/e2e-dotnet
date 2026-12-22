// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSemanticsFunction;

/// <summary>
/// Upstream's <c>describe('a role query')</c> of <c>packages/electron/tests/integration/locators.test.ts</c>, run on the shared
/// reader (<see cref="ReadSemantics.Function"/>) in a web page instead of through an Electron window's locator: the same
/// assertions over the same reads, with <see cref="ResolveExpressionOptions.OffTree"/> over the read's <c>ariaHidden</c> ids as
/// the Electron locator answers it. Partial: the selector answers themselves (a CSS selector matched in the page, forwarded
/// through the reader's <c>keep</c>) are #3171's, with the window; here a selector's match is the flat node it would return.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ARoleQueryTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private static LocatorExpression Role(string role, string? name = null, int? level = null) =>
        new()
        {
            Kind = "role",
            Role = role,
            Value = name,
            Level = level,
        };

    private static LocatorExpression Text(string text) => new() { Kind = "text", Value = text };

    /// <summary>The page read in <c>all</c> mode, assembled, with the off-tree predicate a role query answers with.</summary>
    private async Task<(
        SemanticNode Root,
        ResolveExpressionOptions Options,
        IReadOnlyList<RawObservedNode> Nodes
    )> ReadAllAsync()
    {
        var (nodes, ids) = await chromium.CaptureAllAsync();
        var offTree = new HashSet<string>(
            nodes
                .Select((node, index) => (node, ids[index]))
                .Where(pair => pair.node.AriaHidden)
                .Select(pair => pair.Item2)
        );
        var root = ProjectTree.AssembleTree(nodes, ids, null);
        var roleHidden = new HashSet<string>(
            nodes
                .Select((node, index) => (node, ids[index]))
                .Where(pair => pair.node.RoleHidden)
                .Select(pair => pair.Item2)
        );
        var options = new ResolveExpressionOptions
        {
            OffTree = node => offTree.Contains(node.Ref.Id),
            RoleHidden = node => roleHidden.Contains(node.Ref.Id),
        };
        return (root, options, nodes);
    }

    private static IReadOnlyList<SemanticNode> Locate(
        SemanticNode root,
        ResolveExpressionOptions options,
        LocatorExpression expression
    ) => ExpressionResolution.ResolveExpression(expression, [root], options);

    [Fact]
    public async Task Leaves_out_a_control_under_aria_hidden_which_a_text_query_still_finds_shown()
    {
        await chromium.Page.SetContentAsync(
            """<div aria-hidden="true"><button id="copy">Save</button></div><button>Save</button><div aria-hidden="TRUE"><span id="host"></span></div>"""
        );
        await chromium.Page.EvaluateAsync<object?>(
            "() => document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<button>Inner</button>'"
        );
        var (root, options, nodes) = await ReadAllAsync();

        Assert.Single(Locate(root, options, Role("button", "Save")));
        Assert.Empty(Locate(root, options, Role("button", "Inner")));
        Assert.Equal(2, Locate(root, options, Text("Save")).Count);
        // It paints, so it is visible: only the accessibility tree leaves it out. The flat read lists it, shown and off-tree.
        var copy = Assert.Single(nodes, node => node.AriaHidden && node.Attributes?.GetValueOrDefault("id") == "copy");
        Assert.False(copy.Hidden);
        Assert.True(Assert.Single(nodes, node => node.Role == "button" && node.Text == "Inner").AriaHidden);
    }

    [Fact]
    public async Task Leaves_out_a_control_a_slot_draws_under_aria_hidden_in_the_shadow_tree()
    {
        await chromium.Page.SetContentAsync(
            """<div id="host"><button>Slotted</button></div><button>Outside</button>"""
        );
        await chromium.Page.EvaluateAsync<object?>(
            "() => document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<div aria-hidden=\"true\"><slot></slot></div>'"
        );
        var (root, options, nodes) = await ReadAllAsync();

        Assert.Equal(["Outside"], Locate(root, options, Role("button")).Select(node => node.Name));
        // A selector still finds it: the flat read lists it, off-tree.
        Assert.True(Assert.Single(nodes, node => node.Name == "Slotted").AriaHidden);
    }

    [Fact]
    public async Task Finds_the_controls_of_a_form_that_has_one_named_children()
    {
        await chromium.Page.SetContentAsync("""<form><input name="children"><button>Submit</button></form>""");

        var tree = await chromium.CaptureAsync();
        Assert.Single(tree, node => node.Role == "button" && node.Name == "Submit");

        var (root, options, _) = await ReadAllAsync();
        Assert.Single(Locate(root, options, Role("button", "Submit")));
    }

    [Fact]
    public async Task Matches_a_level_only_where_the_element_states_one()
    {
        await chromium.Page.SetContentAsync(
            """<div role="heading">Bare</div><div role="heading" aria-level="2">Stated</div><h2>Tag</h2><h2 aria-level="5">TagWins</h2><ul><li aria-level="3">Item</li></ul>"""
        );
        var (root, options, nodes) = await ReadAllAsync();

        Assert.Equal(
            ["Stated", "Tag", "TagWins"],
            Locate(root, options, Role("heading", level: 2)).Select(node => node.Name)
        );
        Assert.Null(nodes.Single(node => node.Name == "Bare").Level);
        Assert.Equal(2, nodes.Single(node => node.Name == "TagWins").Level);
        Assert.Equal(["Item"], Locate(root, options, Role("listitem", level: 3)).Select(node => node.Text));
    }

    [Fact]
    public async Task Finds_a_checkbox_its_label_draws_and_not_one_a_display_none_ancestor_hides()
    {
        const string box = "style=\"position:absolute;width:0;height:0;margin:0;border:0;padding:0\"";
        await chromium.Page.SetContentAsync(
            $"""
            <label for="drawn">Drawn</label><input type="checkbox" id="drawn" {box}>
            <label for="gone">Gone</label><div style="display:none"><input type="checkbox" id="gone" {box}></div>
            <label for="unlisted">Unlisted</label><div hidden><span><input type="checkbox" id="unlisted" {box}></span></div>
            """
        );
        var (root, options, nodes) = await ReadAllAsync();

        Assert.Equal(["Drawn"], Locate(root, options, Role("checkbox")).Select(node => node.Name));
        // The reader calls it hidden (it has no box), and the role query above still finds it (roleHidden).
        Assert.True(nodes.Single(node => node.Name == "Drawn").Hidden);
        Assert.True(nodes.Single(node => node.Attributes?.GetValueOrDefault("id") == "gone").Hidden);
        Assert.True(nodes.Single(node => node.Attributes?.GetValueOrDefault("id") == "unlisted").Hidden);
    }

    // .NET-only: no upstream it reads the shared reader's tree mode and assembles it on the host; the web engine's observation
    // tests cover the same walk nested. Here the extraction itself: one flat list, one root, ids aligned.
    [Fact]
    public async Task Assembles_a_tree_mode_read_under_its_document_root()
    {
        await chromium.Page.SetContentAsync("""<h1>Title</h1><button>Save</button>""");
        var (nodes, ids) = await chromium.CaptureFunctionTreeAsync();

        var root = ProjectTree.AssembleTree(nodes, ids, null);

        Assert.Equal("document", root.Role);
        var button = Assert.Single(root.Children!, node => node.Role == "button");
        Assert.Equal("Save", button.Name);
        Assert.Contains(button.Ref.Id, ids);
    }
}
