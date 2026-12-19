// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('a modal dialog')</c> of <c>packages/electron/tests/integration/control-actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AModalDialogTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Leaves_the_page_behind_it_out_of_an_observation_and_to_a_locator_as_the_web_does()
    {
        const string page =
            """<body><button>Behind modal</button><dialog id="modal"><p>In modal</p><div class="field"><input aria-label="Name"><span style="display:none">Required</span></div><button>Submit</button></dialog><script>document.getElementById('modal').showModal(); // only-in-script</script></body>""";
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        async Task<List<SemanticNode>> ListedAsync(ReadMode mode) =>
            [
                .. Reading.Walk(
                    (await ElectronLocate.ReadWindowAsync(new DevTools(), window, mode, Reading.Context(window))).Root
                ),
            ];
        var observed = await ListedAsync(ReadMode.Tree);
        Assert.Equal(
            new string?[] { "Submit" },
            observed.Where(node => node.Role == "button").Select(node => node.Name).ToArray()
        );
        Assert.Contains(observed, node => node.Role == "dialog");
        Assert.DoesNotContain(observed, node =>
            node.Text?.Contains("Behind modal", StringComparison.Ordinal) == true
            || node.Text?.Contains("Required", StringComparison.Ordinal) == true
        );
        // A locator reads every element, the blocked ones too; the click on one is what the dialog refuses.
        var located = await ListedAsync(ReadMode.All);
        Assert.Equal(
            new string?[] { "Behind modal", "Submit" },
            located.Where(node => node.Role == "button").Select(node => node.Name).ToArray()
        );
        Assert.DoesNotContain(located, node => node.Text?.Contains("only-in-script", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("aria-modal=\"false\"", "aria-modal=\"false\"")]
    [InlineData("role=\"menu\"", "role=\"menu\"")]
    public async Task That_Chromium_does_not_call_modal_leaves_no_container_to_answer_with_the_DOM_text(
        string label,
        string attributes
    )
    {
        Assert.NotEmpty(label);
        // showModal() still blocks the page, but the dialog's node carries no `modal: true`, so no dialog is found to
        // exempt the elements that hold it: blocking everything would place <body> with the script's source.
        var page =
            $"""<body><button>Behind modal</button><dialog id="modal" {attributes}><p>In modal</p></dialog><script>document.getElementById('modal').showModal(); // only-in-script</script></body>""";
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        Assert.DoesNotContain(nodes, node => node.Text?.Contains("only-in-script", StringComparison.Ordinal) == true);
    }
}
