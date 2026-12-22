// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('a checkbox drawn by its label')</c> of <c>packages/electron/tests/integration/dom-reads.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ACheckboxItsLabelDrawsTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Lists_a_checkbox_drawn_by_a_label_in_its_own_shadow_tree_but_not_one_only_a_label_outside_its_shadow_tree_names_while_locators_read_both_hidden()
    {
        const string page = """
            <body><label for="inner">Outside</label><div id="host"></div><div id="paired"></div><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<input type="checkbox" id="inner" data-testid="inner" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0">';
                  document.getElementById('paired').attachShadow({ mode: 'open' }).innerHTML = '<div><label for="pair">Box</label></div><div><input type="checkbox" id="pair" data-testid="pair" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0"></div>'
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var nodes = await DomReads.NodesAsync(window);
        Assert.True(nodes.Find(node => node.TestId == "pair")?.States?.Hidden);
        Assert.True(nodes.Find(node => node.TestId == "inner")?.States?.Hidden);
        var listed = (await DomReads.NodesAsync(window, ReadMode.Tree)).Where(node => node.Role == "checkbox");
        Assert.Equal("Box", Assert.Single(listed).Name);
    }

    [Fact]
    public async Task Lists_a_slotted_checkbox_drawn_by_a_label_around_its_shadow_host_which_a_locator_reads_hidden()
    {
        const string page = """
            <body><label>Wrapped <span id="host"><input type="checkbox" data-testid="wrapped" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0"></span></label><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<b><slot></slot></b>';
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var nodes = await DomReads.NodesAsync(window);
        Assert.True(nodes.Find(node => node.TestId == "wrapped")?.States?.Hidden);
        Assert.Contains(await DomReads.NodesAsync(window, ReadMode.Tree), node =>
            node is { Role: "checkbox", Name: "Wrapped" }
        );
    }
}
