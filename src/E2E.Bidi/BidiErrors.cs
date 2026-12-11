// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using WebDriverBiDi;

namespace E2E.Bidi;

/// <summary>
/// The engine errors the BiDi surface raises, and the translation of a protocol failure into them. Port of upstream's
/// <c>packages/bidi/src/errors.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class BidiErrors
{
    private enum FailureKind
    {
        Gone,
        Closed,
        Other,
    }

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

    /// <summary>Whether a failure means the tab, or the whole browser, closed. Upstream's <c>closedTab</c>.</summary>
    public static bool ClosedTab(Exception cause) => KindOf(cause) == FailureKind.Closed;

    /// <summary>Whether a failure says the node, or its document, is no longer there. Upstream's <c>isGone</c>.</summary>
    public static bool IsGone(Exception cause) => KindOf(cause) == FailureKind.Gone;

    /// <summary>
    /// Whether a call into a frame failed because the frame navigated or went away: the browser's <c>no such frame</c>, or a call a
    /// navigation overtook. A session or connection failure is not one, even when its message names a target. Upstream's <c>frameGone</c>.
    /// </summary>
    public static bool FrameGone(Exception cause) =>
        cause is WebDriverBiDiErrorResponseException { ErrorCode: ErrorCode.NoSuchFrame } || IsGone(cause);

    /// <summary>
    /// Translates a failure into the engine error taxonomy. <paramref name="committed"/> says input may already have reached the app:
    /// then a timeout or a vanished node is <c>ACTION_MAY_HAVE_COMMITTED</c>, never something the harness retries. Upstream's <c>translate</c>.
    /// </summary>
    public static Exception Translate(Exception cause, string label, bool committed)
    {
        if (cause is ConfigurationException or TestException or InfrastructureException)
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

        var message = TextOf(cause);
        var kind = KindOf(cause);
        if (kind == FailureKind.Gone)
        {
            return committed
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label}: the page changed while the input was sent",
                    false,
                    cause
                )
                : Stale($"{label}: the node is no longer in the page", cause);
        }

        if (kind == FailureKind.Closed)
        {
            return committed
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label}: the tab closed while the input was sent",
                    false,
                    cause
                )
                : new EngineException(
                    EngineErrorCodes.InvalidState,
                    $"{label}: the tab closed ({FirstLine(message)})",
                    false,
                    cause
                );
        }

        return new EngineException(
            committed ? EngineErrorCodes.ActionMayHaveCommitted : EngineErrorCodes.EngineFailure,
            $"{label} failed: {FirstLine(message)}",
            false,
            cause
        );
    }

    /// <summary>
    /// A navigation failure with the browser's words for nothing listening said the way the runner's hint reads them. Upstream's <c>unreachable</c>.
    /// </summary>
    public static Exception Unreachable(Exception cause)
    {
        foreach (var (pattern, word) in UnreachableWords)
        {
            if (pattern.IsMatch(TextOf(cause)))
            {
                return new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"navigation failed: {word} ({FirstLine(TextOf(cause))})",
                    false,
                    cause
                );
            }
        }

        return cause;
    }

    /// <summary>
    /// The failure of work that outlived its call: the handle closed, or a newer clear of its state replaced its browser context.
    /// Upstream's <c>superseded</c>.
    /// </summary>
    public static EngineException Superseded() =>
        InvalidState("the browser context closed, or was replaced, while a fresh one opened");

    private static readonly (Regex Pattern, string Word)[] UnreachableWords =
    [
        (Timed("NS_ERROR_CONNECTION_REFUSED"), "ERR_CONNECTION_REFUSED"),
        (Timed("NS_ERROR_UNKNOWN_HOST"), "ERR_NAME_NOT_RESOLVED"),
        (Timed("NS_ERROR_NET_TIMEOUT"), "ERR_CONNECTION_TIMED_OUT"),
    ];

    private static Regex Timed(string pattern) => new(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>
    /// The texts of failures that mean the node, or the document it was in, is gone, read only where no protocol code says it: an
    /// <c>unknown error</c> and a failure of the engine's own page call. Upstream's <c>GONE</c>.
    /// </summary>
    [GeneratedRegex(
        "Node is detached|no longer in the document|Execution context was destroyed|Cannot find context with specified id|Inspected target navigated|Actor '.*' destroyed|was destroyed before|navigated away|DiscardedBrowsingContext|no such node|stale element|detached while handling|right-hand side of 'in' should be an object, got null",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex Gone();

    /// <summary>The texts of failures that mean the tab closed, read where <see cref="Gone"/> is. Upstream's <c>CLOSED</c>.</summary>
    [GeneratedRegex(
        "browser connection closed|no such frame|Browsing context .* not found|Target closed|No target with given id|Session with given id not found",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex Closed();

    /// <summary>
    /// Firefox's texts for a document whose actor a navigation tore down while the tab stays open. Firefox answers such a call with
    /// <c>no such frame</c>, the code it also gives for a closed tab, so for that code this text decides. Upstream's <c>DISCARDED</c>.
    /// </summary>
    [GeneratedRegex("DiscardedBrowsingContext|Actor '.*' destroyed", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Discarded();

    private static FailureKind KindOf(Exception cause)
    {
        if (cause is WebDriverBiDiConnectionException)
        {
            return FailureKind.Closed;
        }

        if (cause is EngineException engine)
        {
            return engine.Code == EngineErrorCodes.NodeStale ? FailureKind.Gone : FailureKind.Other;
        }

        // A protocol code says what happened. An `unknown error` says nothing, so its text decides. A code the library does not know is still a code, so it never falls to the text.
        if (
            cause is WebDriverBiDiErrorResponseException { ProtocolErrorType: { Length: > 0 } type } bidi
            && type != "unknown error"
        )
        {
            switch (bidi.ErrorCode)
            {
                case ErrorCode.NoSuchNode or ErrorCode.NoSuchHandle or ErrorCode.StaleElementReference:
                    return FailureKind.Gone;
                case ErrorCode.NoSuchFrame:
                    return Discarded().IsMatch(bidi.ProtocolErrorMessage) ? FailureKind.Gone : FailureKind.Closed;
                default:
                    return FailureKind.Other;
            }
        }

        var text = TextOf(cause);
        if (Gone().IsMatch(text))
        {
            return FailureKind.Gone;
        }

        return Closed().IsMatch(text) ? FailureKind.Closed : FailureKind.Other;
    }

    /// <summary>
    /// The text a failure says, the remote end's own words included: the library's command exception keeps them apart from its message.
    /// .NET-only; upstream's <c>BidiError</c> carries them in its message.
    /// </summary>
    private static string TextOf(Exception cause) =>
        cause is WebDriverBiDiErrorResponseException { ProtocolErrorMessage: { Length: > 0 } remote }
            ? $"{remote}"
            : cause.Message;

    private static string FirstLine(string message)
    {
        var end = message.IndexOf('\n', StringComparison.Ordinal);
        return end < 0 ? message : message[..end];
    }
}
