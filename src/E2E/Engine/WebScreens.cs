// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The engine's <c>screens</c> group: the handle's tabs, each addressable on its own (upstream's <c>web/src/screens.ts</c>). A call that
/// names a tab reads or acts on it in the background; <c>ActivateScreenAsync</c> alone shows it.
/// </summary>
public sealed partial class WebEngineAdapter
{
    /// <summary>
    /// How long a Chromium tab gets to say its document's title before it is listed with the one the browser holds (upstream's
    /// <c>TITLE_TIMEOUT_MS</c>).
    /// </summary>
    private static readonly TimeSpan TitleBudget = TimeSpan.FromMilliseconds(250);

    /// <summary>The same for Firefox and WebKit, where the browser holds no title to fall back to (.NET-only: upstream is Chromium).</summary>
    private static readonly TimeSpan UnshownTitleBudget = TimeSpan.FromSeconds(1);

    /// <summary>The least a tab gets to say its title when its call has next to no time left.</summary>
    private static readonly TimeSpan TitleFloor = TimeSpan.FromMilliseconds(50);

    private sealed partial class WebSession
    {
        /// <summary>The open tabs as the engine's screens, in the order they opened (upstream's <c>screens.list</c>).</summary>
        public Task<IReadOnlyList<EngineScreen>> ScreensAsync(
            OperationContext context,
            CancellationToken cancellationToken
        ) => GuardAsync("screens", cancellationToken, async () =>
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
            });

        /// <summary>Shows the tab <paramref name="id"/> names (upstream's <c>screens.focus</c>).</summary>
        public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync("screens", cancellationToken, () => ShowTabAsync(Target(id).Tab));

        /// <summary>Closes the tab <paramref name="id"/> names; the tab shown next is shown before it resolves (upstream's <c>screens.close</c>).</summary>
        public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
            GuardAsync("screens", cancellationToken, () => CloseTabAsync(Target(id).Tab));

        /// <summary>Opens a blank tab in the background (upstream's <c>screens.open</c>).</summary>
        public Task<EngineScreen> OpenScreenAsync(OperationContext context, CancellationToken cancellationToken) =>
            DeadlineAsync("screens", context, cancellationToken, token =>
                GuardAsync("screens", token, async () =>
                    await DescribeAsync(await OpenTabAsync(token).ConfigureAwait(false), context, token)
                        .ConfigureAwait(false)
                )
            );

        private async Task<EngineScreen> DescribeAsync(
            AttemptTab tab,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            var id = IdOf(tab);
            var title = await TitleOfAsync(tab, context, cancellationToken).ConfigureAwait(false);
            return new EngineScreen(id, title, ReferenceEquals(ShownTab(), tab), IsFirst(tab))
            {
                Location = tab.Page.Url,
            };
        }

        /// <summary>
        /// The document title of a tab. A read that loses its document to a navigation is made again of the document that replaced it: the
        /// title a user reads is the new one. A Chromium tab that does not say it within <see cref="TitleBudget"/> (its page is busy) has
        /// the title the browser holds, so it holds back no listing of the others, and a later listing does not wait for the same read
        /// again (upstream's <c>CdpPage.title</c>). A Firefox or WebKit tab has an empty one after <see cref="UnshownTitleBudget"/>.
        /// </summary>
        private static async Task<string> TitleOfAsync(
            AttemptTab tab,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            var page = tab.Page;
            var chromium = PageWorld.IsChromium(page);
            var pending =
                tab.TitleRead is { } held && held.Page == page && !held.Read.IsCompleted ? held : ReadTitle(tab);
            var budget = chromium ? TitleBudget : UnshownTitleBudget;
            var limit = budget - Stopwatch.GetElapsedTime(pending.StartedAt);
            if (context.Timeout is { } timeout && timeout < limit)
            {
                limit = timeout;
            }

            // .NET-only floor: a read is an IPC round trip, which a deadline of upstream's `Math.max(0, ...)` milliseconds would cut off before it answers.
            limit = limit < TitleFloor ? TitleFloor : limit;
            try
            {
                return await pending.Read.WaitAsync(limit, cancellationToken).ConfigureAwait(false);
            }
            catch (System.TimeoutException)
            {
                // The read may have answered as the wait ran out.
                if (pending.Read.IsCompletedSuccessfully)
                {
                    return await pending.Read.ConfigureAwait(false);
                }

                return chromium ? await ShownTitleAsync(page, cancellationToken).ConfigureAwait(false) : "";
            }
        }

        /// <summary>Starts a read of the title of the tab's document, which later listings share while it is unanswered (upstream's <c>readTitle</c>).</summary>
        private static PendingTitle ReadTitle(AttemptTab tab)
        {
            var page = tab.Page;
            async Task<string> Read()
            {
                for (var tries = 0; tries < 3; tries++)
                {
                    try
                    {
                        return await page.TitleAsync().ConfigureAwait(false);
                    }
                    catch (Exception cause)
                        when (!page.IsClosed
                            && cause is not System.TimeoutException
                            && WebErrors.IsNavigationRace(cause)
                        )
                    {
                        // The document was replaced under the read: read the one that replaced it.
                        continue;
                    }
                }

                return "";
            }

            var pending = new PendingTitle(page, Read(), Stopwatch.GetTimestamp());
            // A listing that gave up on the read leaves nobody to see it fail.
            _ = pending.Read.ContinueWith(
                static read => _ = read.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            tab.TitleRead = pending;
            return pending;
        }

        /// <summary>
        /// The title the browser holds for a Chromium tab, which its process answers while the page is busy (upstream's <c>shownTitle</c>).
        /// </summary>
        private static async Task<string> ShownTitleAsync(IPage page, CancellationToken cancellationToken)
        {
            async Task<string> Read()
            {
                var session = await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false);
                try
                {
                    var history = await session.SendAsync("Page.getNavigationHistory").ConfigureAwait(false);
                    var current = history!.Value.GetProperty("currentIndex").GetInt32();
                    return history.Value.GetProperty("entries")[current].GetProperty("title").GetString() ?? "";
                }
                finally
                {
                    _ = session
                        .DetachAsync()
                        .ContinueWith(
                            static detach => _ = detach.Exception,
                            CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                }
            }

            var read = Read();
            try
            {
                return await read.WaitAsync(TitleBudget, cancellationToken).ConfigureAwait(false);
            }
            catch (System.TimeoutException)
            {
                return "";
            }
            catch (PlaywrightException cause)
                when (cause.Message.Contains("Not attached to an active page", StringComparison.Ordinal))
            {
                return "";
            }
        }
    }
}
