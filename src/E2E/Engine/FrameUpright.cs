// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Whether Chromium draws an iframe upright and unmirrored, whatever transform did it: a point of its document then maps to the page by
/// a scale and a shift, as it does under a plain move or scale. Upstream's <c>isDrawnUpright</c> (<c>web/src/chromium/page.ts</c>) asks
/// <c>DOM.getBoxModel</c> for the frame element's border quad; Playwright gives the port no handle to a node of that session, so the
/// element is found by an attribute set on it for the length of the read.
/// </summary>
internal static class FrameUpright
{
    private const string Marker = "data-e2e-upright-probe";

    // How long a cleanup waits for a page that may no longer answer.
    private static readonly TimeSpan CleanupBound = TimeSpan.FromSeconds(1);

    /// <summary>True when the border quad of <paramref name="element"/>, an iframe element, is an axis-aligned rectangle drawn left to right and top to bottom. False when it has no box model.</summary>
    [SlopwatchSuppress("SW003", "A frame element or target that went away mid-read has nothing left to clean up")]
    public static async Task<bool> IsDrawnUprightAsync(IPage page, IElementHandle element, OperationBudget budget)
    {
        var owner = await budget.WithinAsync(PageWorld.OwnerFrameAsync(element)).ConfigureAwait(false);
        if (owner is null)
        {
            return false;
        }

        var (session, _) = await OpenSessionWithinAsync(page, owner, budget).ConfigureAwait(false);
        try
        {
            var node = await FindAsync(session, element, budget).ConfigureAwait(false);
            return node is { } found
                && await QuadIsUprightAsync(session, found.GetProperty("backendNodeId").GetInt64(), budget)
                    .ConfigureAwait(false);
        }
        finally
        {
            await DetachQuietlyAsync(session).ConfigureAwait(false);
        }
    }

    [SlopwatchSuppress("SW003", "A target that closed under the session has nothing left to detach")]
    internal static async Task DetachQuietlyAsync(ICDPSession session)
    {
        try
        {
            await session.DetachAsync().WaitAsync(CleanupBound).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            // The target closed under the session, or no longer answers.
        }
    }

    /// <summary><see cref="OpenSessionAsync"/> within <paramref name="budget"/>; a session that opens after it is detached.</summary>
    internal static async Task<(ICDPSession Session, IFrame Root)> OpenSessionWithinAsync(
        IPage page,
        IFrame owner,
        OperationBudget budget
    )
    {
        var opening = OpenSessionAsync(page, owner);
        try
        {
            return await budget.WithinAsync(opening).ConfigureAwait(false);
        }
        catch
        {
            _ = opening.ContinueWith(
                static settled => DetachQuietlyAsync(settled.Result.Session),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default
            );
            throw;
        }
    }

    /// <summary>
    /// A CDP session on the target that holds <paramref name="owner"/>. A frame in the page's own process has no session of its own, so
    /// the nearest ancestor that has one answers for it, as Playwright's own sessions do. <c>Root</c> is the frame whose target it is.
    /// </summary>
    [SlopwatchSuppress("SW003", "A frame in the page's own process has no session, so the ancestor's is asked for")]
    private static async Task<(ICDPSession Session, IFrame Root)> OpenSessionAsync(IPage page, IFrame owner)
    {
        var frame = owner;
        for (; frame.ParentFrame is not null; frame = frame.ParentFrame)
        {
            try
            {
                return (await page.Context.NewCDPSessionAsync(frame).ConfigureAwait(false), frame);
            }
            catch (PlaywrightException ex)
                when (ex.Message.Contains("does not have a separate CDP session", StringComparison.Ordinal))
            {
                // Part of the parent frame's session: ask for that one.
            }
        }

        return (await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false), frame);
    }

    /// <summary>The CDP node of <paramref name="element"/> in <paramref name="session"/>'s target, or null when the document no longer holds it.</summary>
    [SlopwatchSuppress("SW003", "An element that went away with its document has no attribute left to remove")]
    internal static async Task<JsonElement?> FindAsync(
        ICDPSession session,
        IElementHandle element,
        OperationBudget budget
    )
    {
        // Its own name per read, so a concurrent read of the same element does not take the marker away.
        var marker = $"{Marker}-{Guid.NewGuid():N}";
        try
        {
            await budget
                .WithinAsync(
                    PageWorld.ElementEvaluateAsync<object?>(
                        element,
                        "(el, marker) => el.setAttribute(marker, '')",
                        marker
                    )
                )
                .ConfigureAwait(false);
            return await FindMarkedAsync(session, marker, budget).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                await PageWorld
                    .ElementEvaluateAsync<object?>(element, "(el, marker) => el.removeAttribute(marker)", marker)
                    .WaitAsync(CleanupBound)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or EngineException)
            {
                // The element went away with its document, or the page no longer answers.
            }
        }
    }

    private static async Task<JsonElement?> FindMarkedAsync(ICDPSession session, string marker, OperationBudget budget)
    {
        await budget.WithinAsync(session.SendAsync("DOM.enable")).ConfigureAwait(false);
        var flat = await budget
            .WithinAsync(
                session.SendAsync(
                    "DOM.getFlattenedDocument",
                    new Dictionary<string, object> { ["depth"] = -1, ["pierce"] = true }
                )
            )
            .ConfigureAwait(false);
        if (flat is not { } document || !document.TryGetProperty("nodes", out var nodes))
        {
            return null;
        }

        foreach (var node in nodes.EnumerateArray())
        {
            if (!node.TryGetProperty("attributes", out var attributes))
            {
                continue;
            }

            var pairs = attributes.EnumerateArray().Select(each => each.GetString()).ToList();
            for (var index = 0; index + 1 < pairs.Count; index += 2)
            {
                if (pairs[index] == marker)
                {
                    return node.Clone();
                }
            }
        }

        return null;
    }

    private static async Task<bool> QuadIsUprightAsync(ICDPSession session, long backendNodeId, OperationBudget budget)
    {
        JsonElement? answer;
        try
        {
            answer = await budget
                .WithinAsync(
                    session.SendAsync(
                        "DOM.getBoxModel",
                        new Dictionary<string, object> { ["backendNodeId"] = backendNodeId }
                    )
                )
                .ConfigureAwait(false);
        }
        catch (PlaywrightException ex)
            when (ex.Message.Contains("Could not compute box model", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (
            answer is not { } model
            || !model.TryGetProperty("model", out var inner)
            || !inner.TryGetProperty("border", out var border)
        )
        {
            return false;
        }

        var quad = border.EnumerateArray().Select(each => each.GetDouble()).ToArray();
        return quad.Length >= 8 && Upright(quad);
    }

    /// <summary>The corners (x1, y1 … x4, y4) of a quad that is a rectangle with its edges along the axes, left to right and top to bottom (upstream's test in <c>isDrawnUpright</c>).</summary>
    internal static bool Upright(IReadOnlyList<double> quad)
    {
        double x1 = quad[0],
            y1 = quad[1],
            x2 = quad[2],
            y2 = quad[3],
            x3 = quad[4],
            y3 = quad[5],
            x4 = quad[6],
            y4 = quad[7];
        static bool Near(double value) => Math.Abs(value) < 0.01;
        return Near(y2 - y1)
            && Near(x4 - x1)
            && Near(x3 - x2 - x4 + x1)
            && Near(y3 - y2 - y4 + y1)
            && x2 > x1
            && y4 > y1;
    }
}
