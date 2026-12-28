// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Reads a node of an earlier observation through the frames the observation listed for it, and runs a query inside its document
/// (upstream's <c>web/src/observed-frame.ts</c>, <c>withObservedFrame</c> and <c>probeMatches</c>).
/// </summary>
internal static class ObservedFrame
{
    /// <summary>
    /// Runs <paramref name="read"/> on the observed element and the iframe elements around it, once each selector uniquely reaches the
    /// actual ancestor before it enters it. Null when the observation is stale or the path no longer holds (upstream's
    /// <c>withObservedFrame</c>).
    /// </summary>
    public static async Task<T?> WithAsync<T>(
        IPage page,
        RefRegistry refs,
        Func<IFrame, string> frameUrl,
        string? site,
        string id,
        IReadOnlyList<string> selectors,
        OperationBudget budget,
        Func<IElementHandle, IReadOnlyList<IElementHandle>, Task<T>> read
    )
        where T : class
    {
        // Retrying the same observation cannot restore a document that navigated away.
        (IElementHandle Element, IDisposable Pin) target;
        try
        {
            target = await refs.ObservedElementAsync(id).ConfigureAwait(false);
        }
        catch (EngineException ex) when (ex.Code == EngineErrorCodes.NodeStale && ex.Retryable)
        {
            return null;
        }
        catch (Exception ex) when (WebErrors.IsPlaywright(ex))
        {
            // The element's document went away under the handle: nothing to probe.
            return null;
        }

        using var pin = target.Pin;
        var owner = await OwnerFrameAsync(target.Element, budget).ConfigureAwait(false);
        var ancestors = new List<IFrame>();
        for (var at = owner; at is not null && at.ParentFrame is not null; at = at.ParentFrame)
        {
            ancestors.Insert(0, at);
        }

        if (selectors.Count == 0 || ancestors.Count != selectors.Count)
        {
            return null;
        }

        var frames = new List<IElementHandle>();
        try
        {
            var frame = page.MainFrame;
            for (var index = 0; index < selectors.Count; index++)
            {
                var matches = await budget
                    .WithinAsync(PageWorld.QueryHandlesAsync(frame.Locator(selectors[index]), frame))
                    .ConfigureAwait(false);
                frames.AddRange(matches);
                if (matches.Count != 1)
                {
                    return null;
                }

                var child = await budget.WithinAsync(matches[0].ContentFrameAsync()).ConfigureAwait(false);
                if (
                    child is null
                    || !ReferenceEquals(child, ancestors[index])
                    || !WebEngineAdapter.IsOnSiteFrame(frameUrl(child), site)
                )
                {
                    return null;
                }

                frame = child;
            }

            return await read(target.Element, frames).ConfigureAwait(false);
        }
        finally
        {
            foreach (var frame in frames)
            {
                WebSupport.DisposeQuietly(frame);
            }
        }
    }

    /// <summary>
    /// The elements a locator matches inside the document of <paramref name="target"/>. A Frame survives navigation. A Document handle
    /// taken through the original observation cannot move to its replacement, even during selector evaluation. Playwright's handle API
    /// only accepts strings, so this uses the pinned version's compiled selector, or declines the probe if that representation changes
    /// (upstream's <c>probeMatches</c>).
    /// </summary>
    public static async Task<IReadOnlyList<IElementHandle>> ProbeMatchesAsync(
        IElementHandle target,
        ILocator locator,
        OperationBudget budget
    )
    {
        var selector = CompiledSelector(locator);
        if (selector is null)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "Playwright did not expose the compiled locator selector",
                retryable: false
            );
        }

        if (
            await budget.WithinAsync(PageWorld.OwnerFrameAsync(target)).ConfigureAwait(false) is { } frame
            && PageWorld.UsesEngineWorld(frame.Page)
        )
        {
            // On Chromium the document handle would live in the page's main world; Playwright parses and runs the selector in the
            // engine's isolated world from the frame instead, whose document the target belongs to. A target whose document was
            // replaced is gone: querying the frame's new document would read it, which a probe must not do.
            if (!await budget.WithinAsync(PageWorld.IsFreshAsync(target)).ConfigureAwait(false))
            {
                return [];
            }

            var matches = await budget
                .WithinAsync(PageWorld.QueryHandlesAsync(frame.Locator(selector), frame))
                .ConfigureAwait(false);
            // The document can be replaced between the freshness check and the query: matches of the replacement document are not
            // the probe's to read.
            if (!await budget.WithinAsync(PageWorld.IsFreshAsync(target)).ConfigureAwait(false))
            {
                foreach (var match in matches)
                {
                    WebSupport.DisposeQuietly(match);
                }

                return [];
            }

            return matches;
        }

        var documentHandle = await budget
            .WithinAsync(target.EvaluateHandleAsync("() => document"))
            .ConfigureAwait(false);
        try
        {
            var root = documentHandle.AsElement();
            if (root is null)
            {
                return [];
            }

            return await budget.WithinAsync(root.QuerySelectorAllAsync(selector)).ConfigureAwait(false);
        }
        finally
        {
            WebSupport.DisposeQuietly(documentHandle);
        }
    }

    /// <summary>
    /// The selector a locator compiled to: Playwright keeps it in a private field of its locator (upstream reads the same
    /// <c>_selector</c> with <c>Reflect.get</c>). Null when a Playwright version holds it elsewhere.
    /// </summary>
    internal static string? CompiledSelector(ILocator locator) =>
        locator
            .GetType()
            .GetField("_selector", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            ?.GetValue(locator)
            is string { Length: > 0 } selector
            ? selector
            : null;

    private static async Task<IFrame?> OwnerFrameAsync(IElementHandle target, OperationBudget budget)
    {
        try
        {
            return await budget.WithinAsync(PageWorld.OwnerFrameAsync(target)).ConfigureAwait(false);
        }
        catch (Exception ex) when (WebErrors.IsPlaywright(ex))
        {
            return null;
        }
    }
}
