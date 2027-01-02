// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('values and states read from the DOM')</c> of <c>packages/electron/tests/integration/dom-reads.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ValuesAndStatesReadFromTheDomTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    // A window the app opens while it starts can be running before the engine is attached, and is not held: one opened later is.
    [Fact]
    public async Task Finds_taps_and_checks_controls_in_a_closed_shadow_root_that_the_first_script_of_a_new_window_attached()
    {
        static string Page(string title) =>
            PublicApp.DataUrl(
                $$"""<head><script>document.documentElement.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' }).innerHTML = '<button onclick="document.title += \' tapped\'">Early</button><input id="agree" type="checkbox" style="position: absolute; width: 0; height: 0; margin: 0; opacity: 0"><label for="agree">Agree</label>';</script><title>{{title}}</title></head><body><button>Late</button></body>"""
            );
        await using var app = await PublicApp.OneWindowAsync("<title>First</title>");

        await app.ElectronApp.EvaluateAsync(
            "({ BrowserWindow }, urls) => { for (const url of urls) void new BrowserWindow({ show: false }).loadURL(url); }",
            new[] { Page("Second"), Page("Third") }
        );

        foreach (var title in (string[])["Second", "Third"])
        {
            var screen = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = title });

            await DomReads.PollUntilAsync(
                async () => string.Join(",", (await screen.GetByRole("button").AllTextContentsAsync()).Order()),
                names => names == "Early,Late"
            );
            await screen.GetByRole("button", "Early").TapAsync();
            await Expect.That(screen).ToHaveTitleAsync($"{title} tapped");
            await screen.GetByRole("checkbox", "Agree").CheckAsync();
            await Expect.That(screen.GetByRole("checkbox", "Agree")).ToBeCheckedAsync();
        }
    }

    [Fact]
    public async Task Reads_a_hidden_editing_hosts_text_and_a_hidden_switchs_checked_state()
    {
        const string page =
            """<body><div contenteditable hidden data-testid="editor">Hidden <b>text</b></div><div role="switch" aria-checked="true" data-testid="switch" hidden>Wi-Fi</div></body>""";
        await using var app = await PublicApp.OneWindowAsync(page);

        await Expect.That(app.Screen.GetByTestId("editor")).ToHaveValueAsync("Hidden text");
        await Expect.That(app.Screen.GetByTestId("switch")).ToBeCheckedAsync();
    }

    [Fact]
    public async Task Reads_a_hidden_control_as_disabled_by_a_fieldset_in_its_own_tree_only()
    {
        const string page = """
            <body><fieldset disabled><div id="host"></div><input type="checkbox" data-testid="light" style="display:none"></fieldset><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<input type="checkbox" data-testid="shadowed" style="display:none">';
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        var light = nodes.Find(node => node.TestId == "light");
        var shadowed = nodes.Find(node => node.TestId == "shadowed");
        Assert.Equal(
            [true, false, false],
            new[] { light?.States?.Disabled, shadowed is null, shadowed?.States?.Disabled ?? false }
        );
    }

    [Fact]
    public async Task Reads_the_role_an_inherited_aria_disabled_needs_from_the_first_valid_role_token_and_a_hidden_cells_from_its_table()
    {
        const string hidden = "style=\"display:none\"";
        var page = $"""
            <body><div aria-disabled="true">
                  <div role="x-foo button" data-testid="listed" {hidden}>Save</div>
                  <table role="grid"><tr><td data-testid="gridcell" {hidden}>1</td></tr></table>
                  <table><tr><td data-testid="cell" {hidden}>1</td></tr></table>
                  <table><tr><th data-testid="lone" {hidden}>Name</th></tr></table>
                  <table><tr><th data-testid="header" {hidden}>Name</th></tr><tr><td>1</td></tr></table>
                </div></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        // A missing node fails the test: `null` must mean a projected node with no disabled state.
        bool? Disabled(string testId)
        {
            var node = nodes.Find(each => each.TestId == testId)
                ?? throw new InvalidOperationException($"no node with test id {testId}");
            return node.States?.Disabled;
        }

        Assert.Equal(
            [true, true, null, null, true],
            new[] { "listed", "gridcell", "cell", "lone", "header" }.Select(Disabled).ToArray()
        );
    }

    [Fact]
    public async Task Reads_a_hidden_control_slotted_into_a_shadow_tree_as_disabled_by_a_fieldset_around_its_host()
    {
        const string page = """
            <body><fieldset disabled><div id="host"><input type="checkbox" data-testid="slotted" style="display:none"></div></fieldset><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<div><slot></slot></div>';
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        var slotted = nodes.Find(node => node.TestId == "slotted");
        Assert.NotNull(slotted);
        Assert.True(slotted.States?.Disabled);
    }

    [Fact]
    public async Task Reads_a_hidden_control_in_a_shadow_tree_as_enabled_when_a_fieldset_in_a_nested_components_shadow_tree_is_disabled()
    {
        // A Lit-style app: the control sits in #outer's shadow tree, slotted into an inner component whose own shadow tree
        // wraps the slot in a disabled fieldset. The fieldset is in another tree, so the browser does not disable it.
        const string page = """
            <body><div id="outer"></div><script>
                  customElements.define('x-group', class extends HTMLElement { constructor() { super(); this.attachShadow({ mode: 'open' }).innerHTML = '<fieldset disabled><slot></slot></fieldset>'; } });
                  document.getElementById('outer').attachShadow({ mode: 'open' }).innerHTML = '<x-group><input type="checkbox" data-testid="nested" style="display:none"></x-group>';
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        Assert.False(
            await window.Page.EvaluateAsync<bool?>(
                "() => document.getElementById('outer')?.shadowRoot?.querySelector('input')?.matches(':disabled')"
            )
        );
        var nodes = await DomReads.NodesAsync(window);
        var nested = nodes.Find(node => node.TestId == "nested");
        Assert.NotNull(nested);
        Assert.Null(nested.States?.Disabled);
    }
}
