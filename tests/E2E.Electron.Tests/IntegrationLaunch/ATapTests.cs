// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('a tap')</c> in upstream's <c>packages/electron/tests/integration/actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class ATapTests
{
    [Fact]
    public async Task Taps_buttons_inside_forms_with_fields_named_after_DOM_members()
    {
        string[] names = ["getRootNode", "hasAttribute", "matches", "parentElement", "assignedSlot"];
        var forms = names.Select(name =>
            $$"""
                <form>
                  <input type="hidden" name="{{name}}">
                  <button type="button" onclick="document.querySelector('output').textContent = this.textContent">{{name}}</button>
                </form>
                """
        );
        await using var app = await PublicApp.OneWindowAsync($"{string.Concat(forms)}<output></output>");

        foreach (var name in names)
        {
            await app.Screen.GetByRole("button", name).TapAsync();
            await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync(name);
        }
    }

    [Fact]
    public async Task Taps_a_button_far_down_a_page_in_a_zoomed_window()
    {
        const string page =
            """<body style="margin:0"><div style="height:30000px"></div><button style="height:12px" onclick="document.querySelector('output').textContent = 'Tapped'">Far</button><output></output></body>""";
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false, width: 800, height: 600, autoHideMenuBar: true, webPreferences: { zoomFactor: 1.5 } }).loadURL({{PublicApp.Literal(PublicApp.DataUrl(page))}}));"""
        );
        await app.App.OpenAsync();

        await app.Screen.GetByRole("button").TapAsync();

        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("Tapped");
    }

    [Fact]
    public async Task Reads_and_acts_on_the_document_a_javascript_link_puts_in_place()
    {
        const string replacement = "<title>Replacement</title><label><input type=checkbox>After</label>";
        await using var app = await PublicApp.OneWindowAsync($"<a href=\"javascript:'{replacement}'\">Replace</a>");

        await app.Screen.GetByRole("link", "Replace").TapAsync();
        await PollAsync(() => app.Screen.TitleAsync(), "Replacement");

        Assert.Contains("Replacement", (await app.Screen.TreeAsync()).Split('\n')[0], StringComparison.Ordinal);

        await app.Screen.GetByRole("checkbox", "After").CheckAsync();

        await Expect.That(app.Screen.GetByRole("checkbox", "After")).ToBeCheckedAsync();
        await Expect.That(app.Screen.GetByRole("link")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Taps_a_button_that_a_fixed_drawer_covers_at_the_centred_scroll_position_and_a_button_that_shows_slotted_text()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """
            <body style="margin: 0">
              <ui-button>Save changes</ui-button>
              <div style="height: 900px"></div>
              <button onclick="document.querySelector('output').textContent = 'Deleted'">Delete row</button>
              <div style="height: 900px"></div>
              <div style="position: fixed; bottom: 0; left: 0; right: 0; height: 340px; background: #ccc">Drawer</div>
              <output></output>
              <script>
                customElements.define('ui-button', class extends HTMLElement {
                  constructor() {
                    super();
                    this.attachShadow({ mode: 'open' }).innerHTML = '<button style="padding: 8px 24px"><slot></slot></button>';
                    this.shadowRoot.querySelector('button').onclick = () => (document.querySelector('output').textContent = 'Saved');
                  }
                });
              </script>
            </body>
            """
        );
        var screen = app.Screen;

        await screen.GetByRole("button", "Delete row").TapAsync();
        await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("Deleted");

        await screen.GetByRole("button", "Save changes").TapAsync();
        await Expect.That(screen.GetByRole("status")).ToHaveTextAsync("Saved");
    }
}
