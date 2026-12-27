// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>viewport-measure.ts</c>, and its <c>measureCdpViewportIntersection</c> (<c>web/src/chromium/read.ts</c>). The port asks
/// the engine world first (<see cref="PageWorld"/>) and opens a world of its own over CDP only when no answer comes: an iframe sandboxed
/// without <c>allow-scripts</c> delivers no <c>IntersectionObserver</c> entry there.
/// </summary>
internal static class ViewportMeasure
{
    private const string WorldName = "e2e-viewport";

    /// <summary>Upstream's <c>measureViewportIntersection</c>: <see cref="PageScript.MeasureViewportIntersection"/>'s answer for <paramref name="element"/>.</summary>
    public static async Task<JsonElement> MeasureViewportIntersectionAsync(
        IPage page,
        IElementHandle element,
        OperationBudget budget
    )
    {
        if (page.Context.Browser?.BrowserType.Name != "chromium")
        {
            return await budget
                .WithinAsync(
                    PageWorld.ElementEvaluateAsync<JsonElement>(element, PageScript.MeasureViewportIntersection)
                )
                .ConfigureAwait(false);
        }

        // Upstream's budget for the first way of measuring: min(2 s, half of what is left).
        var half = budget.Left / 2;
        var first = budget.WithTimeout(half < TimeSpan.FromSeconds(2) ? half : TimeSpan.FromSeconds(2));
        try
        {
            return await first
                .WithinAsync(
                    PageWorld.ElementEvaluateAsync<JsonElement>(element, PageScript.MeasureViewportIntersection)
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout && !budget.Expired)
        {
            return await MeasureCdpViewportIntersectionAsync(page, element, budget).ConfigureAwait(false);
        }
    }

    /// <summary>Upstream's <c>measureCdpViewportIntersection</c>: the same measurement in an isolated world of the element's frame.</summary>
    private static async Task<JsonElement> MeasureCdpViewportIntersectionAsync(
        IPage page,
        IElementHandle element,
        OperationBudget budget
    )
    {
        var owner = await budget.WithinAsync(PageWorld.OwnerFrameAsync(element)).ConfigureAwait(false)
            ?? throw Detached();
        var (session, root) = await FrameUpright.OpenSessionWithinAsync(page, owner, budget).ConfigureAwait(false);
        try
        {
            var frameId = await FrameIdAsync(session, root, owner, budget).ConfigureAwait(false);
            var node = await FrameUpright.FindAsync(session, element, budget).ConfigureAwait(false) ?? throw Detached();
            var world = await SendAsync(
                    session,
                    "Page.createIsolatedWorld",
                    new() { ["frameId"] = frameId, ["worldName"] = WorldName },
                    budget
                )
                .ConfigureAwait(false);
            var resolved = await SendAsync(
                    session,
                    "DOM.resolveNode",
                    new()
                    {
                        ["backendNodeId"] = node.GetProperty("backendNodeId").GetInt64(),
                        ["executionContextId"] = world.GetProperty("executionContextId").GetInt32(),
                    },
                    budget
                )
                .ConfigureAwait(false);
            var answer = await SendAsync(
                    session,
                    "Runtime.callFunctionOn",
                    new()
                    {
                        ["functionDeclaration"] =
                            $"function () {{ return ({PageScript.MeasureViewportIntersection})(this); }}",
                        ["objectId"] = resolved.GetProperty("object").GetProperty("objectId").GetString()!,
                        ["awaitPromise"] = true,
                        ["returnByValue"] = true,
                    },
                    budget
                )
                .ConfigureAwait(false);
            if (answer.TryGetProperty("exceptionDetails", out var thrown))
            {
                throw new PlaywrightException(thrown.GetProperty("text").GetString()!);
            }

            return answer.GetProperty("result").GetProperty("value");
        }
        catch (PlaywrightException ex) when (ex.Message.Contains("No node with given id", StringComparison.Ordinal))
        {
            // The node was collected between finding it and resolving it.
            throw Detached();
        }
        finally
        {
            await FrameUpright.DetachQuietlyAsync(session).ConfigureAwait(false);
        }
    }

    // The CDP id of `owner`: its session's root frame, or what CDP says of the frame element that holds it.
    private static async Task<string> FrameIdAsync(
        ICDPSession session,
        IFrame root,
        IFrame owner,
        OperationBudget budget
    )
    {
        if (owner == root)
        {
            var tree = await SendAsync(session, "Page.getFrameTree", [], budget).ConfigureAwait(false);
            return tree.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString()!;
        }

        var fetching = owner.FrameElementAsync();
        IElementHandle holder;
        try
        {
            holder = await budget.WithinAsync(fetching).ConfigureAwait(false);
        }
        catch
        {
            WebSupport.DisposeWhenSettled(fetching);
            throw;
        }

        try
        {
            var node = await FrameUpright.FindAsync(session, holder, budget).ConfigureAwait(false) ?? throw Detached();
            return node.GetProperty("frameId").GetString()!;
        }
        finally
        {
            WebSupport.DisposeQuietly(holder);
        }
    }

    private static async Task<JsonElement> SendAsync(
        ICDPSession session,
        string method,
        Dictionary<string, object> parameters,
        OperationBudget budget
    ) =>
        await budget.WithinAsync(session.SendAsync(method, parameters)).ConfigureAwait(false)
        ?? throw new PlaywrightException($"{method} answered nothing");

    private static EngineException Detached() =>
        new(EngineErrorCodes.NodeStale, "node is detached; locate it again", retryable: true);
}
