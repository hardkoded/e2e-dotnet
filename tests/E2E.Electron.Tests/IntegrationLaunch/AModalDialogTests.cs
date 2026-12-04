// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Upstream's <c>describe('a modal dialog')</c> of <c>tests/integration/launch.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class AModalDialogTests : IAsyncDisposable
{
    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    [Fact]
    public async Task Leaves_the_page_behind_it_to_a_text_query_with_no_role_as_inert_content_is()
    {
        // The field's wrapper is one Chromium's tree leaves out; the script's source is text only the DOM holds.
        const string page =
            """<body><button>Behind modal</button><dialog id="modal"><p>In modal</p><div class="field"><input aria-label="Name"><span style="display:none">Required</span></div><button>Submit</button></dialog><script>document.getElementById('modal').showModal(); // only-in-script</script></body>""";
        var launched = _apps.AppWith(DomReads.LoadingPage(page));
        await launched.LaunchAsync();
        var nodes = await DomReads.NodesAsync(launched.Windows.Require());
        Assert.Equal(
            new string?[] { "generic" },
            nodes.Where(node => node.Text == "Behind modal").Select(node => node.Role).ToArray()
        );
        Assert.Equal(
            new string?[] { "Submit" },
            nodes.Where(node => node.Role == "button").Select(node => node.Name).ToArray()
        );
        Assert.Contains(nodes, node => node.Role == "dialog");
        // The dialog's content and the elements that hold the dialog are in the tree, so none of them reads the DOM's
        // text: not the hidden message in the dialog, nor the script.
        Assert.DoesNotContain(nodes, node => node.Text?.Contains("Required", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(nodes, node => node.Text?.Contains("only-in-script", StringComparison.Ordinal) == true);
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
