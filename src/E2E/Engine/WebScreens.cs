// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The engine's <c>screens</c> group: the handle's tabs, each addressable on its own (upstream's <c>web/src/screens.ts</c>). A call that
/// names a tab reads or acts on it in the background; <c>ActivateScreenAsync</c> alone shows it.
/// </summary>
public sealed partial class WebEngine
{
    /// <summary>How long a tab gets to say its document's title, as a window of <c>@e2e-dev/electron</c> does (upstream's <c>TITLE_MS</c>).</summary>
    private static readonly TimeSpan TitleBudget = TimeSpan.FromSeconds(1);

    /// <summary>The least a tab gets to say its title when its call has next to no time left.</summary>
    private static readonly TimeSpan TitleFloor = TimeSpan.FromMilliseconds(50);

    private sealed partial class WebSession
    {
        /// <summary>The open tabs as the engine's screens, in the order they opened (upstream's <c>screens.list</c>).</summary>
        public Task<IReadOnlyList<EngineScreen>> ListScreensAsync(
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            GuardAsync(
                "screens",
                cancellationToken,
                async () =>
                {
                    RequireContext();
                    var tabs = OpenTabs().Where(IsOpen).ToArray();
                    var listed = await Task.WhenAll(
                            tabs.Select(async tab =>
                            {
                                try
                                {
                                    return await DescribeAsync(tab, context, cancellationToken).ConfigureAwait(false);
                                }
                                catch when (tab.Page.IsClosed && !cancellationToken.IsCancellationRequested)
                                {
                                    // A tab that closed while it was read is not an open screen.
                                    return null;
                                }
                            })
                        )
                        .ConfigureAwait(false);
                    return (IReadOnlyList<EngineScreen>)[.. listed.OfType<EngineScreen>()];
                }
            );

        /// <summary>Shows the tab <paramref name="id"/> names (upstream's <c>screens.focus</c>).</summary>
        public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync("screens", cancellationToken, () => ShowTabAsync(Target(id).Tab));

        /// <summary>Closes the tab <paramref name="id"/> names; the tab shown next is shown before it resolves (upstream's <c>screens.close</c>).</summary>
        public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync("screens", cancellationToken, () => CloseTabAsync(Target(id).Tab));

        /// <summary>Opens a blank tab in the background (upstream's <c>screens.open</c>).</summary>
        public Task<EngineScreen> OpenScreenAsync(OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync(
                "screens",
                cancellationToken,
                async () =>
                    await DescribeAsync(
                            await OpenTabAsync().ConfigureAwait(false),
                            context,
                            cancellationToken
                        )
                        .ConfigureAwait(false)
            );

        private async Task<EngineScreen> DescribeAsync(
            AttemptTab tab,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            var id = IdOf(tab);
            var title = await TitleOfAsync(tab.Page, context, cancellationToken).ConfigureAwait(false);
            return new EngineScreen(id, title, ReferenceEquals(ShownTab(), tab), IsFirst(tab))
            {
                Location = tab.Page.Url,
            };
        }

        /// <summary>
        /// The document title of a tab. A read that loses its document to a navigation is made again of the document that replaced it: the
        /// title a user reads is the new one. A tab that does not say it within <see cref="TitleBudget"/> (its page is busy) has an empty
        /// one, so it holds back no listing of the others (upstream's <c>titleOf</c>).
        /// </summary>
        private static async Task<string> TitleOfAsync(
            IPage page,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            // .NET-only floor: a read is an IPC round trip, which a deadline of upstream's `Math.max(1, ...)` milliseconds would cut off before it answers.
            var limit = context.Timeout is { } timeout && timeout < TitleBudget ? timeout : TitleBudget;
            limit = limit < TitleFloor ? TitleFloor : limit;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(limit);
            async Task<string> Read()
            {
                for (; ; )
                {
                    try
                    {
                        return await page.TitleAsync().ConfigureAwait(false);
                    }
                    catch (Exception cause)
                        when (!page.IsClosed
                            && cause is not System.TimeoutException
                            && WebErrors.IsNavigationRace(cause)
                            && !cancellationToken.IsCancellationRequested
                            && !deadline.IsCancellationRequested
                        ) { }
                }
            }

            try
            {
                return await Read().WaitAsync(deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return "";
            }
        }
    }
}
