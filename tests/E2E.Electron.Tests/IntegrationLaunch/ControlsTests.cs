// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('controls')</c> in upstream's <c>packages/electron/tests/integration/control-actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class ControlsTests
{
    private const string Inert = "the element cannot take the action: it is inert (a modal or the app blocks it)";

    private static readonly FilePayload s_note = new("note.txt", "text/plain", Encoding.UTF8.GetBytes("note"));

    private static readonly ActionOptions s_refusalWait = new() { Timeout = TimeSpan.FromSeconds(3) };

    private static string Select(string id) => $"<select id=\"{id}\"><option>A</option><option>B</option></select>";

    private static async Task RejectsAsync(Func<Task> call, string message)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(call);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    private static E2E.Locator Css(PublicApp app, string selector) =>
        app.Screen.Members<ElectronScreenMembers>().Locator(selector);

    [Fact]
    public async Task Refuses_to_tap_a_button_when_a_disabled_fieldset_its_own_disabled_state_or_an_aria_disabled_part_of_its_component_disables_it()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <fieldset disabled><button onclick="document.querySelector('output').value++">In fieldset</button></fieldset>
                  <span id="host"><button onclick="document.querySelector('output').value++">Slotted</button></span>
                  <x-button role="button" tabindex="0" disabled onclick="document.querySelector('output').value++">Custom</x-button>
                  <output>0</output>
                  <script>
                    customElements.define('x-button', class extends HTMLElement { static formAssociated = true; });
                    document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<div aria-disabled="true"><slot></slot></div>';
                  </script>
            """
        );
        var screen = app.Screen;

        await RejectsAsync(
            () => screen.GetByRole("button", "In fieldset").TapAsync(s_refusalWait),
            "the element cannot take the action: it is disabled"
        );
        await RejectsAsync(
            () => screen.GetByRole("button", "Slotted").TapAsync(s_refusalWait),
            "the element cannot take the action: it is disabled"
        );
        await RejectsAsync(
            () => screen.GetByRole("button", "Custom").TapAsync(s_refusalWait),
            "the element cannot take the action: it is disabled"
        );
        await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("0");
    }

    [Fact]
    public async Task Refuses_input_to_controls_when_an_inert_element_an_inert_slot_of_a_component_or_a_modal_dialog_in_a_closed_shadow_root_blocks_them()
    {
        var page = $$"""
            <title>Page</title>
                  {{Select("background")}}
                  <span id="open-component">{{Select("open-slotted")}}</span>
                  <span id="closed-component">{{Select("closed-slotted")}}</span>
                  <div inert><input id="inert-file" type="file"></div>
                  <input id="free-file" type="file">
                  <span id="modal-host"></span>
                  <button>Open the modal</button>
                  <script>
                    document.getElementById('open-component').attachShadow({ mode: 'open' }).innerHTML = '<div inert><slot></slot></div>';
                    document.getElementById('closed-component').attachShadow({ mode: 'closed' }).innerHTML = '<div inert><slot></slot></div>';
                    const root = document.getElementById('modal-host').attachShadow({ mode: 'closed' });
                    root.innerHTML = '<dialog><p>Closed modal</p></dialog>';
                    document.querySelector('button').onclick = () => root.querySelector('dialog').showModal();
                  </script>
            """;
        await using var app = await PublicApp.OneWindowAsync(page);
        var screen = app.Screen;

        await RejectsAsync(() => Css(app, "#open-slotted").SelectOptionAsync("B", s_refusalWait), Inert);
        await RejectsAsync(() => Css(app, "#closed-slotted").SelectOptionAsync("B", s_refusalWait), Inert);
        await RejectsAsync(() => Css(app, "#inert-file").SetInputFilesAsync(s_note, s_refusalWait), Inert);

        await Css(app, "#free-file").SetInputFilesAsync(s_note);
        await Expect.That(Css(app, "#free-file")).ToHaveValueAsync("C:\\fakepath\\note.txt");

        await Css(app, "#background").SelectOptionAsync("B");
        await Expect.That(Css(app, "#background")).ToHaveValueAsync("B");

        await screen.GetByRole("button", "Open the modal").TapAsync();

        await RejectsAsync(() => Css(app, "#background").SelectOptionAsync("A", s_refusalWait), Inert);
        await Expect.That(Css(app, "#background")).ToHaveValueAsync("B");
    }

    [Fact]
    public async Task Taps_a_field_when_its_own_label_covers_it_such_as_a_floating_label()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <div style="position: relative">
                    <input id="name" style="width: 200px; height: 40px">
                    <label for="name" style="position: absolute; left: 0; top: 0; width: 200px; height: 40px">Name</label>
                  </div>
            """
        );

        await app.Screen.GetByRole("textbox", "Name").TapAsync();

        await Expect.That(app.Screen.GetByRole("textbox", "Name")).ToBeFocusedAsync();
    }

    [Fact]
    public async Task Refuses_to_fill_a_read_only_input_or_an_element_that_is_not_a_text_field()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """<title>Page</title><input readonly aria-label="Code" value="A1"><p data-testid="plain">Plain</p>"""
        );
        var screen = app.Screen;

        await RejectsAsync(
            () => screen.GetByRole("textbox", "Code").FillAsync("B2", s_refusalWait),
            "the element cannot take the action: it is read-only"
        );
        await RejectsAsync(
            () => screen.GetByTestId("plain").FillAsync("Text", s_refusalWait),
            "the element cannot take the action: it is not a text field"
        );

        await Expect.That(screen.GetByRole("textbox", "Code")).ToHaveValueAsync("A1");
        await Expect.That(screen.GetByTestId("plain")).ToHaveTextAsync("Plain");
    }

    [Fact]
    public async Task Refuses_to_fill_a_range_with_text_that_is_not_a_number_and_keeps_its_value()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """<title>Page</title><input type="range" min="0" max="200" value="25" aria-label="Volume">"""
        );
        var volume = app.Screen.GetByRole("slider", "Volume");

        foreach (var invalid in new[] { "not-a-number", "Infinity", "0x10", "1e500" })
        {
            await RejectsAsync(
                () => volume.FillAsync(invalid, s_refusalWait),
                $"the range input does not take \"{invalid}\""
            );
        }

        await Expect.That(volume).ToHaveValueAsync("25");

        await volume.FillAsync(" .5e2 ");

        await Expect.That(volume).ToHaveValueAsync("50");
    }

    [Fact]
    public async Task Chooses_an_option_the_app_moves_to_another_place_on_focus()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <select aria-label="Sorted"><option value="original">Original</option><option value="wanted">Wanted</option></select>
                  <script>
                    const sorted = document.querySelector('select');
                    sorted.addEventListener('focus', () => sorted.prepend(sorted.querySelector('[value="wanted"]')), { once: true });
                  </script>
            """
        );
        var sorted = app.Screen.GetByRole("combobox", "Sorted");

        await sorted.SelectOptionAsync(new SelectOption { Value = "wanted" });

        await Expect.That(sorted).ToHaveValueAsync("wanted");
    }

    [Fact]
    public async Task Sets_nothing_on_a_select_or_date_field_the_app_replaces_on_focus()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <select aria-label="Replaced"><option value="a">A</option><option value="b">B</option></select>
                  <label>Region <select aria-label="Region"><option value="a">A</option><option value="b">B</option></select></label>
                  <input type="date" aria-label="Due" value="2026-01-02">
                  <output>No change</output>
                  <script>
                    for (const label of ['Replaced', 'Region', 'Due']) {
                      const old = document.querySelector('[aria-label="' + label + '"]');
                      old.addEventListener('change', () => (document.querySelector('output').value = label + ' changed after it was replaced'));
                      old.addEventListener('focus', () => old.replaceWith(old.cloneNode(true)), { once: true });
                    }
                  </script>
            """
        );
        var screen = app.Screen;

        await RejectsAsync(
            () => screen.GetByRole("combobox", "Replaced").SelectOptionAsync(new SelectOption { Value = "b" }),
            "selectOption: the node went away while the input was sent"
        );
        await RejectsAsync(
            () =>
                screen
                    .Members<ElectronScreenMembers>()
                    .Locator("label")
                    .SelectOptionAsync(new SelectOption { Value = "b" }),
            "selectOption: the node went away while the input was sent"
        );
        await RejectsAsync(
            () => screen.GetByLabel("Due").FillAsync("2026-03-04"),
            "fill: the node went away while the input was sent"
        );

        await Expect.That(screen.GetByRole("combobox", "Replaced")).ToHaveValueAsync("a");
        await Expect.That(screen.GetByRole("combobox", "Region")).ToHaveValueAsync("a");
        await Expect.That(screen.GetByLabel("Due")).ToHaveValueAsync("2026-01-02");
        await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("No change");
    }

    [Fact]
    public async Task Selects_through_a_visible_label_the_hidden_select_it_names()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <label>Size <select style="display: none"><option value="s">Small</option><option value="m">Medium</option></select></label>
            """
        );
        var screen = app.Screen;

        await screen
            .Members<ElectronScreenMembers>()
            .Locator("label")
            .SelectOptionAsync(new SelectOption { Value = "m" }, s_refusalWait);

        await Expect.That(screen.Members<ElectronScreenMembers>().Locator("select")).ToHaveValueAsync("m");
    }

    [Fact]
    public async Task Suggests_value_for_a_select_option_named_by_its_value()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """<title>Page</title><select aria-label="Kind"><option value="work">Work</option></select>"""
        );

        await RejectsAsync(
            () => app.Screen.GetByRole("combobox", "Kind").SelectOptionAsync("work", s_refusalWait),
            "an option has the value \"work\": pass { value: \"work\" }"
        );
    }

    [Fact]
    public async Task Chooses_an_option_whose_label_holds_a_nonbreaking_space_when_the_label_is_written_with_a_plain_one()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """<title>Page</title><select aria-label="Delivery"><option value="standard">Standard</option><option value="next">Next&nbsp;day</option></select>"""
        );
        var delivery = app.Screen.GetByRole("combobox", "Delivery");

        await delivery.SelectOptionAsync("Next day", s_refusalWait);

        await Expect.That(delivery).ToHaveValueAsync("next");
    }

    [Fact]
    public async Task Fills_an_element_inside_an_editing_host_replacing_only_its_own_text_and_refuses_one_inside_a_host_marked_read_only()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <div id="editor" contenteditable>Before <span data-testid="part">Old</span> after</div>
                  <div id="locked" contenteditable aria-readonly="true">Keep <span data-testid="locked-part">original</span></div>
            """
        );
        var screen = app.Screen;

        await screen.GetByTestId("part").FillAsync("New");

        await Expect.That(Css(app, "#editor")).ToHaveTextAsync("Before New after");

        await RejectsAsync(
            () => screen.GetByTestId("locked-part").FillAsync("Changed", s_refusalWait),
            "the element cannot take the action: it is read-only"
        );
        await Expect.That(Css(app, "#locked")).ToHaveTextAsync("Keep original");
    }

    [Fact]
    public async Task Types_nothing_into_an_editor_whose_focus_handler_rebuilds_it_and_refuses_an_editor_that_moves_focus_to_another_field()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <div id="rebuilt" contenteditable onfocus="this.innerHTML = 'Before <span>New</span> after'">Before <span data-testid="part">Old</span> after</div>
                  <div id="handing" contenteditable onfocus="document.getElementById('other').focus()">Old</div>
                  <input id="other" aria-label="Other">
            """
        );
        var screen = app.Screen;

        await RejectsAsync(
            () => screen.GetByTestId("part").FillAsync("Typed", s_refusalWait),
            "fill: the node went away while the input was sent"
        );
        await Expect.That(Css(app, "#rebuilt")).ToHaveTextAsync("Before New after");

        await RejectsAsync(
            () => Css(app, "#handing").FillAsync("Typed", s_refusalWait),
            "the element did not keep keyboard focus (the app moved it), so the input would reach another element"
        );
        await Expect.That(Css(app, "#handing")).ToHaveTextAsync("Old");
        await Expect.That(screen.GetByRole("textbox", "Other")).ToHaveValueAsync("");
    }

    [Fact]
    public async Task Appends_pressSequentially_text_to_a_prefilled_field_it_focuses_presses_a_key_at_the_start_of_one_in_a_form_with_a_control_named_focus_and_in_a_part_of_a_focused_editor()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <title>Page</title>
                  <input aria-label="City" value="War">
                  <textarea aria-label="Note">Hello</textarea>
                  <div contenteditable role="textbox" aria-label="Rich">Hello <b>big</b></div>
                  <input aria-label="Code" value="23">
                  <form tabindex="0" aria-label="Preferences" onkeydown="this.dataset.key = event.key"><input name="focus" aria-label="Focus"></form>
                  <div contenteditable><p>Alpha</p><p data-testid="part">Beta</p></div>
            """
        );
        var screen = app.Screen;

        await screen.GetByRole("textbox", "City").PressSequentiallyAsync("saw");
        await screen.GetByRole("textbox", "Note").PressSequentiallyAsync("saw");
        await screen.GetByRole("textbox", "Rich").PressSequentiallyAsync("saw");
        await screen.GetByRole("textbox", "Code").PressAsync("1");
        await screen.GetByRole("form", "Preferences").PressAsync("Escape");
        await screen.GetByTestId("part").ClickAsync();
        await screen.GetByTestId("part").PressAsync("End");
        await screen.GetByTestId("part").PressAsync("Y");

        await Expect.That(screen.GetByRole("textbox", "City")).ToHaveValueAsync("Warsaw");
        await Expect.That(screen.GetByRole("textbox", "Note")).ToHaveValueAsync("Hellosaw");
        await Expect.That(screen.GetByRole("textbox", "Rich")).ToHaveTextAsync("Hello bigsaw");
        await Expect.That(screen.GetByRole("textbox", "Code")).ToHaveValueAsync("123");
        await Expect.That(screen.GetByRole("form", "Preferences")).ToHaveAttributeAsync("data-key", "Escape");
        await Expect.That(screen.GetByTestId("part")).ToHaveTextAsync("BetaY");
    }
}
