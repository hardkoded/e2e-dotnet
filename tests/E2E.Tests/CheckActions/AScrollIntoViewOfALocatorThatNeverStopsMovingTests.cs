// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CheckActions;

/// <summary>
/// A scroll into view of a locator that never stops moving. Ported from upstream <c>check-actions.test.ts</c>: upstream acts through the
/// locator and its headline names <c>locator.scrollIntoViewIfNeeded</c>; the port resolves a located node to its element handle first
/// (<c>WebEngineAdapter.FindElementAsync</c>), and a Playwright for .NET timeout headline carries the <c>Class.MethodAsync:</c> prefix that 1.66
/// added (the pattern allows it), ahead of <c>Timeout &lt;ms&gt;ms exceeded</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AScrollIntoViewOfALocatorThatNeverStopsMovingTests
{
    [Fact]
    public async Task Partial_Names_its_timeout_in_whole_milliseconds()
    {
        await RunAsync(
            """
            <style>@keyframes s{from{margin-left:0}to{margin-left:200px}}</style>
            <div style="height:3000px"></div><button style="animation: s 0.1s infinite alternate">Move</button>
            """,
            async session =>
            {
                var located = Assert.Single(
                    await session.LocateAsync(
                        WebLocators.SelectorNode("button"),
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None
                    )
                );
                var error = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(located, new LocatorAction.ScrollIntoView(), CancellationToken.None)
                );
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Matches(
                    @"^scrollIntoView did not become actionable in time: (?:[\w.]+: )?Timeout \d+ms exceeded\. element is not stable",
                    error.Message
                );
            },
            actionTimeout: TimeSpan.FromMilliseconds(1500)
        );
    }
}
