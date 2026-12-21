// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ReadNodeChecked;

[Collection(BrowserCollection.Name)]
public sealed class AControlAdoptedFromAnotherFrameTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Reads_its_value_and_checked_or_selected_state_though_it_keeps_that_frames_prototypes()
    {
        await chromium.Page.SetContentAsync(
            """
            <iframe></iframe><form></form>
            <script>
              const source = document.querySelector('iframe').contentDocument;
              source.body.innerHTML = '<input data-testid="driver" value="Sam"><input type="checkbox" data-testid="agree" checked>'
                + '<select data-testid="plan"><option>Solo</option><option data-testid="team" selected>Team</option></select>';
              document.querySelector('form').append(...source.body.children);
            </script>
            """
        );
        Assert.False(
            await chromium.Page.GetByTestId("driver").EvaluateAsync<bool>("el => el instanceof HTMLInputElement")
        );
        async Task<JsonElement> ReadAsync(string testId) =>
            await chromium
                .Page.GetByTestId(testId)
                .EvaluateAsync<JsonElement>(
                    ReadSemantics.Function,
                    new
                    {
                        testIdAttribute = "data-testid",
                        secureFieldSelector = E2E.Engine.ReadNode.SecureFieldSelector,
                        mode = new { kind = "node" },
                    }
                );
        Assert.Equal("Sam", (await ReadAsync("driver")).GetProperty("value").GetString());
        Assert.True((await ReadAsync("agree")).GetProperty("checked").GetBoolean());
        Assert.Equal("Team", (await ReadAsync("plan")).GetProperty("value").GetString());
        Assert.True((await ReadAsync("team")).GetProperty("selected").GetBoolean());
    }
}
