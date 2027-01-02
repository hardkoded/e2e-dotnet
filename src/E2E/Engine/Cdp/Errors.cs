// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Engine.Cdp;

/// <summary>Port of upstream's <c>cdp/errors.ts</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class Errors
{
    /// <summary>A stale node, as an <see cref="EngineException"/> that may be retried.</summary>
    public static EngineException Stale(string message, Exception? cause = null) =>
        new(EngineErrorCodes.NodeStale, message, retryable: true, cause);

    /// <summary>A node that cannot take the action.</summary>
    public static EngineException NotActionable(string message) =>
        new(EngineErrorCodes.NotActionable, message, retryable: false);

    /// <summary>A node whose geometry the capability cannot give.</summary>
    public static EngineException Unsupported(string message) =>
        new(EngineErrorCodes.UnsupportedCapability, message, retryable: false);

    /// <summary>The element did not keep keyboard focus, so the input would reach another element.</summary>
    public static EngineException LostFocus() =>
        NotActionable(
            "the element did not keep keyboard focus (the app moved it), so the input would reach another element"
        );

    /// <summary>Upstream's <c>GONE</c>.</summary>
    public static readonly Regex GONE = new(
        "No node found|Could not find node|Node is detached|no longer in the document|No node with given id|Cannot find object with id|Could not find object with given id|Node is not an element|does not belong to the document|frame was detached|Node with given id does not belong",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>Upstream's <c>NAVIGATION_RACE</c>.</summary>
    public static readonly Regex NAVIGATION_RACE = new(
        "Execution context was destroyed|Cannot find context with specified id|Inspected target navigated or closed|Cannot find default execution context|Frame with the given id was not found|No frame for given id found|frame was detached|uniqueContextId not found",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    /// <summary>Upstream's <c>CLOSED</c>.</summary>
    public static readonly Regex CLOSED = new(
        "session detached|connection closed|Target closed|No target with given id|Session with given id not found|No session with given id",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );
}
