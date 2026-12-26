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

    /// <summary>True when the border quad of <paramref name="element"/>, an iframe element, is an axis-aligned rectangle drawn left to right and top to bottom. False when it has no box model.</summary>
    [SlopwatchSuppress("SW003", "A frame element or target that went away mid-read has nothing left to clean up")]
    public static async Task<bool> IsDrawnUprightAsync(IPage page, IElementHandle element, OperationBudget budget)
    {
        var owner = await budget.WithinAsync(PageWorld.OwnerFrameAsync(element)).ConfigureAwait(false);
        if (owner is null)
        {
            return false;
        }

        var token = Guid.NewGuid().ToString("N");
        var session = await OpenSessionAsync(page, owner).ConfigureAwait(false);
        try
        {
            await budget
                .WithinAsync(
                    element.EvaluateAsync(
                        "(el, args) => el.setAttribute(args.marker, args.token)",
                        new { marker = Marker, token }
                    )
                )
                .ConfigureAwait(false);
            try
            {
                var backendNodeId = await FindAsync(session, token, budget).ConfigureAwait(false);
                return backendNodeId is { } id && await QuadIsUprightAsync(session, id, budget).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    await element
                        .EvaluateAsync("(el, marker) => el.removeAttribute(marker)", Marker)
                        .ConfigureAwait(false);
                }
                catch (PlaywrightException)
                {
                    // The frame element went away with its document: no attribute left to remove.
                }
            }
        }
        finally
        {
            try
            {
                await session.DetachAsync().ConfigureAwait(false);
            }
            catch (PlaywrightException)
            {
                // The target closed under the session.
            }
        }
    }

    /// <summary>
    /// A CDP session on the target that holds <paramref name="owner"/>. A frame in the page's own process has no session of its own, so
    /// the nearest ancestor that has one answers for it, as Playwright's own sessions do.
    /// </summary>
    [SlopwatchSuppress("SW003", "A frame in the page's own process has no session, so the ancestor's is asked for")]
    private static async Task<ICDPSession> OpenSessionAsync(IPage page, IFrame owner)
    {
        for (var frame = owner; frame.ParentFrame is not null; frame = frame.ParentFrame)
        {
            try
            {
                return await page.Context.NewCDPSessionAsync(frame).ConfigureAwait(false);
            }
            catch (PlaywrightException ex)
                when (ex.Message.Contains("does not have a separate CDP session", StringComparison.Ordinal))
            {
                // Part of the parent frame's session: ask for that one.
            }
        }

        return await page.Context.NewCDPSessionAsync(page).ConfigureAwait(false);
    }

    private static async Task<long?> FindAsync(ICDPSession session, string token, OperationBudget budget)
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
            if (
                !node.TryGetProperty("attributes", out var attributes)
                || !node.TryGetProperty("backendNodeId", out var id)
            )
            {
                continue;
            }

            var pairs = attributes.EnumerateArray().Select(each => each.GetString()).ToList();
            for (var index = 0; index + 1 < pairs.Count; index += 2)
            {
                if (pairs[index] == Marker && pairs[index + 1] == token)
                {
                    return id.GetInt64();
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
