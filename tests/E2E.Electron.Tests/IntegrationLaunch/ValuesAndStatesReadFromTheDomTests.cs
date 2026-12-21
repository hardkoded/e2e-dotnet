// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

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
    public async Task Reads_a_closed_shadow_root_a_new_windows_first_document_attached_before_any_of_its_other_scripts_ran()
    {
        const string page =
            """<head><script>document.documentElement.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' }).innerHTML = '<button>Early</button>';</script></head><body><button>Late</button></body>""";
        var launched = _apps.AppWith(
            "app.whenReady().then(() => new BrowserWindow({ show: false }).loadURL('data:text/html,<title>First</title>'));"
        );
        await launched.LaunchAsync();
        var first = launched.Windows.Require();
        // DataUrl answers a quoted literal for an app's source; evaluate takes the address itself.
        var url = "data:text/html," + Uri.EscapeDataString(page);
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }, url) => { void new BrowserWindow({ show: false }).loadURL(url); void new BrowserWindow({ show: false }).loadURL(url); }",
            url
        );
        await Reading.PollAsync(() => Task.FromResult(launched.Windows.Open().Count), 3);
        foreach (var window in launched.Windows.Open().Where(opened => opened != first))
        {
            var read = await ElectronLocate.ReadWindowAsync(
                new DevTools(),
                window,
                ReadMode.Tree,
                Reading.Context(window)
            );
            var names = Reading.Walk(read.Root).Where(node => node.Role == "button").Select(node => node.Name ?? "");
            Assert.Equal(["Early", "Late"], names.Order(StringComparer.Ordinal).ToArray());
        }
    }

    [Fact]
    public async Task Reads_an_editing_hosts_text_an_options_value_and_a_hidden_switchs_checked_state()
    {
        const string page =
            """<body><div contenteditable data-testid="editor">Hello</div><div contenteditable hidden data-testid="hidden-editor">Hidden <b>text</b></div><select data-testid="country"><option data-testid="us" value="us">United States</option><option data-testid="plain">Plain text</option></select><div role="switch" aria-checked="true" data-testid="switch" hidden>Wi-Fi</div></body>""";
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        SemanticNode? ByTestId(string testId) => nodes.Find(node => node.TestId == testId);
        Assert.Equal("Hello", ByTestId("editor")?.Value);
        Assert.Equal("Hidden text", ByTestId("hidden-editor")?.Value);
        Assert.Equal("us", ByTestId("us")?.Value);
        Assert.Equal("Plain text", ByTestId("plain")?.Value);
        Assert.True(ByTestId("switch")?.States?.Checked);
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
