// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>
/// The engine errors the Electron surface raises, and the translation of a protocol failure into them. Port of upstream's
/// <c>errors.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class ElectronErrors
{
    /// <summary>Upstream's <c>stale</c>.</summary>
    public static EngineException Stale(string message, Exception? cause = null) =>
        new(EngineErrorCodes.NodeStale, message, true, cause);

    /// <summary>Upstream's <c>notActionable</c>.</summary>
    public static EngineException NotActionable(string message) => new(EngineErrorCodes.NotActionable, message, false);

    /// <summary>Upstream's <c>invalidState</c>.</summary>
    public static EngineException InvalidState(string message) => new(EngineErrorCodes.InvalidState, message, false);

    /// <summary>Upstream's <c>unsupported</c>.</summary>
    public static EngineException Unsupported(string message) =>
        new(EngineErrorCodes.UnsupportedCapability, message, false);

    /// <summary>Upstream's <c>lostFocus</c>.</summary>
    public static EngineException LostFocus() =>
        NotActionable(
            "the element did not keep keyboard focus (the app moved it), so the input would reach another element"
        );

    /// <summary>Protocol failures that mean the node, or the document it was in, is gone. Upstream's <c>GONE</c>.</summary>
    [GeneratedRegex(
        "No node found|Could not find node|Node is detached|No node with given id|Cannot find context with specified id|Execution context was destroyed|Cannot find object with id|Node is not an element|does not belong to the document|frame was detached",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    public static partial Regex Gone();

    /// <summary>Failures that mean the window, or the whole app, closed. Upstream's <c>CLOSED</c>.</summary>
    [GeneratedRegex(
        "session detached|connection closed|Target closed|No target with given id|Session with given id not found|No session with given id",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex Closed();

    /// <summary>Whether a failure means the window, or the whole app, closed. Upstream's <c>closedWindow</c>.</summary>
    public static bool ClosedWindow(Exception cause) => Closed().IsMatch(cause.Message);

    /// <summary>
    /// Translates a failure into the engine error taxonomy. <paramref name="committed"/> says input may already have reached the app: then a
    /// timeout or a vanished node is <c>ACTION_MAY_HAVE_COMMITTED</c>, never something the harness retries. Upstream's <c>translate</c>.
    /// </summary>
    public static Exception Translate(Exception cause, string label, bool committed)
    {
        // A refusal by policy (a screenshot it cannot mask), or of the test's own input is the harness's to report as it is.
        // .NET-only: the port has no InfrastructureException, so every other E2E error stands for upstream's three.
        if (cause is E2EException and not EngineException)
        {
            return cause;
        }

        if (cause is EngineException engine)
        {
            if (
                committed
                && (engine.Code is EngineErrorCodes.OperationTimeout or EngineErrorCodes.Cancelled || engine.Retryable)
            )
            {
                return new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label}: {engine.Message}; its input may have reached the app",
                    false,
                    engine
                );
            }

            return engine;
        }

        var message = cause.Message;
        var firstLine = FirstLine(message);
        if (Closed().IsMatch(message))
        {
            // A window that closes because of the input (a "Close" or "Sign out" button) is a committed action, as a node that goes away is.
            return committed
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label}: the window closed while the input was sent",
                    false,
                    cause
                )
                : new EngineException(
                    EngineErrorCodes.InvalidState,
                    $"{label}: the window closed ({firstLine})",
                    false,
                    cause
                );
        }

        if (Gone().IsMatch(message))
        {
            return committed
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label}: the node went away while the input was sent",
                    false,
                    cause
                )
                : Stale($"{label}: the node is no longer in the window", cause);
        }

        return new EngineException(
            committed ? EngineErrorCodes.ActionMayHaveCommitted : EngineErrorCodes.EngineFailure,
            $"{label} failed: {firstLine}",
            false,
            cause
        );
    }

    private static string FirstLine(string message)
    {
        var end = message.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? message : message[..end];
    }
}
