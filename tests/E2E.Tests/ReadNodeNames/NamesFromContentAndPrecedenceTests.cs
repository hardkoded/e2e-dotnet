// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ReadNodeNames;

[Collection(BrowserCollection.Name)]
public sealed class NamesFromContentAndPrecedenceTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_an_embedded_control_by_its_value_as_the_role_selector_does()
    {
        const string html = """
            <button data-testid="textbox">Flash the screen <input value="3"> times</button>
            <button data-testid="search">Find <input type="search" value="q"> now</button>
            <button data-testid="textarea">Note <textarea>hi</textarea> end</button>
            <button data-testid="aria-label-ignored">Name <input aria-label="ignored" value="v"> end</button>
            <button data-testid="select">Pick <select><option>A</option><option selected>B</option></select> now</button>
            <button data-testid="option-label">Pick <select><option label="Large">L</option></select> now</button>
            <div role="button" data-testid="no-selection">Choose <select><option>A</option><option>B</option></select> now</div>
            <div role="button" data-testid="multiple">Pick <select multiple><option selected>A</option><option selected>B</option></select> now</div>
            <div role="button" data-testid="aria-listbox">Pick <div role="listbox"><div role="option" aria-selected="true">X</div><div role="option">Y</div></div> now</div>
            <div role="button" data-testid="datalist">Find <input list="choices" value="dv"><datalist id="choices"><option>o</option></datalist> now</div>
            <button data-testid="range">Vol <input type="range" min="0" max="10" value="4"> end</button>
            <button data-testid="valuetext">Bass <input type="range" aria-valuetext="four" min="0" max="10" value="4"> end</button>
            <div role="button" data-testid="no-value-attribute">Volume <input type="range" min="0" max="10"> end</div>
            <div role="button" data-testid="spinbutton">Count <input type="number" value="7"> end</div>
            <div role="button" data-testid="progress">Load <progress value="30" max="100"></progress> end</div>
            <div role="button" data-testid="checkbox">Agree <input type="checkbox"> end</div>
            <div role="button" data-testid="hidden-control">Gain <input value="zz" style="display:none"> end</div>
            <div role="button" data-testid="aria-hidden-control">Level <input value="zz" aria-hidden="true"> end</div>
            <span id="count">Count <input value="2"> rows</span><button aria-labelledby="count" data-testid="referenced">z</button>
            <label for="qty">Qty <input value="5"> items</label><input id="qty" data-testid="label-for">
            <label>Inside <input value="9" data-testid="own-label"></label>
            <table>
              <tr data-testid="labelled-checkbox"><td><input type="checkbox" id="done"></td><td>Audit</td></tr>
              <tr data-testid="file"><td>Report</td><td><input type="file"></td></tr>
              <tr data-testid="image-submit"><td>Statement</td><td><input type="image" src="{{Pixel}}" width="20" height="20"></td></tr>
            </table>
            <label for="done">Done</label>
            """;
        var cases = new (string TestId, string Role, string Name)[]
        {
            ("textbox", "button", "Flash the screen 3 times"),
            ("search", "button", "Find q now"),
            ("textarea", "button", "Note hi end"),
            // An embedded control's value comes before its aria-label.
            ("aria-label-ignored", "button", "Name v end"),
            ("select", "button", "Pick B now"),
            ("option-label", "button", "Pick Large now"),
            ("no-selection", "button", "Choose A now"),
            ("multiple", "button", "Pick A B now"),
            ("aria-listbox", "button", "Pick X now"),
            ("datalist", "button", "Find dv now"),
            ("range", "button", "Vol 4 end"),
            ("valuetext", "button", "Bass four end"),
            ("no-value-attribute", "button", "Volume end"),
            ("spinbutton", "button", "Count 7 end"),
            ("progress", "button", "Load 30 end"),
            ("checkbox", "button", "Agree end"),
            ("hidden-control", "button", "Gain end"),
            ("aria-hidden-control", "button", "Level end"),
            ("referenced", "button", "Count 2 rows"),
            ("label-for", "textbox", "Qty 5 items"),
            // A control inside its own label is the name's subject, never part of it.
            ("own-label", "textbox", "Inside"),
            // A control that adds no value adds its label, or a file input its button's text.
            ("labelled-checkbox", "row", "Done Audit"),
            ("file", "row", "Report Choose File"),
            ("image-submit", "row", "Statement Submit"),
        };
        await AssertNamesAsync(html, cases);
    }

    [Fact]
    public async Task Leaves_the_alt_text_and_labels_of_the_parts_a_native_select_does_not_draw_out_of_an_options_name()
    {
        await chromium.Page.SetContentAsync(
            $$"""
            <table><tr data-testid="row"><td>Language</td><td><select aria-label="Language">
              <option data-testid="img"><img src="{{Pixel}}" alt="Germany flag"> Deutsch</option>
              <option data-testid="svg"><svg role="img" aria-label="France flag" width="9" height="9"></svg> Français</option>
              <option data-testid="svg-title"><svg width="9" height="9"><title>Spain flag</title></svg> Español</option>
              <option data-testid="titled"><i title="Italy flag"></i> Italiano</option>
              <option data-testid="span">Nederlands <span>NL</span></option>
              <option data-testid="contents"><span style="display: contents"><img src="{{Pixel}}" alt="Austria flag"></span> Österreich</option>
            </select></td></tr></table>
            <select size="5"><option data-testid="listbox"><img src="{{Pixel}}" alt="Japan flag"> 日本語</option></select>
            <style>.custom, .custom::picker(select) { appearance: base-select }</style>
            <select class="custom" aria-label="Region"><option data-testid="drawn"><span style="display: contents"><img src="{{Pixel}}" alt="Swiss flag"></span> Schweiz</option></select>
            """
        );
        await chromium.Page.Locator(".custom").ClickAsync();
        await chromium.Page.WaitForFunctionAsync("() => document.querySelector('.custom').matches(':open')");
        var byTestId = await CaptureByTestIdAsync();
        var cases = new (string TestId, string Role, string Name)[]
        {
            ("img", "option", "Deutsch"),
            ("svg", "option", "Français"),
            ("svg-title", "option", "Español"),
            ("titled", "option", "Italiano"),
            ("listbox", "option", "日本語"),
            ("contents", "option", "Österreich"),
            ("drawn", "option", "Swiss flag Schweiz"),
            ("row", "row", "Language Deutsch"),
        };
        foreach (var (testId, role, name) in cases)
        {
            Assert.True(
                byTestId.TryGetValue(testId, out var node) && node.Role == role && node.Name == name,
                $"{testId}: {node?.Role} \"{node?.Name}\""
            );
            Assert.Equal([testId], await LocatedTestIdsAsync(role, name));
        }
        Assert.True(
            byTestId["span"].Role == "option" && byTestId["span"].Name == "Nederlands NL",
            byTestId["span"].Name
        );
    }

    [Fact]
    public async Task Keeps_an_embedded_controls_value_out_of_the_getByLabel_match_and_a_secure_fields_value_out_of_every_name()
    {
        await chromium.Page.SetContentAsync(
            """
            <label for="qty">Qty <input value="5"> items</label><input id="qty" data-testid="label-for">
            <button data-testid="secure">Unlock <input type="password" value="hunter2"> now</button>
            <label for="pin">PIN <input type="password" value="hunter2"> field</label><input id="pin" data-testid="secure-label">
            """
        );
        var nodes = await chromium.CaptureAsync();
        // Not ported: the label text upstream reads apart from the name (`labels` is ["Qty items"]); the
        // port has no label text, and its getByLabel matches the accessible name.
        Assert.Equal(
            "label-for",
            await chromium
                .Page.GetByLabel("Qty items", new PageGetByLabelOptions { Exact = true })
                .GetAttributeAsync("data-testid")
        );
        Assert.Equal("Unlock now", nodes.Single(node => node.TestId == "secure").Name);
        Assert.Equal("PIN field", nodes.Single(node => node.TestId == "secure-label").Name);
        Assert.DoesNotContain("hunter2", JsonSerializer.Serialize(nodes), StringComparison.Ordinal);
    }

    private const string Pixel = "data:image/gif;base64,R0lGODlhAQABAAAAACw=";

    [Fact]
    public async Task Names_a_control_from_its_descendants_the_way_the_role_selector_does_aria_label_alt_content_then_title()
    {
        await AssertNamesAsync(
            $$"""
            <button data-testid="img"><img src="{{Pixel}}" alt="Search"></button>
            <button data-testid="svg"><svg aria-label="Close" width="10" height="10"></svg></button>
            <button data-testid="nested"><span><img src="{{Pixel}}" alt="Deep"></span></button>
            <button data-testid="labelled-span"><span aria-label="Inner"><b>Bold</b></span></button>
            <button data-testid="mixed"><img src="{{Pixel}}" alt="Search">Go</button>
            <button data-testid="blocks"><div>A</div><div>B</div></button>
            <button data-testid="titled"><span title="Settings"></span></button>
            <button data-testid="text-over-title"><span title="Tip">Visible</span></button>
            <button data-testid="hidden"><img src="{{Pixel}}" alt="Hidden" style="display:none"><span aria-hidden="true">x</span><img src="{{Pixel}}" alt="Kept"></button>
            <a href="#" data-testid="link"><img src="{{Pixel}}" alt="Home"></a>
            <input type="image" src="{{Pixel}}" alt="Go" data-testid="image-input">
            <button data-testid="presentational-alt"><img src="{{Pixel}}" role="presentation" alt="icon">Dismiss</button>
            <button data-testid="presentational-title"><span role="none" title="Tip"></span>Open</button>
            <button data-testid="presentational-svg"><svg role="presentation" width="10" height="10"><title>Star icon</title></svg>Bookmark guide</button>
            <button data-testid="svg-desc"><svg role="presentation" width="10" height="10"><desc>Five points</desc></svg>Save</button>
            """,
            [
                ("img", "button", "Search"),
                ("svg", "button", "Close"),
                ("nested", "button", "Deep"),
                ("labelled-span", "button", "Inner"),
                ("mixed", "button", "SearchGo"),
                ("blocks", "button", "A B"),
                ("titled", "button", "Settings"),
                ("text-over-title", "button", "Visible"),
                ("hidden", "button", "Kept"),
                ("link", "link", "Home"),
                ("image-input", "button", "Go"),
                // A presentational icon has no alt or title of its own to add.
                ("presentational-alt", "button", "Dismiss"),
                ("presentational-title", "button", "Open"),
                ("presentational-svg", "button", "Bookmark guide"),
                ("svg-desc", "button", "Save"),
            ]
        );
    }

    [Fact]
    public async Task Reads_aria_labelledby_before_aria_label_and_either_before_a_label_element()
    {
        await AssertNamesAsync(
            $$"""
            <span id="heading">Shipping address</span>
            <input aria-labelledby="heading" aria-label="Address" data-testid="referenced">
            <label for="named">Label text</label><input id="named" aria-label="Aria text" data-testid="labelled">
            <span id="first">First</span><span id="second"><img src="{{Pixel}}" alt="Pic"></span>
            <button aria-labelledby="first second" data-testid="two-references">x</button>
            <span id="delivery">Recovery code delivery</span>
            <label for="destination" aria-labelledby="delivery">Delivery method</label><input id="destination" data-testid="label-referenced">
            <fieldset data-testid="legend-labelled"><legend aria-label="Account recovery">Backup settings</legend></fieldset>
            <label for="email" title="Email"></label><input id="email" data-testid="label-titled">
            <fieldset id="address"><legend>Home address</legend><label>Street <input value="12 Ocean Dr"></label></fieldset>
            <button aria-labelledby="edit-label address" data-testid="fieldset-referenced"><span id="edit-label">Edit</span></button>
            <fieldset id="billing"><legend hidden>Billing address</legend><label>Street <input value="1 Bay Rd"></label></fieldset>
            <button aria-labelledby="billing" data-testid="hidden-legend-referenced">Edit</button>
            <span id="contact-note">Note</span><fieldset id="contact" aria-labelledby="contact-note"><legend>Contact</legend>Details</fieldset>
            <button aria-labelledby="contact" data-testid="labelled-fieldset-referenced">Edit</button>
            """,
            [
                ("referenced", "textbox", "Shipping address"),
                ("labelled", "textbox", "Aria text"),
                ("two-references", "button", "First Pic"),
                ("label-referenced", "textbox", "Recovery code delivery"),
                ("legend-labelled", "group", "Account recovery"),
                ("label-titled", "textbox", "Email"),
                ("fieldset-referenced", "button", "Edit Home address"),
                ("hidden-legend-referenced", "button", "Billing address"),
                ("labelled-fieldset-referenced", "button", "Contact Details"),
            ],
            async playwright =>
                Assert.Equal(
                    0,
                    await playwright
                        .Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Address", Exact = true })
                        .CountAsync()
                )
        );
    }

    [Fact]
    public async Task Reads_a_referenced_target_whole_when_it_is_hidden_by_its_own_aria_label_and_drops_hidden_parts_of_a_shown_one()
    {
        await AssertNamesAsync(
            """
            <button aria-labelledby="l1" aria-label="Delete" data-testid="hidden-reference"><span id="l1" hidden>Delete account</span></button>
            <button aria-labelledby="l2" aria-label="Delete" data-testid="aria-hidden-reference"><span id="l2" aria-hidden="true">Remove account</span></button>
            <button aria-labelledby="l3" data-testid="nested-hidden-reference">x</button>
            <div hidden><span id="l3">Deep <i style="display:none">gone</i>label</span></div>
            <button aria-labelledby="l4" data-testid="shown-reference">x</button>
            <span id="l4">Shown <i style="display:none">gone</i></span>
            <button aria-labelledby="l9" data-testid="zero-size-reference">x</button>
            <span id="l9" style="position:absolute;width:0;height:0">Permissions<span aria-hidden="true"> gear</span></span>
            <button aria-labelledby="l10" data-testid="aria-hidden-contents-reference">x</button>
            <span id="l10" style="display:contents" aria-hidden="true">Hidden contents</span>
            <button aria-labelledby="l5" data-testid="labelled-reference">x</button>
            <span id="l5" aria-label="Own label">Text</span>
            <button aria-labelledby="l6" data-testid="aria-hidden-ancestor-reference">x</button>
            <div aria-hidden="true"><span id="l6">Label <i style="display:none">gone</i></span></div>
            <button aria-labelledby="l7" data-testid="unslotted-reference">Copy</button>
            <x-tip id="l7" hidden>Copy link</x-tip>
            <button aria-labelledby="l8" data-testid="shown-unslotted-reference">x</button>
            <x-tip id="l8">Unslotted</x-tip>
            <button aria-labelledby="l11" data-testid="hidden-svg-reference">Details</button>
            <svg id="l11" style="display:none"><desc>Sales</desc><text>Up 20%</text></svg>
            <button aria-labelledby="l12" data-testid="shown-svg-reference">Details</button>
            <svg id="l12" width="10" height="10"><desc>Costs</desc><text>Down 5%</text></svg>
            <script>
              document.getElementById('l7').attachShadow({ mode: 'open' });
              document.getElementById('l8').attachShadow({ mode: 'open' }).innerHTML = 'Drawn';
            </script>
            """,
            [
                ("hidden-reference", "button", "Delete account"),
                ("aria-hidden-reference", "button", "Remove account"),
                ("nested-hidden-reference", "button", "Deep gone label"),
                ("shown-reference", "button", "Shown"),
                ("labelled-reference", "button", "Own label"),
                // An aria-hidden ancestor hides the target as its own attribute would, so it is read whole.
                ("aria-hidden-ancestor-reference", "button", "Label gone"),
                ("zero-size-reference", "button", "Permissions"),
                ("aria-hidden-contents-reference", "button", "Hidden contents"),
                ("unslotted-reference", "button", "Copy link"),
                ("shown-unslotted-reference", "button", "Drawn"),
                ("hidden-svg-reference", "button", "Sales Up 20%"),
                ("shown-svg-reference", "button", "Down 5%"),
            ]
        );
    }

    [Fact]
    public async Task Resolves_an_aria_labelledby_id_in_the_elements_own_shadow_tree_not_the_document()
    {
        await AssertNamesAsync(
            """
            <span id="l">Outside</span>
            <x-host></x-host>
            <script>
              const root = document.querySelector('x-host').attachShadow({ mode: 'open' });
              root.innerHTML = '<span id="l">Inside</span><button aria-labelledby="l" data-testid="inside">x</button>';
            </script>
            """,
            [("inside", "button", "Inside")]
        );
    }

    [Fact]
    public async Task Follows_a_descendant_reference_in_a_name_from_content_once_per_element_and_never_from_inside_another()
    {
        await AssertNamesAsync(
            """
            <button data-testid="svg-reference"><svg aria-labelledby="t1" width="10" height="10"><title id="t1">Close</title></svg>Icon</button>
            <button data-testid="block-svg-reference"><svg aria-labelledby="t2" style="display:block" width="10" height="10"><title id="t2">Close</title></svg>Icon</button>
            <button data-testid="svg-title"><svg width="10" height="10"><title>Svg title</title></svg></button>
            <button data-testid="two-references"><span aria-labelledby="p1 p2"></span></button>
            <span id="p1">One</span><span id="p2">Two</span>
            <button data-testid="hidden-target"><span aria-labelledby="p3"></span></button>
            <span id="p3" hidden>Hidden target</span>
            <button data-testid="cycle"><span id="c1" aria-labelledby="c2">A</span><span id="c2" aria-labelledby="c1">B</span></button>
            <button id="ancestor" data-testid="ancestor-reference"><span aria-labelledby="ancestor">A</span>B</button>
            <button id="me" aria-labelledby="me" data-testid="self-reference">Self</button>
            <button data-testid="descendant-self-reference"><span id="act" aria-labelledby="act p1">Download</span></button>
            <button aria-labelledby="r1" data-testid="nested-reference">x</button>
            <span id="r1"><span aria-labelledby="r2">Ref text</span></span><span id="r2">Nested</span>
            """,
            [
                ("svg-reference", "button", "CloseIcon"),
                ("block-svg-reference", "button", "Close Icon"),
                ("svg-title", "button", "Svg title"),
                ("two-references", "button", "One Two"),
                ("hidden-target", "button", "Hidden target"),
                ("cycle", "button", "B"),
                ("ancestor-reference", "button", "AB"),
                ("self-reference", "button", "Self"),
                ("descendant-self-reference", "button", "Download One"),
                ("nested-reference", "button", "Ref text"),
            ]
        );
    }

    [Fact]
    public async Task Reads_a_descendants_content_only_when_its_role_is_named_from_content_or_is_text_or_structure()
    {
        await AssertNamesAsync(
            """
            <ul role="tree" aria-label="Files">
              <li role="treeitem" aria-expanded="true" data-testid="parent"><span>src</span>
                <ul role="group">
                  <li role="treeitem" aria-expanded="true" data-testid="nested"><span>lib</span><ul role="group"><li role="treeitem">a.ts</li></ul></li>
                </ul>
              </li>
            </ul>
            <div role="tablist"><button role="tab" aria-selected="true" data-testid="badge">Inbox <span role="status">3</span></button></div>
            <button data-testid="emoji"><span role="img">*</span> Party</button>
            <a href="#" data-testid="figure"><figure><img src="data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAAAAAAALAAAAAABAAEAAAIBRAA7" alt="Cat"><figcaption>A cat</figcaption></figure></a>
            <a href="#" title="Open story" data-testid="article"><article>Story</article></a>
            <a href="#" title="Quote" data-testid="blockquote"><blockquote>Quote text</blockquote></a>
            <a href="#" data-testid="address"><address>1 Main St</address></a>
            <h2 data-testid="note">Title <span role="note" title="Aside">Note text</span></h2>
            <a href="#" data-testid="structure"><p>Read <strong>more</strong></p><ul><li>about it</li></ul></a>
            <button aria-labelledby="reference" data-testid="reference">x</button><span id="reference">Sent <span role="status">4</span></span>
            <table><tr><td data-testid="nested-table"><table><caption>Tracking events</caption><tr><td>Delivered</td></tr></table></td></tr></table>
            <table><tr><td data-testid="hidden-figcaption">ACME<figure><figcaption hidden>Rising</figcaption><canvas></canvas></figure></td></tr></table>
            """,
            [
                ("parent", "treeitem", "src"),
                ("nested", "treeitem", "lib"),
                ("badge", "tab", "Inbox"),
                ("emoji", "button", "Party"),
                ("figure", "link", "A cat"),
                ("article", "link", "Open story"),
                ("blockquote", "link", "Quote"),
                ("address", "link", "1 Main St"),
                ("note", "heading", "Title Aside"),
                ("structure", "link", "Read more about it"),
                ("reference", "button", "Sent 4"),
                ("nested-table", "cell", "Tracking events"),
                ("hidden-figcaption", "cell", "ACME Rising"),
            ]
        );
    }

    [Fact]
    public async Task Partial_Names_every_role_accname_allows_from_content_a_shadow_tree_included_and_a_reset_or_labelled_submit_input_by_its_value_or_default()
    {
        var html = """
            <div role="checkbox" aria-checked="false" data-testid="checkbox">Remember me</div>
            <span role="radio" aria-checked="true" data-testid="radio">Monthly</span>
            <div role="switch" aria-checked="false" data-testid="switch">Dark mode</div>
            <table>
              <tr><th data-testid="columnheader">Price</th><th scope="row" data-testid="rowheader">Ada</th><td data-testid="cell">42</td></tr>
            </table>
            <div role="grid"><div role="row" data-testid="row"><div role="gridcell" data-testid="gridcell">A1</div></div></div>
            <x-button role="button" tabindex="0" data-testid="custom-button"><span slot="icon">*</span></x-button>
            <x-label role="button" tabindex="0" data-testid="slotted-button">Slotted</x-label>
            <x-action role="button" tabindex="0" data-testid="closed-slotted-button">Save</x-action>
            <input type="reset" value="Clear" data-testid="reset-value">
            <input type="reset" data-testid="reset-default">
            <input type="submit" data-testid="submit-default">
            <button data-testid="plain">Plain</button>
            <input type="submit" value="Send" data-testid="submit-value">
            <label for="start">Ready?</label> <input type="submit" id="start" value="Start quiz" data-testid="submit-labelled">
            <script>
              document.querySelector('x-button').attachShadow({ mode: 'open' }).innerHTML = '<slot name="icon"></slot><span>Custom</span>';
              document.querySelector('x-label').attachShadow({ mode: 'open' }).innerHTML = '<b>[</b><slot></slot><b>]</b>';
              document.querySelector('x-action').attachShadow({ mode: 'closed' }).innerHTML = '<b>[</b><slot></slot><b>]</b>';
            </script>
            """;
        await AssertNamesAsync(
            html,
            [
                ("checkbox", "checkbox", "Remember me"),
                ("radio", "radio", "Monthly"),
                ("switch", "switch", "Dark mode"),
                ("columnheader", "columnheader", "Price"),
                ("rowheader", "rowheader", "Ada"),
                ("cell", "cell", "42"),
                ("row", "row", "A1"),
                ("gridcell", "gridcell", "A1"),
                ("custom-button", "button", "* Custom"),
                ("slotted-button", "button", "[ Slotted ]"),
                ("reset-value", "button", "Clear"),
                ("reset-default", "button", "Reset"),
                ("submit-default", "button", "Submit"),
                ("plain", "button", "Plain"),
                ("submit-value", "button", "Send"),
                ("submit-labelled", "button", "Start quiz"),
            ]
        );

        // A closed root's slot lists its assigned nodes while the light child's `assignedSlot` reads null
        // from outside, so the slotted text is read once, at the slot. Playwright's role selector cannot
        // see a closed root and names the host "Save", so there is no locator to compare against.
        var nodes = await CaptureByTestIdAsync();
        Assert.True(
            nodes["closed-slotted-button"].Role == "button" && nodes["closed-slotted-button"].Name == "[ Save ]",
            nodes["closed-slotted-button"].Name
        );
    }

    [Fact]
    public async Task Reads_a_button_inputs_caption_as_its_text_as_the_text_selector_does_and_no_other_inputs_value()
    {
        using var site = await TinySite.StartAsync(
            """
            <!DOCTYPE html><html><body>
            <input type="submit" value="Save" data-testid="submit">
            <input type="button" value="Cancel" data-testid="button">
            <input type="reset" value="Clear" data-testid="reset">
            <input type="submit" data-testid="submit-default">
            <input type="text" value="typed" data-testid="text">
            </body></html>
            """
        );
        var session = await WebSemanticsTests.StartSessionAsync(site.Url);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Screen.NavigateAsync("/");
            await session
                .Web()
                .EvaluateAsync<object>(
                    """() => { document.querySelector('[data-testid="submit"]').value = 'Saving…'; }"""
                );
            var reads = new List<(string, string?)>();
            foreach (var id in new[] { "submit", "button", "reset", "submit-default", "text" })
            {
                reads.Add((id, await session.Screen.GetByTestId(id).TextContentAsync()));
            }

            Assert.Equal(
                [("submit", "Saving…"), ("button", "Cancel"), ("reset", "Clear"), ("submit-default", ""), ("text", "")],
                reads
            );
            var found = await session.Screen.GetByText("Saving…", exact: true).AllAsync();
            Assert.Equal("submit", await Assert.Single(found).GetAttributeAsync("data-testid"));
        });
    }

    // Sets the page's content, then checks the tree's role and name for each case and the one element
    // Playwright's role selector resolves for that role and exact name (upstream's locatedTestId) on the same
    // page. `more` reads further from that page.
    private async Task AssertNamesAsync(
        string body,
        (string TestId, string Role, string Name)[] cases,
        Func<ChromiumPage, Task>? more = null
    )
    {
        await chromium.Page.SetContentAsync(body);
        var nodes = await CaptureByTestIdAsync();
        foreach (var (testId, role, name) in cases)
        {
            Assert.True(
                nodes.TryGetValue(testId, out var node) && node.Role == role && node.Name == name,
                $"{testId}: {node?.Role} \"{node?.Name}\""
            );
            Assert.Equal(testId, await LocatedTestIdAsync(role, name));
        }

        if (more is not null)
        {
            await more(chromium);
        }
    }

    // The test id of the one element Playwright's role selector resolves for this role and exact name.
    private Task<string?> LocatedTestIdAsync(string role, string name) =>
        chromium
            .Page.GetByRole(
                Enum.Parse<AriaRole>(role, ignoreCase: true),
                new PageGetByRoleOptions { Name = name, Exact = true }
            )
            .GetAttributeAsync("data-testid");

    // The test ids of every element Playwright's role selector resolves for this role and exact name.
    private Task<string[]> LocatedTestIdsAsync(string role, string name) =>
        chromium
            .Page.GetByRole(
                Enum.Parse<AriaRole>(role, ignoreCase: true),
                new PageGetByRoleOptions { Name = name, Exact = true }
            )
            .EvaluateAllAsync<string[]>("elements => elements.map(element => element.getAttribute('data-testid'))");

    private async Task<Dictionary<string, ReadNode>> CaptureByTestIdAsync() =>
        (await chromium.CaptureAsync()).Where(node => node.TestId is not null).ToDictionary(node => node.TestId!);
}
