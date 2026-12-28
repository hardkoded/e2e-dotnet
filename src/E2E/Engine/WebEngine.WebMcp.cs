// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession
    {
        /// <summary>One turn of <c>screen.webMcp</c> on the tab the operation names (upstream's <c>createWebMcp</c> host).</summary>
        public Task<T> RunWebMcpAsync<T>(
            string label,
            Func<IWebMcpTab, OperationBudget, Task<T>> work,
            Func<Exception, string, Exception> translate,
            OperationContext context,
            CancellationToken cancellationToken
        ) => OnTabAsync(context, () => GuardAsync(label, cancellationToken, async () =>
                    {
                        var budget = Budget(label, cancellationToken, context.Timeout);
                        try
                        {
                            return await work(new WebMcpTab(Page, budget, cancellationToken), budget)
                                .ConfigureAwait(false);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // A failure the test already classified (a missing tool) is the answer; the rest is read by the call.
                            throw ex is TestException ? ex : translate(ex, label);
                        }
                    }), cancellationToken: cancellationToken);

        /// <summary>The page the step's tab shows, asked within one turn on it.</summary>
        private sealed class WebMcpTab(IPage page, OperationBudget budget, CancellationToken cancellationToken)
            : IWebMcpTab
        {
            /// <summary>
            /// Asks the page for its tools. A listing runs no tool, so one cut off by the page loading another document is read again once that
            /// document has loaded: the scripts that register its tools run while it loads.
            /// </summary>
            public Task<WebMcpReadyAnswer> ListAsync(string label) =>
                NavigationReads.ReadThroughNavigationAsync(
                    page,
                    budget,
                    cancellationToken,
                    label,
                    read => AskAsync(read, label, null),
                    waitForMainFrameLoad: true
                );

            public Task<WebMcpReadyAnswer> CallAsync(string label, WebMcpPageCall call) =>
                NavigationReads.ThroughNavigationAsync(page, budget, cancellationToken, () =>
                    AskAsync(budget, label, call)
                );

            /// <summary>Asks the page, and refuses one that has no WebMCP. The page itself is asked, because a browser the engine attaches to was launched elsewhere.</summary>
            private async Task<WebMcpReadyAnswer> AskAsync(
                OperationBudget within,
                string label,
                WebMcpPageCall? call
            ) =>
                WebMcp.WebMcpAnswer(
                    (
                        await within
                            .WithinAsync(
                                PageWorld.FrameEvaluateMainWorldAsync<System.Text.Json.JsonElement?>(
                                    page.MainFrame,
                                    WebMcp.AskModelContext,
                                    call is null ? "null" : WebMcp.CallJson(call),
                                    userGesture: true
                                )
                            )
                            .ConfigureAwait(false)
                    )?.GetString() ?? "",
                    label
                );
        }
    }
}
