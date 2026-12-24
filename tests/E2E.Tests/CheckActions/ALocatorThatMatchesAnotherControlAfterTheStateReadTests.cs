// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CheckActions;

/// <summary>
/// Upstream's <c>describe('a locator that matches another control after the state read')</c> of <c>check-actions.test.ts</c>. Upstream
/// moves the attribute from inside a proxy of the Playwright locator; the port resolves its locator inside the engine, so the page moves it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ALocatorThatMatchesAnotherControlAfterTheStateReadTests
{
    [Fact]
    public async Task Clicks_the_control_it_read_not_the_one_the_locator_matches_now()
    {
        await RunWithScreenAsync(
            """
            <label><input type="checkbox" id="first" data-pick>First</label>
            <label><input type="checkbox" id="second">Second</label>
            <script>
              first.addEventListener('pointerenter', () => { first.removeAttribute('data-pick'); second.setAttribute('data-pick', ''); });
            </script>
            """,
            async session =>
            {
                await session.Web().Locator("[data-pick]").CheckAsync();
                var states = await session
                    .Web()
                    .EvaluateAsync<string>(
                        "() => [first.checked, second.checked, second.hasAttribute('data-pick')].join()"
                    );
                Assert.Equal("true,false,true", states);
            }
        );
    }

    [Fact]
    public async Task Checks_the_control_the_locator_matches_once_its_hidden_frame_shows()
    {
        await RunWithScreenAsync(
            """
            <iframe hidden srcdoc="<input type=checkbox id=old checked data-pick><input type=checkbox id=new>"></iframe>
            """,
            async session =>
            {
                var check = session.Web().FrameLocator("iframe").Locator("[data-pick]").CheckAsync();
                await Task.Delay(500);
                Assert.False(check.IsCompleted);
                await session
                    .Web()
                    .EvaluateAsync<object>(
                        "() => { const frame = document.querySelector('iframe'); frame.contentDocument.getElementById('old').removeAttribute('data-pick'); frame.contentDocument.getElementById('new').setAttribute('data-pick', ''); frame.hidden = false; }"
                    );
                await check;
                Assert.True(
                    await session
                        .Web()
                        .EvaluateAsync<bool>(
                            "() => document.querySelector('iframe').contentDocument.getElementById('new').checked"
                        )
                );
            },
            actionTimeout: TimeSpan.FromSeconds(10)
        );
    }
}
