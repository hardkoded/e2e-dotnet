// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('fill()')</c> in upstream's <c>packages/electron/tests/integration/actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class FillTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Clears_an_empty_element_in_an_editing_host_without_deleting_the_text_after_it()
    {
        var page =
            "<body><div id=\"editor\" contenteditable>Before <span data-testid=\"part\"></span> after</div></body>";
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        var part = await on.ByTestIdAsync("part");
        await on.PerformAsync(part, new LocatorAction.Clear());
        Assert.Equal(
            "Before  after",
            await on
                .Windows.Require()
                .Page.EvaluateAsync<string>("() => document.getElementById('editor')?.textContent")
        );
        // A comment inside the element leaves the same caret.
        await on
            .Windows.Require()
            .Page.EvaluateAsync<object>(
                "() => document.querySelector('[data-testid=\"part\"]')?.append(document.createComment('note'))"
            );
        await on.PerformAsync(part, new LocatorAction.Clear());
        Assert.Equal(
            "Before  after",
            await on
                .Windows.Require()
                .Page.EvaluateAsync<string>("() => document.getElementById('editor')?.textContent")
        );
    }

    [Fact]
    public async Task Refuses_the_text_of_a_label_inside_an_open_modal_dialog_when_the_control_it_names_is_behind_the_modal()
    {
        var page = """
            <body><input id="due" type="date" value="2026-01-02" oninput="document.title = 'written'"><dialog id="modal"><label for="due">Due</label></dialog>
                  <script>document.getElementById('modal').showModal()</script></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        var label = await on.TextAsync("Due");
        await on.RejectsAsync(label, new LocatorAction.Fill("2026-03-04", false), "NOT_ACTIONABLE", "inert");
        Assert.Equal(
            ["2026-01-02", ""],
            (
                await on
                    .Windows.Require()
                    .Page.EvaluateAsync<string[]>("() => [document.getElementById('due').value, document.title]")
            )!
        );
    }
}
