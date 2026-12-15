// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Electron.Tests.NodeOps.NodeOpsWindow;
using Ops = E2E.Electron.InPage.NodeOps;

namespace E2E.Electron.Tests.NodeOps;

/// <summary>
/// Ported from <c>describe('nodeOp')</c> in upstream's <c>packages/electron/tests/integration/node-ops.test.ts</c>: the page-side functions of
/// <c>src/in-page/</c>, sent as source text the way <c>devtools.ts</c> sends them, on real pages in an Electron window. Where upstream passes a
/// function to <c>inPage</c>, the port passes its source, since C# cannot print a function.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class NodeOpTests(NodeOpsWindow fixture) : IClassFixture<NodeOpsWindow>
{
    private const string Inert = """{"ok":false,"reason":"it is inert (a modal or the app blocks it)"}""";

    private const string Disabled = """{"ok":false,"reason":"it is disabled"}""";

    private TestWindow Window => fixture.Window;

    private Task<JsonElement> Run(int node, string name, params object?[] args) => fixture.Run(node, name, args);

    private Task<int> Element(string selector) => fixture.Element(selector);

    private static object[] Files() =>
        [
            new
            {
                name = "note.txt",
                mimeType = "text/plain",
                base64 = Convert.ToBase64String("note"u8),
            },
        ];

    [Fact]
    public async Task Reads_disabled_as_Chromium_does_a_fieldset_disables_its_controls_aria_disabled_the_nearest_wins()
    {
        await Window.SetContentAsync(
            """
                  <fieldset disabled><button id="in-fieldset">A</button><legend><a href="#" id="link">L</a></legend></fieldset>
                  <div aria-disabled="true"><span id="marked">M</span><div aria-disabled="false"><span id="unmarked">U</span></div></div>
                  <button id="hidden" style="visibility:hidden">H</button>
            """
        );
        AssertEqual(Disabled, await Run(await Element("#in-fieldset"), Ops.CheckEnabled, true));
        AssertEqual("""{"ok":true}""", await Run(await Element("#in-fieldset"), Ops.CheckEnabled, false));
        AssertEqual("""{"ok":true}""", await Run(await Element("#link"), Ops.CheckEnabled, true));
        AssertEqual(Disabled, await Run(await Element("#marked"), Ops.CheckEnabled, true));
        AssertEqual("""{"ok":true}""", await Run(await Element("#unmarked"), Ops.CheckEnabled, true));
        AssertEqual(
            """{"ok":false,"reason":"it is not visible"}""",
            await Run(await Element("#hidden"), Ops.CheckEnabled, false)
        );
        // A button slotted into an aria-disabled part of a shadow tree is disabled, as Chromium's tree reads it.
        await Window.SetContentAsync("""<span id="host"><button id="slotted">S</button></span>""");
        await Window.InPageAsync<object>(
            """
            () => {
              document.querySelector('#host').attachShadow({ mode: 'open' }).innerHTML = '<div aria-disabled="true"><slot></slot></div>';
            }
            """
        );
        AssertEqual(Disabled, await Run(await Element("#slotted"), Ops.CheckEnabled, true));
    }

    [Fact]
    public async Task Finds_an_element_inert_through_the_slot_it_is_shown_in_and_refuses_a_file_input_under_an_inert_element()
    {
        await Window.SetContentAsync(
            """
            <span id="host"><select id="slotted"><option>A</option><option>B</option></select></span><div inert><input id="file" type="file"></div><input id="free" type="file"><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<div inert><slot></slot></div>';
                </script>
            """
        );
        AssertEqual(Inert, await Run(await Element("#slotted"), Ops.CheckSelect, new { label = "B" }));
        AssertEqual(Inert, await Run(await Element("#file"), Ops.CheckFileInput));
        AssertEqual("""{"ok":true}""", await Run(await Element("#free"), Ops.CheckFileInput));
    }

    [Fact]
    public async Task Hit_tests_through_a_slot_and_a_shadow_host_and_names_the_element_that_covers_the_point()
    {
        await Window.SetContentAsync(
            """
                  <div id="host"><button id="slotted" style="width:100px;height:40px">S</button></div>
                  <button id="covered" style="position:absolute;left:0;top:100px;width:100px;height:40px">C</button>
                  <div id="cover" style="position:absolute;left:0;top:100px;width:100px;height:40px"></div>
            """
        );
        await Window.InPageAsync<object>(
            """
            () => {
              const root = document.querySelector('#host').attachShadow({ mode: 'open' });
              root.innerHTML = '<div><slot></slot></div>';
            }
            """
        );
        var slotted = await Element("#slotted");
        var box = await Window.BoxAsync("#slotted");
        AssertEqual("""{"ok":true}""", await Run(slotted, Ops.HitTest, box.X + 10, box.Y + 10));
        AssertEqual(
            """{"ok":false,"reason":"another element (div#cover) would receive the click"}""",
            await Run(await Element("#covered"), Ops.HitTest, 10, 110)
        );
    }

    [Fact]
    public async Task Takes_a_label_over_the_field_it_names_as_a_hit()
    {
        await Window.SetContentAsync(
            """<label for="field" style="display:block;width:100px;height:40px">Name</label><input id="field">"""
        );
        AssertEqual("""{"ok":true}""", await Run(await Element("#field"), Ops.HitTest, 10, 10));
    }

    [Fact]
    public async Task Checks_a_field_for_editing_and_sets_the_value_of_an_input_that_takes_no_typed_text()
    {
        await Window.SetContentAsync(
            """<input id="text"><input id="ro" readonly><input id="date" type="date" value="2026-01-02"><input id="num" type="number"><div id="host" contenteditable="true">x</div><div id="plain">p</div>"""
        );
        AssertEqual("""{"ok":true}""", await Run(await Element("#text"), Ops.CheckEditable));
        AssertEqual("""{"ok":false,"reason":"it is read-only"}""", await Run(await Element("#ro"), Ops.CheckEditable));
        AssertEqual("""{"ok":true}""", await Run(await Element("#host"), Ops.CheckEditable));
        AssertEqual(
            """{"ok":false,"reason":"it is not a text field"}""",
            await Run(await Element("#plain"), Ops.CheckEditable)
        );
        AssertNull(await Run(await Element("#text"), Ops.SetValue, "typed"));
        AssertEqual(
            """{"ok":false,"reason":"the number input does not take \"abc\""}""",
            await Run(await Element("#num"), Ops.SetValue, "abc")
        );
        // A malformed date is refused before the field loses what it held.
        AssertEqual(
            """{"ok":false,"reason":"the date input does not take \"not a date\""}""",
            await Run(await Element("#date"), Ops.SetValue, "not a date")
        );
        Assert.Equal("2026-01-02", await Window.InputValueAsync("#date"));
        AssertEqual("""{"ok":true}""", await Run(await Element("#date"), Ops.SetValue, "2026-03-04"));
        Assert.Equal("2026-03-04", await Window.InputValueAsync("#date"));
    }

    [Fact]
    public async Task Fills_a_range_past_its_default_bounds_and_an_input_of_an_unknown_type_trimmed_and_in_the_case_the_input_keeps()
    {
        await Window.SetContentAsync(
            """<input id="range" type="range" min="0" max="1000" step="50" value="100"><input id="odd" type="unknownkind"><input id="tint" type="color">"""
        );
        AssertEqual("""{"ok":true}""", await Run(await Element("#range"), Ops.SetValue, "750"));
        Assert.Equal("750", await Window.InputValueAsync("#range"));
        AssertEqual("""{"ok":true}""", await Run(await Element("#odd"), Ops.CheckEditable));
        AssertEqual("""{"ok":true}""", await Run(await Element("#tint"), Ops.SetValue, " #FF8800 "));
        Assert.Equal("#ff8800", await Window.InputValueAsync("#tint"));
    }

    [Fact]
    public async Task Refuses_a_value_a_range_input_would_sanitize_to_its_midpoint_and_keeps_the_value_it_held()
    {
        await Window.SetContentAsync("""<input id="range" type="range" min="0" max="200" value="25">""");
        var range = await Element("#range");
        foreach (var invalid in new[] { "not-a-number", "", "Infinity", "+25", "0x10", "5.", "1e500" })
        {
            AssertEqual(
                $$"""{"ok":false,"reason":"the range input does not take {{System.Text.Json.JsonSerializer.Serialize(invalid).Replace("\"", "\\\"")}}"}""",
                await Run(range, Ops.SetValue, invalid)
            );
        }

        Assert.Equal("25", await Window.InputValueAsync("#range"));
        AssertEqual("""{"ok":true}""", await Run(range, Ops.SetValue, " .5e2 "));
        Assert.Equal("50", await Window.InputValueAsync("#range"));
    }

    [Fact]
    public async Task Fails_a_check_on_a_node_the_document_dropped_so_the_harness_locates_it_again()
    {
        await Window.SetContentAsync("""<button id="gone">Gone</button>""");
        var gone = await Element("#gone");
        await Window.InPageAsync<object>("() => document.querySelector('#gone').remove()");
        await AssertRejects(Run(gone, Ops.CheckEnabled, true), "Node is detached");
    }

    [Fact]
    public async Task Says_whether_a_file_input_takes_several_files_empties_one_and_tells_a_native_radio_and_a_file_input()
    {
        await Window.SetContentAsync(
            """<input id="one" type="file"><input id="many" type="file" multiple><input id="radio" type="radio"><div id="aria" role="radio"></div><input id="box" type="checkbox">"""
        );
        AssertEqual(
            """{"ok":false,"reason":"the file input takes one file, not 2: it has no multiple attribute"}""",
            await Run(await Element("#one"), Ops.TakesFiles, 2)
        );
        AssertEqual("""{"ok":true}""", await Run(await Element("#many"), Ops.TakesFiles, 2));
        await Run(await Element("#one"), Ops.ClearFiles, true);
        AssertBool(true, await Run(await Element("#radio"), Ops.IsNativeRadio));
        // A custom radio's click may clear it: uncheck() tries.
        AssertBool(false, await Run(await Element("#aria"), Ops.IsNativeRadio));
        AssertBool(false, await Run(await Element("#box"), Ops.IsNativeRadio));
        AssertBool(true, await Run(await Element("#one"), Ops.IsFileInput));
        AssertBool(false, await Run(await Element("#box"), Ops.IsFileInput));
    }

    [Fact]
    public async Task Reads_a_checked_state_from_the_input_or_aria_checked_on_a_role_that_has_one_and_null_for_none()
    {
        await Window.SetContentAsync(
            """<input id="box" type="checkbox" checked><div id="switch" role="switch" aria-checked="false"></div><button id="toggle" aria-pressed="true">T</button><div id="none"></div><div id="mixed" role="checkbox" aria-checked="mixed"></div>"""
        );
        AssertBool(true, await Run(await Element("#box"), Ops.ReadChecked));
        AssertBool(false, await Run(await Element("#switch"), Ops.ReadChecked));
        // A toggle button's aria-pressed is not a checked state, as on the web.
        AssertNull(await Run(await Element("#toggle"), Ops.ReadChecked));
        AssertNull(await Run(await Element("#none"), Ops.ReadChecked));
        // A mixed checkbox is not checked, so check() clicks it.
        AssertBool(false, await Run(await Element("#mixed"), Ops.ReadChecked));
    }

    [Fact]
    public async Task Finds_an_option_by_label_then_text_value_or_index_and_refuses_a_missing_or_disabled_one()
    {
        await Window.SetContentAsync(
            """<select id="pick"><option value="a">Apple</option><option value="b" label="Banana">ignored</option><optgroup disabled><option value="c">Cherry</option></optgroup></select>"""
        );
        var pick = await Element("#pick");
        AssertEqual("""{"ok":true}""", await Run(pick, Ops.CheckSelect, new { label = "Banana" }));
        AssertEqual(
            """{"ok":false,"reason":"option \"Cherry\" is disabled"}""",
            await Run(pick, Ops.CheckSelect, new { label = "Cherry" })
        );
        AssertEqual(
            """{"ok":false,"reason":"no option matches {\"label\":\"Durian\"}; the options are \"Apple\", \"Banana\", \"Cherry\""}""",
            await Run(pick, Ops.CheckSelect, new { label = "Durian" })
        );
        AssertEqual("""{"ok":true}""", await Run(pick, Ops.SelectOption, new { value = "b" }));
        Assert.Equal("b", await Window.InputValueAsync("#pick"));
        AssertEqual("""{"ok":true}""", await Run(pick, Ops.SelectOption, new { index = 0 }));
        Assert.Equal("a", await Window.InputValueAsync("#pick"));
        // An app that sorts its options when the select takes focus: the option is found where it is after that.
        await Window.SetContentAsync(
            """<select id="sorted"><option value="original">Original</option><option value="wanted">Wanted</option></select>"""
        );
        await Window.InPageAsync<object>(
            """
            () => {
              const sorted = document.querySelector('#sorted');
              sorted.addEventListener('focus', () => sorted.prepend(sorted.querySelector('[value="wanted"]')), { once: true });
            }
            """
        );
        AssertEqual("""{"ok":true}""", await Run(await Element("#sorted"), Ops.SelectOption, new { value = "wanted" }));
        Assert.Equal("wanted", await Window.InputValueAsync("#sorted"));
        // An app that renders a new select when this one takes focus: this one is stale, and nothing is set on it.
        await Window.SetContentAsync(
            """<select id="replaced"><option value="a">A</option><option value="b">B</option></select>"""
        );
        await Window.InPageAsync<object>(
            """
            () => {
              const replaced = document.querySelector('#replaced');
              replaced.addEventListener('focus', () => replaced.replaceWith(replaced.cloneNode(true)), { once: true });
            }
            """
        );
        var replaced = await Element("#replaced");
        await AssertRejects(Run(replaced, Ops.SelectOption, new { value = "b" }), "Node is detached");
        Assert.Equal("a", await Window.InputValueAsync("#replaced"));
        // The same for a picker input whose value fill sets.
        await Window.SetContentAsync("""<input id="date" type="date" value="2026-01-02">""");
        await Window.InPageAsync<object>(
            """
            () => {
              const date = document.querySelector('#date');
              date.addEventListener('focus', () => date.replaceWith(date.cloneNode(true)), { once: true });
            }
            """
        );
        await AssertRejects(Run(await Element("#date"), Ops.SetValue, "2026-03-04"), "Node is detached");
        Assert.Equal("2026-01-02", await Window.InputValueAsync("#date"));
    }

    [Fact]
    public async Task Selects_the_contents_of_an_element_inside_an_editing_host_focusing_the_host()
    {
        await Window.SetContentAsync(
            """<div id="editor" contenteditable>Before <span id="part">Old</span> after</div>"""
        );
        AssertString("selected", await Run(await Element("#part"), Ops.SelectContents));
        AssertSequence(
            ["editor", "Old"],
            await Window.InPageAsync<string?[]>(
                "() => [document.activeElement?.id, document.getSelection()?.toString()]"
            )
        );
        // An empty element leaves a caret, which a Delete key would take the text after.
        await Window.SetContentAsync("""<div id="editor" contenteditable>Before <span id="part"></span> after</div>""");
        AssertString("empty", await Run(await Element("#part"), Ops.SelectContents));
        // So does an element that holds only a comment or an empty text node, though a range around it is not collapsed.
        await Window.SetContentAsync(
            """<div id="editor" contenteditable>Before <span id="part"><!-- note --></span> after</div>"""
        );
        AssertString("empty", await Run(await Element("#part"), Ops.SelectContents));
        await Window.SetContentAsync("""<div id="editor" contenteditable>Before <span id="part"></span> after</div>""");
        await Window.InPageAsync<object>("() => document.getElementById('part')?.append(document.createTextNode(''))");
        AssertString("empty", await Run(await Element("#part"), Ops.SelectContents));
    }

    [Fact]
    public async Task Selects_nothing_in_an_editing_host_whose_focus_handler_replaced_the_element()
    {
        await Window.SetContentAsync(
            """<div id="editor" contenteditable onfocus="this.innerHTML = 'Before <span>New</span> after'">Before <span id="part">Old</span> after</div>"""
        );
        await AssertRejects(Run(await Element("#part"), Ops.SelectContents), "Node is detached");
    }

    [Fact]
    public async Task Refuses_an_element_inside_an_editing_host_that_says_it_is_read_only()
    {
        await Window.SetContentAsync(
            """<div contenteditable aria-readonly="true">Keep <span id="part">original</span></div>"""
        );
        AssertEqual(
            """{"ok":false,"reason":"it is read-only"}""",
            await Run(await Element("#part"), Ops.CheckEditable)
        );
    }

    [Fact]
    public async Task Fails_as_detached_when_the_focus_handler_replaced_the_editing_host_and_as_lost_focus_when_the_host_hands_focus_on()
    {
        await Window.SetContentAsync(
            """<div id="editor" contenteditable onfocus="this.replaceWith(Object.assign(document.createElement('div'), { contentEditable: 'true', textContent: 'Replaced' }))">Old</div>"""
        );
        await AssertRejects(Run(await Element("#editor"), Ops.SelectContents), "Node is detached");
        await Window.SetContentAsync(
            """<div id="editor" contenteditable onfocus="document.getElementById('other').focus()">Old</div><input id="other">"""
        );
        AssertString("moved", await Run(await Element("#editor"), Ops.SelectContents));
    }

    [Fact]
    public async Task Checks_and_writes_the_node_fill_names_never_a_control_a_label_around_it_comes_to_name()
    {
        // followLabel reads the label's control once; the text it returned stays the node the checks and writes act on.
        await Window.SetContentAsync("""<label><span id="text">Name</span></label>""");
        var text = await Element("#text");
        Assert.NotEqual(JsonValueKind.Undefined, (await Run(text, Ops.FollowLabel)).ValueKind);
        await Window.InPageAsync<object>(
            """
            () => {
              document.querySelector('label').append(Object.assign(document.createElement('input'), { id: 'late' }));
            }
            """
        );
        AssertEqual("""{"ok":false,"reason":"it is not a text field"}""", await Run(text, Ops.CheckEditable));
        AssertNull(await Run(text, Ops.SetValue, "x"));
        Assert.Equal("", await Window.InPageAsync<string>("() => document.querySelector('#late').value"));
    }

    [Fact]
    public async Task Refuses_to_set_files_on_an_input_that_no_longer_takes_them()
    {
        await Window.SetContentAsync("""<input id="changed" type="file" onchange="document.title = 'changed'">""");
        var changed = await Element("#changed");
        await Window.InPageAsync<object>("() => { document.querySelector('#changed').type = 'text'; }");
        await AssertRejects(Run(changed, Ops.SetFiles, Files(), true), "no longer takes files");
        Assert.NotEqual("changed", await Window.InPageAsync<string>("() => document.title"));
    }

    [Fact]
    public async Task Sets_files_on_an_input_outside_the_document_as_a_chooser_an_app_made_and_never_placed_reports()
    {
        await Window.SetContentAsync("""<input id="off" type="file">""");
        var off = await Element("#off");
        await Window.InPageAsync<object>(
            """
            () => {
              const input = document.querySelector('#off');
              Object.assign(globalThis, { offInput: input });
              input.addEventListener('change', () => (document.title = 'off changed'));
              input.remove();
            }
            """
        );
        await Run(off, Ops.SetFiles, Files(), false);
        AssertSequence(
            ["note.txt", "off changed"],
            await Window.InPageAsync<string?[]>("() => [globalThis.offInput.files?.[0]?.name, document.title]")
        );
    }

    [Fact]
    public async Task Fails_as_detached_to_set_files_on_an_input_the_test_named_that_a_handler_took_out_of_the_document()
    {
        await Window.SetContentAsync("""<input id="dropped" type="file">""");
        var dropped = await Element("#dropped");
        await Window.InPageAsync<object>(
            """
            () => {
              const input = document.querySelector('#dropped');
              Object.assign(globalThis, { droppedInput: input });
              input.addEventListener('change', () => (document.title = 'dropped changed'));
              input.remove();
            }
            """
        );
        await AssertRejects(Run(dropped, Ops.SetFiles, Files(), true), "Node is detached");
        await AssertRejects(Run(dropped, Ops.ClearFiles, true), "Node is detached");
        var seen = await Window.InPageAsync<JsonElement>(
            "() => [globalThis.droppedInput.files?.length, document.title === 'dropped changed']"
        );
        AssertEqual("[0,false]", seen);
    }

    [Fact]
    public async Task Follows_focus_through_open_shadow_roots_and_stops_at_a_closed_one()
    {
        await Window.SetContentAsync("""<div id="open"></div><div id="closed"></div>""");
        await Window.InPageAsync<object>(
            """
            () => {
              const open = document.querySelector('#open').attachShadow({ mode: 'open' });
              open.innerHTML = '<input id="inner">';
              open.querySelector('#inner').focus();
            }
            """
        );
        var focused = () =>
            Window.InPageAsync<string>($"() => {{ {Ops.ActiveUnder} return activeUnder(document)?.id ?? ''; }}");
        Assert.Equal("inner", await focused());
        await Window.InPageAsync<object>(
            """
            () => {
              const closed = document.querySelector('#closed').attachShadow({ mode: 'closed' });
              closed.innerHTML = '<input>';
              closed.querySelector('input').focus();
            }
            """
        );
        Assert.Equal("closed", await focused());
    }

    [Fact]
    public async Task Points_a_checkbox_with_no_box_at_the_label_that_draws_it_and_takes_a_click_inside_that_label()
    {
        await Window.SetContentAsync(
            """<label id="label" style="display:block;margin:40px"><input id="drawn" type="checkbox" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0"> <span id="words">Drawn</span> <a id="link" href="#">terms</a></label><input id="plain" type="checkbox"><button id="other">Other</button>"""
        );
        var drawn = await Element("#drawn");
        var point = await Run(drawn, Ops.LabelPoint);
        var label = await Window.BoxAsync("#label");
        AssertEqual(
            $$"""{"x":{{Math.Round(label.X + label.Width / 2, MidpointRounding.AwayFromZero)}},"y":{{Math.Round(label.Y + label.Height / 2, MidpointRounding.AwayFromZero)}}}""",
            point
        );
        AssertNull(await Run(await Element("#plain"), Ops.LabelPoint));
        AssertNull(await Run(await Element("#other"), Ops.LabelPoint));
        async Task<(double, double)> Centre(string selector)
        {
            var box = await Window.BoxAsync(selector);
            return (
                Math.Round(box.X + box.Width / 2, MidpointRounding.AwayFromZero),
                Math.Round(box.Y + box.Height / 2, MidpointRounding.AwayFromZero)
            );
        }

        var (wordsX, wordsY) = await Centre("#words");
        AssertEqual("""{"ok":true}""", await Run(drawn, Ops.HitTest, wordsX, wordsY));
        // A click on a link inside the label follows the link, not the label.
        var (linkX, linkY) = await Centre("#link");
        AssertEqual(
            """{"ok":false,"reason":"another element (a#link) would receive the click"}""",
            await Run(drawn, Ops.HitTest, linkX, linkY)
        );
    }

    [Fact]
    public async Task Tells_focus_taken_from_focus_moved_away_and_from_focus_never_taken()
    {
        await Window.SetContentAsync(
            """<input id="field"><div id="plain">Plain</div><input id="hands-off"><input id="elsewhere">"""
        );
        await Window.InPageAsync<object>(
            "() => document.querySelector('#hands-off').addEventListener('focus', () => document.querySelector('#elsewhere').focus())"
        );
        AssertString("held", await Run(await Element("#field"), Ops.Focus));
        AssertString("none", await Run(await Element("#plain"), Ops.Focus));
        AssertString("moved", await Run(await Element("#hands-off"), Ops.Focus));
    }

    [Fact]
    public async Task Counts_focus_a_composite_hands_to_a_part_of_itself_as_held()
    {
        await Window.SetContentAsync("""<div id="row" tabindex="0"><input id="editor"></div>""");
        await Window.InPageAsync<object>(
            "() => document.querySelector('#row').addEventListener('focus', () => document.querySelector('#editor').focus())"
        );
        AssertString("held", await Run(await Element("#row"), Ops.Focus));
        Assert.Equal("editor", await Window.InPageAsync<string>("() => document.activeElement?.id"));
    }

    [Fact]
    public async Task Points_at_the_value_an_option_has_when_a_label_names_none()
    {
        await Window.SetContentAsync("""<select id="kind"><option value="work">Work</option></select>""");
        AssertEqual(
            """{"ok":false,"reason":"no option matches {\"label\":\"work\"}; the options are \"Work\"; an option has the value \"work\": pass { value: \"work\" }"}""",
            await Run(await Element("#kind"), Ops.CheckSelect, new { label = "work" })
        );
    }

    [Fact]
    public async Task Says_which_focused_elements_take_typed_text()
    {
        await Window.SetContentAsync(
            """<input id="text"><input id="box" type="checkbox"><textarea id="ro" readonly></textarea><div id="host" contenteditable="true"></div><ul id="list" role="listbox" tabindex="0"></ul><button id="button">B</button>"""
        );
        AssertBool(true, await Run(await Element("#text"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#box"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#ro"), Ops.TakesText));
        AssertBool(true, await Run(await Element("#host"), Ops.TakesText));
        // A listbox takes typed keys as typeahead; a button would take a space as a click.
        AssertBool(true, await Run(await Element("#list"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#button"), Ops.TakesText));
    }

    [Fact]
    public async Task Lets_a_focusable_element_with_key_handlers_of_its_own_take_keys_as_a_canvas_editor_does_and_not_the_page_or_a_link()
    {
        await Window.SetContentAsync(
            """<canvas id="canvas" tabindex="0"></canvas><div id="widget" tabindex="0"></div><a id="link" href="#x">L</a><svg><a id="svg-link" href="#y"><text y="10">S</text></a></svg><select id="pick"><option>A</option></select>"""
        );
        AssertBool(true, await Run(await Element("#canvas"), Ops.TakesText));
        AssertBool(true, await Run(await Element("#widget"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#link"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#svg-link"), Ops.TakesText));
        AssertBool(false, await Run(await Element("#pick"), Ops.TakesText));
        AssertBool(false, await Run(await Element("body"), Ops.TakesText));
    }
}
