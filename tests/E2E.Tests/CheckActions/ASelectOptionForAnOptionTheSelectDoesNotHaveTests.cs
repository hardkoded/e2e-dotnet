// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CheckActions;

/// <summary>
/// A <c>selectOption</c> for an option the select does not have. Ported from upstream <c>check-actions.test.ts</c>. Upstream acts through
/// a locator; the port finds the select by role and name and acts on its node, and Playwright for .NET writes its timeout headline
/// without the <c>&lt;call&gt;:</c> prefix.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ASelectOptionForAnOptionTheSelectDoesNotHaveTests
{
    private const string Country =
        """<label>Country <select id="country"><option>Germany</option><option>France</option></select></label>""";

    [Fact]
    public async Task Names_the_missing_option_and_keeps_the_call_log_in_real_Chromium()
    {
        await RunAsync(
            Country,
            async session =>
            {
                var select = await FindAsync(session, "combobox", "Country");
                var missing = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(select, new LocatorAction.Select("Poland"), CancellationToken.None)
                );
                Assert.Equal("NOT_ACTIONABLE", missing.Code);
                Assert.False(missing.Retryable);
                Assert.Matches(
                    @"(?s)^selectOption found no option labeled ""Poland"": .*Timeout \d+ms exceeded",
                    missing.Message
                );
                // Playwright's own words for the cause: the headline above is chosen from this line.
                Assert.Contains("did not find some options", missing.Message, StringComparison.Ordinal);

                // A select that was disabled while its options loaded still lacks the option once it is enabled.
                await EvaluateAsync<bool>(
                    session,
                    "() => { const s = document.getElementById('country'); s.disabled = true; setTimeout(() => (s.disabled = false), 150); return true; }"
                );
                var late = await Assert.ThrowsAsync<EngineException>(() =>
                    session.PerformAsync(select, new LocatorAction.Select("Poland"), CancellationToken.None)
                );
                Assert.StartsWith(
                    "selectOption found no option labeled \"Poland\": ",
                    late.Message,
                    StringComparison.Ordinal
                );

                // An option the select has is still selected.
                await session.PerformAsync(select, new LocatorAction.Select("France"), CancellationToken.None);
            },
            actionTimeout: CoveredControl.RefusalTimeout
        );
    }
}
