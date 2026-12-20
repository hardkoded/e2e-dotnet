// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Visibility;

[Collection(BrowserCollection.Name)]
public sealed class ADisplayContentsElementAroundASlotTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    private async Task<(bool? Reader, bool Playwright)> HiddenOfAsync(string selector)
    {
        var locator = chromium.Page.Locator(selector);
        var reader = (await chromium.ReadAsync(locator))?.Hidden;
        return (reader, await locator.IsHiddenAsync());
    }

    [Fact]
    public async Task Is_shown_when_a_node_assigned_to_the_slot_is_where_Playwright_reads_only_the_slots_own_children()
    {
        await chromium.Page.SetContentAsync(
            """
            <x-tools id="tools"><button>Invite</button></x-tools>
            <script>
              document.getElementById('tools').attachShadow({ mode: 'open' }).innerHTML = '<div id="toolbar" role="toolbar" aria-label="Actions" style="display:contents"><slot></slot></div>';
            </script>
            """
        );
        Assert.Equal((false, true), await HiddenOfAsync("#toolbar"));
        Assert.Contains(("toolbar", "Actions"), (await chromium.CaptureAsync()).Select(node => (node.Role, node.Name)));
    }

    [Fact]
    public async Task Keeps_a_slots_fallback_text_hidden_while_content_is_assigned_to_the_slot()
    {
        await chromium.Page.SetContentAsync(
            """
            <x-list id="inline"><span>Apples</span></x-list>
            <x-list id="block"><div>Pears</div></x-list>
            <x-list id="empty"></x-list>
            <script>
              for (const host of document.querySelectorAll('x-list')) host.attachShadow({ mode: 'open' }).innerHTML = '<p><slot>No items yet</slot></p>';
            </script>
            """
        );
        Assert.Equal((true, true), await HiddenOfAsync("#inline slot"));
        Assert.Equal((false, false), await HiddenOfAsync("#empty slot"));
        Assert.Equal(
            ["Apples", "Pears", "No items yet"],
            (await chromium.CaptureAsync()).Where(node => node.Role is null).Select(node => node.Text)
        );
    }
}
