// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine.Cdp;

namespace E2E.Electron;

/// <summary>
/// The engine errors the Electron surface raises, and the translation of a protocol failure into them. Port of upstream's
/// <c>errors.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class ElectronErrors
{
    /// <summary>Upstream's <c>stale</c>, re-exported from the shared CDP errors.</summary>
    public static EngineException Stale(string message, Exception? cause = null) => Errors.Stale(message, cause);

    /// <summary>Upstream's <c>notActionable</c>, re-exported.</summary>
    public static EngineException NotActionable(string message) => Errors.NotActionable(message);

    /// <summary>Upstream's <c>invalidState</c>.</summary>
    public static EngineException InvalidState(string message) => new(EngineErrorCodes.InvalidState, message, false);

    /// <summary>Upstream's <c>unsupported</c>, re-exported.</summary>
    public static EngineException Unsupported(string message) => Errors.Unsupported(message);

    /// <summary>Upstream's <c>lostFocus</c>, re-exported.</summary>
    public static EngineException LostFocus() => Errors.LostFocus();

    /// <summary>Whether a failure means the node, or the document it was in, is gone. Upstream's <c>nodeGone</c>.</summary>
    public static bool NodeGone(Exception cause) =>
        Errors.GONE.IsMatch(cause.Message) || Errors.NAVIGATION_RACE.IsMatch(cause.Message);

    /// <summary>Whether a failure means the document's context went away, which its window closing and its navigating both do. Upstream's <c>tornDown</c>.</summary>
    public static bool TornDown(Exception cause) => Errors.NAVIGATION_RACE.IsMatch(cause.Message);

    /// <summary>Whether a failure means the window, or the whole app, closed. Upstream's <c>closedWindow</c>.</summary>
    public static bool ClosedWindow(Exception cause) => Errors.CLOSED.IsMatch(cause.Message);

    /// <summary>
    /// Translates a failure into the engine error taxonomy. <paramref name="committed"/> says input may already have reached the app: then a
    /// timeout or a vanished node is <c>ACTION_MAY_HAVE_COMMITTED</c>, never something the harness retries. Upstream's <c>translate</c>.
    /// </summary>
    public static Exception Translate(Exception cause, string label, bool committed)
    {
        if (cause is E2EException)
        {
            return E2E.Engine.Timing.TranslateCallFailure(cause, label, committed);
        }

        var message = cause.Message;
        var firstLine = FirstLine(message);
        if (ClosedWindow(cause))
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

        if (NodeGone(cause))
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

        return E2E.Engine.Timing.TranslateCallFailure(cause, label, committed);
    }

    private static string FirstLine(string message)
    {
        var end = message.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? message : message[..end];
    }
}
