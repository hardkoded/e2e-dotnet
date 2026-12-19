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
    public async Task Is_shown_through_a_label_in_its_own_shadow_tree_and_not_through_a_label_outside_it()
    {
        const string page = """
            <body><label for="inner">Outside</label><div id="host"></div><div id="paired"></div><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<input type="checkbox" id="inner" data-testid="inner" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0">';
                  document.getElementById('paired').attachShadow({ mode: 'open' }).innerHTML = '<div><label for="pair">Box</label></div><div><input type="checkbox" id="pair" data-testid="pair" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0"></div>'
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        var pair = nodes.Find(node => node.TestId == "pair");
        Assert.NotNull(pair);
        Assert.Null(pair.States?.Hidden);
        Assert.True(nodes.Find(node => node.TestId == "inner")?.States?.Hidden);
    }

    [Fact]
    public async Task Is_shown_through_a_label_around_the_host_of_the_shadow_tree_it_is_slotted_into()
    {
        const string page = """
            <body><label>Wrapped <span id="host"><input type="checkbox" data-testid="wrapped" style="position:absolute;width:0;height:0;margin:0;border:0;padding:0"></span></label><script>
                  document.getElementById('host').attachShadow({ mode: 'open' }).innerHTML = '<b><slot></slot></b>';
                </script></body>
            """;
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        var wrapped = nodes.Find(node => node.TestId == "wrapped");
        Assert.NotNull(wrapped);
        Assert.Null(wrapped.States?.Hidden);
    }
}
