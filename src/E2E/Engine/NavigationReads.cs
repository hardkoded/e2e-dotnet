// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Page code the page's own navigation can cut off (upstream's <c>web/src/navigation-reads.ts</c>). A read that changes nothing is read
/// again on the new document; work that may have changed something lets the new document load and then throws its failure. Both decide
/// the same way whether the page replaced the document under them.
/// </summary>
internal static class NavigationReads
{
    /// <summary>
    /// Runs page code that may send the page to another document (upstream's <c>throughNavigation</c>). When it fails because the page
    /// replaced its document under it, the new document is left to load before the failure is thrown, so the step after it does not race
    /// that navigation. The failure itself is thrown unchanged.
    /// </summary>
    public static async Task<T> ThroughNavigationAsync<T>(
        IPage page,
        OperationBudget budget,
        CancellationToken cancellationToken,
        Func<Task<T>> work
    )
    {
        using var documents = new DocumentWatch(page);
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (await ReplacedUnderAsync(page, documents, cause, budget, cancellationToken).ConfigureAwait(false))
            {
                await UntilLoadedAsync(page, budget).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>
    /// Runs a read of <paramref name="page"/> that changes nothing, and reads again when the page replaced the document it read: a page can
    /// leave its document from a timer or a tool that answered first, and the read would otherwise fail on the document being torn down.
    /// With <paramref name="waitForMainFrameLoad"/>, only a new document in the main frame counts, and it loads before the next read, within
    /// the operation's deadline: a frame inside the page detaches before the main frame commits, while the old document still reports itself
    /// loaded. A read that ends before the navigation commits reads the old document. A classified failure is the page's answer and is
    /// thrown unchanged (upstream's <c>readThroughNavigation</c>).
    /// </summary>
    public static async Task<T> ReadThroughNavigationAsync<T>(
        IPage page,
        OperationBudget budget,
        CancellationToken cancellationToken,
        string label,
        Func<OperationBudget, Task<T>> read,
        bool waitForMainFrameLoad = false
    )
    {
        var frames = waitForMainFrameLoad ? WatchedFrames.Main : WatchedFrames.Every;
        for (; ; )
        {
            using var documents = new DocumentWatch(page, frames);
            try
            {
                return await read(budget).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                if (!await ReplacedUnderAsync(page, documents, cause, budget, cancellationToken).ConfigureAwait(false))
                {
                    throw;
                }

                var loaded = waitForMainFrameLoad
                    ? await UntilLoadedAsync(page, budget).ConfigureAwait(false)
                    : Load.Loaded;
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                if (loaded == Load.TimedOut || budget.Expired)
                {
                    throw new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"{label} timed out after {budget.TimeoutMs}ms while the page replaced its document",
                        retryable: false,
                        cause
                    );
                }
            }
        }
    }

    /// <summary>Playwright can time out just before the deadline clock expires. Other failures are left to the next read or step.</summary>
    private static async Task<Load> UntilLoadedAsync(IPage page, OperationBudget budget)
    {
        try
        {
            await page.WaitForLoadStateAsync(
                    LoadState.Load,
                    new PageWaitForLoadStateOptions { Timeout = Math.Max(1, (float)budget.Left.TotalMilliseconds) }
                )
                .ConfigureAwait(false);
            return Load.Loaded;
        }
        catch (Exception cause) when (WebErrors.IsPlaywright(cause))
        {
            return cause is System.TimeoutException ? Load.TimedOut : Load.Failed;
        }
    }

    /// <summary>
    /// Whether <paramref name="cause"/> came from the page replacing its document while <paramref name="documents"/> watched it: a frame
    /// committed a new document or detached. The commit's event can arrive after the rejection, so a failure that reads like a navigation
    /// race waits a short grace for it. A classified failure is the page's answer, and a timeout, or a failure of an aborted operation,
    /// never counts.
    /// </summary>
    private static async Task<bool> ReplacedUnderAsync(
        IPage page,
        DocumentWatch documents,
        Exception cause,
        OperationBudget budget,
        CancellationToken cancellationToken
    )
    {
        if (
            cause is E2EException or System.TimeoutException or OperationCanceledException
            || cancellationToken.IsCancellationRequested
        )
        {
            return false;
        }

        // The destroyed context is reported before the frame's new document is announced: one round trip to the page lets the
        // announcement land (upstream's caret cleanup is that round trip).
        await SettleDocumentEventsAsync(page, documents, budget).ConfigureAwait(false);
        if (!documents.Replaced && WebErrors.IsNavigationRace(cause))
        {
            var grace = TimeSpan.FromMilliseconds(
                Math.Min(DocumentWatch.NavigationEventGraceMs, budget.Left.TotalMilliseconds)
            );
            await documents.WhenReplacedAsync(grace, cancellationToken).ConfigureAwait(false);
        }

        return documents.Replaced;
    }

    // Round trips to the page until one is answered or the watch heard of a new document: a page mid-navigation fails them too, until its new document is announced.
    private static async Task SettleDocumentEventsAsync(IPage page, DocumentWatch documents, OperationBudget budget)
    {
        for (var attempt = 0; attempt < 5 && !documents.Replaced; attempt++)
        {
            try
            {
                await budget
                    .WithinAsync(PageWorld.PageEvaluateAsync<JsonElement?>(page, "() => 0"))
                    .ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException)
            {
                // The caller aborted: its own check after this settle sees the cancellation.
                return;
            }
            catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is EngineException)
            {
                await Task.Delay(10).ConfigureAwait(false);
            }
        }
    }

    private enum Load
    {
        Loaded,
        TimedOut,
        Failed,
    }
}
