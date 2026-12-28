// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A tab whose renderer crashed (upstream's <c>crashedFlag</c>, <c>markCrashed</c> and <c>throwIfCrashed</c> of
/// <c>chromium/page.ts</c>): every read, action and input fails at once until a navigation or a reload recovers it.
/// </summary>
public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession
    {
        // Each page's crash, which the input in flight on it waits for too.
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IPage, TaskCompletionSource> _crashes =
            new();

        private TaskCompletionSource CrashOf(IPage page) =>
            _crashes.GetValue(page, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        private void MarkCrashed(IPage page) => CrashOf(page).TrySetResult();

        private bool Crashed(IPage page) => CrashOf(page).Task.IsCompleted;

        /// <summary>
        /// Awaits an input's <paramref name="work"/>, failing it when <paramref name="page"/> crashes first (upstream's
        /// <c>failPending</c>): a renderer that crashed may never answer it.
        /// </summary>
        private async Task UnlessCrashedAsync(IPage page, Task work, string label)
        {
            var first = await Task.WhenAny(work, CrashOf(page).Task).ConfigureAwait(false);
            if (first != work && !work.IsCompleted)
            {
                _ = work.ContinueWith(
                    static task => task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
                throw WebErrors.PageCrashedWhileSent(label);
            }

            await work.ConfigureAwait(false);
        }

        /// <summary>Fails a call on a crashed page; <see cref="Page"/> names the tab the call is on.</summary>
        private void ThrowIfCrashed(IPage page)
        {
            if (Crashed(page))
            {
                throw WebErrors.PageCrashed();
            }
        }

        /// <summary>
        /// .NET-only: Playwright cannot navigate a crashed page again, where upstream's CDP page navigates the same target, so the tab gets
        /// a new page of the same context before a navigation or a reload. The new page has an empty history and session storage (issue
        /// #4770). Returns the URL a reload has to load: the one the tab showed when it crashed, while no navigation has committed since;
        /// else null. The caller then takes a new <see cref="TabTarget"/> for the tab.
        /// </summary>
        private async Task<string?> ReplaceCrashedPageAsync(OperationBudget budget, CancellationToken cancellationToken)
        {
            var tab = _scope.Value?.Tab ?? ShownTab();
            if (tab is null || !Crashed(tab.Page))
            {
                return tab?.CrashedUrl;
            }

            var crashed = tab.Page;
            var url = tab.CrashedUrl ?? crashed.Url;
            var context = RequireContext();
            var generation = Token();
            var page = await CreatePageAsync(context).ConfigureAwait(false);
            var shown = false;
            var replaced = false;
            try
            {
                page.SetDefaultTimeout(ActionMs);
                if (_viewport is { } viewport)
                {
                    await SetViewportAsync(page, viewport.Width, viewport.Height).ConfigureAwait(false);
                }

                await (_emulated.TryGetValue(page, out var emulated) ? emulated : ApplyMediaAsync(page)).ConfigureAwait(
                    false
                );
                var target = _persistent is null ? null : await TargetIdentityAsync(page).ConfigureAwait(false);
                Check(generation);
                cancellationToken.ThrowIfCancellationRequested();
                lock (_tabsLock)
                {
                    // A caller already told its navigation timed out leaves the tab as it was.
                    budget.ThrowIfExpired();
                    if (!ReferenceEquals(_context, context) || _disposed || !_tabs.Has(tab))
                    {
                        throw new EngineException(
                            EngineErrorCodes.NodeStale,
                            "the tab changed while its page was replaced",
                            retryable: true
                        );
                    }

                    // Another navigation of the tab may have replaced the crashed page meanwhile.
                    if (ReferenceEquals(tab.Page, crashed))
                    {
                        replaced = true;
                        shown = ReferenceEquals(_page, crashed);
                        _pageLogs.Assign(page, new PageScreen(_tabs.IdOf(tab), _tabs.IsFirst(tab)));
                        tab.Page = page;
                        tab.Target = target;
                        tab.CrashedUrl = url;
                        tab.Refs.Clear();
                        WatchTab(tab);
                        page.FrameNavigated += (_, frame) => Restored(tab, page, frame);
                        if (shown)
                        {
                            _page = page;
                            _target = target ?? _target;
                        }
                    }
                }
            }
            catch
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            if (!replaced)
            {
                await page.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return tab.CrashedUrl;
            }

            if (shown)
            {
                await VideoPageClosingAsync().ConfigureAwait(false);
            }

            await crashed.CloseAsync().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (shown)
            {
                await VideoPageOpenedAsync(page).ConfigureAwait(false);
            }

            return url;
        }

        // A document of the app on the new page: the tab's crash is behind it. An error page leaves the URL to load again.
        private static void Restored(AttemptTab tab, IPage page, IFrame frame)
        {
            if (
                ReferenceEquals(frame, page.MainFrame)
                && !frame.Url.StartsWith("chrome-error://", StringComparison.Ordinal)
                && !string.Equals(frame.Url, "about:blank", StringComparison.Ordinal)
            )
            {
                tab.CrashedUrl = null;
            }
        }
    }
}
