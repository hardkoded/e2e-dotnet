// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.Locate;

/// <summary>Ported from <c>describe('candidate reads')</c> in upstream's <c>packages/electron/tests/integration/locate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class CandidateReadsTests(LocateWindow fixture) : IClassFixture<LocateWindow>
{
    private TestWindow Opened => fixture.Opened;

    private Task<IReadOnlyList<SemanticNode>> Locate(LocatorExpression expression) => fixture.LocateAsync(expression);

    [Theory]
    [InlineData("testid")]
    [InlineData("placeholder")]
    [InlineData("label")]
    public async Task Finds_a_field_by_kind_beside_a_form_with_a_control_named_hasAttribute(string kind)
    {
        await Opened.SetContentAsync(
            """
            <form><input name="hasAttribute"></form>
            <canvas><form><input name="hasAttribute"></form></canvas>
            <label>Search<input data-testid="Search" placeholder="Search"></label>
            """
        );
        var found = await Locate(
            LocatorExpression.For(kind, TextMatch.FromString("Search"), new TextMatchOptions(), "value")
        );
        var node = Assert.Single(found);
        Assert.Equal("textbox", node.Role);
        Assert.Equal("Search", node.Name);
    }

    [Fact]
    public async Task Walks_past_a_form_with_a_control_named_hasAttribute_in_unread_canvas_content()
    {
        await Opened.SetContentAsync(
            """<div hidden><canvas><form><input name="hasAttribute"></form></canvas></div><button>Save</button>"""
        );
        Assert.Equal("button", Assert.Single(await Locate(LocateWindow.Text("Save"))).Role);
    }

    [Fact]
    public async Task Reads_a_button_beside_a_visible_form_with_a_control_named_hasAttribute()
    {
        await Opened.SetContentAsync("""<form><input name="hasAttribute"></form><button>Save</button>""");
        var located = await ElectronLocate.LocateInAsync(
            fixture.DevTools,
            fixture.Window,
            LocateWindow.Role("button", null),
            fixture.Context,
            true
        );
        Assert.Equal("Save", Assert.Single(located.Nodes).Name);
    }

    [Fact]
    public async Task Counts_skipped_elements_only_when_the_locator_limits_the_whole_document()
    {
        await Opened.SetContentAsync(
            """<button>First</button><div aria-hidden="true"><div></div></div><button>Last</button>"""
        );
        Task<PageRead> Read(bool countSkipped) =>
            fixture.DevTools.ReadAsync(
                fixture.Window.Page,
                new PageReadOptions
                {
                    TestIdAttribute = "data-testid",
                    SecureFieldSelector = ReadNode.SecureFieldSelector,
                    Mode = new ReadModeOptions(
                        "all",
                        4,
                        fixture.Window.Page.ReserveIds(4),
                        Filter: new AllCandidateFilter("role", "button"),
                        CountSkipped: countSkipped
                    ),
                },
                []
            );

        var counted = await Read(true);
        Assert.Equal([null, "First"], counted.Nodes.Select(node => node.Role is null ? null : node.Name));
        Assert.True(counted.Truncated);
        var uncounted = await Read(false);
        Assert.Equal([null, "First", "Last"], uncounted.Nodes.Select(node => node.Role is null ? null : node.Name));
        Assert.False(uncounted.Truncated);
    }

    [Fact]
    public async Task Reuses_ids_across_queries_but_gives_a_replacement_a_fresh_id_and_reads_its_current_state()
    {
        await Opened.SetContentAsync("""<button data-testid="action">Save</button>""");
        var save = (await Locate(LocateWindow.Role("button", null)))[0];
        var byId = LocateWindow.TestId("action");
        Assert.Equal(save.Ref, (await Locate(byId))[0].Ref);
        await Opened.InPageAsync<object>(
            """
            () => {
              document.querySelector('button').outerHTML = '<button data-testid="action" disabled>Saving</button>';
            }
            """
        );
        var saving = (await Locate(byId))[0];
        Assert.Equal("Saving", saving.Name);
        Assert.True(saving.States?.Disabled);
        Assert.NotEqual(save.Ref.Id, saving.Ref.Id);
        Assert.Empty(await Locate(LocateWindow.Role("button", "Save")));
    }
}
