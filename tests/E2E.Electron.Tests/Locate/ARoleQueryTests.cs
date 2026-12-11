// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Locate;

/// <summary>Ported from <c>describe('a role query')</c> in upstream's <c>packages/electron/tests/integration/locate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ARoleQueryTests(LocateWindow fixture) : IClassFixture<LocateWindow>
{
    private TestWindow Opened => fixture.Opened;

    private Task<IReadOnlyList<SemanticNode>> Locate(LocatorExpression expression) => fixture.LocateAsync(expression);

    [Fact]
    public async Task Leaves_out_a_control_under_aria_hidden_which_a_selector_and_a_text_query_still_find_shown()
    {
        await Opened.SetContentAsync(
            """<div aria-hidden="true"><button id="copy">Save</button></div><button>Save</button><div aria-hidden="TRUE"><span id="host"></span></div>"""
        );
        await Opened.InPageAsync<object>(
            "() => { document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<button>Inner</button>'; }"
        );
        Assert.Single(await Locate(LocateWindow.Role("button", "Save")));
        Assert.Empty(await Locate(LocateWindow.Role("button", "Inner")));
        Assert.Equal(2, (await Locate(LocateWindow.Text("Save"))).Count);
        // It paints, so it is visible: only the accessibility tree leaves it out.
        Assert.Equal(
            [("button", (bool?)null)],
            (await Locate(LocateWindow.Css("#copy"))).Select(node => (node.Role!, node.States?.Hidden))
        );
        // Scoped to the hidden subtree, a role query still finds nothing.
        Assert.Empty(
            await Locate(LocateWindow.Role("button", null) with { Parent = LocateWindow.Css("[aria-hidden=\"true\"]") })
        );
    }

    [Fact]
    public async Task Leaves_out_a_control_a_slot_draws_under_aria_hidden_in_the_shadow_tree()
    {
        await Opened.SetContentAsync("""<div id="host"><button>Slotted</button></div><button>Outside</button>""");
        await Opened.InPageAsync<object>(
            "() => { document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<div aria-hidden=\"true\"><slot></slot></div>'; }"
        );
        Assert.Equal(["Outside"], (await Locate(LocateWindow.Role("button", null))).Select(node => node.Name));
        Assert.Equal(["Slotted", "Outside"], (await Locate(LocateWindow.Css("button"))).Select(node => node.Name));
    }

    [Fact]
    public async Task Finds_the_controls_of_a_form_that_has_one_named_children()
    {
        await Opened.SetContentAsync("""<form><input name="children"><button>Submit</button></form>""");
        Assert.Single(await Locate(LocateWindow.Role("button", "Submit")));
    }

    [Fact]
    public async Task Matches_a_level_only_where_the_element_states_one()
    {
        await Opened.SetContentAsync(
            """<div role="heading">Bare</div><div role="heading" aria-level="2">Stated</div><h2>Tag</h2>"""
        );
        var level2 = LocatorExpression.ForRole("heading", null, new RoleOptions { Level = 2 });
        Assert.Equal(["Stated", "Tag"], (await Locate(level2)).Select(node => node.Name));
    }

    [Fact]
    public async Task Answers_in_the_order_a_selector_does_around_a_shadow_host()
    {
        await Opened.SetContentAsync("""<div id="host"><button>light</button></div><button>after</button>""");
        await Opened.InPageAsync<object>(
            "() => { document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<slot></slot><button>shadow</button>'; }"
        );
        string[] names = ["light", "shadow", "after"];
        Assert.Equal(names, (await Locate(LocateWindow.Role("button", null))).Select(node => node.Name));
        Assert.Equal(names, (await Locate(LocateWindow.Css("button"))).Select(node => node.Name));
    }

    [Fact]
    public async Task Finds_a_checkbox_its_label_draws_and_not_one_a_display_none_ancestor_hides()
    {
        const string box = "style=\"position:absolute;width:0;height:0;margin:0;border:0;padding:0\"";
        await Opened.SetContentAsync(
            $"""
            <label for="drawn">Drawn</label><input type="checkbox" id="drawn" {box}>
                  <label for="gone">Gone</label><div style="display:none"><input type="checkbox" id="gone" {box}></div>
                  <label for="unlisted">Unlisted</label><div hidden><span><input type="checkbox" id="unlisted" {box}></span></div>
            """
        );
        Assert.Equal(["Drawn"], (await Locate(LocateWindow.Role("checkbox", null))).Select(node => node.Name));
        Assert.Equal(
            [(bool?)true, true],
            (await Locate(LocateWindow.Css("#gone, #unlisted"))).Select(node => node.States?.Hidden)
        );
    }
}
