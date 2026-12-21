// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CheckActions;

/// <summary>A box the app checks while the check waits for it. Ported from upstream <c>check-actions.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ABoxTheAppChecksWhileTheCheckWaitsForItTests
{
    [Fact]
    public Task Clicks_nothing_so_the_state_the_app_set_stays() =>
        RunAsync(
            """<label><input type="checkbox" id="box" disabled onchange="window.saved = this.checked">Notify</label>""",
            async session =>
            {
                var box = await FindAsync(session, "checkbox", "Notify");
                // A settings page that loads the saved preference, then enables the box.
                await EvaluateAsync<bool>(
                    session,
                    """
                    () => {
                      setTimeout(() => {
                        const loaded = document.querySelector('#box');
                        loaded.checked = true;
                        loaded.disabled = false;
                      }, 300);
                      return true;
                    }
                    """
                );
                await session.PerformAsync(box, new LocatorAction.Check(), CancellationToken.None);
                Assert.True(await EvaluateAsync<bool>(session, "() => document.getElementById('box').checked"));
                Assert.False(await EvaluateAsync<bool>(session, "() => 'saved' in window"));
            },
            TimeSpan.FromSeconds(5)
        );
}
