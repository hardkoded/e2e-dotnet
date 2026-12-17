// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// Browser and network failure codes that mean nothing answered at the navigation target (upstream's <c>unreachable.ts</c> of <c>@e2e-dev/dom</c>). Browser
/// engines classify these as <c>APP_UNREACHABLE</c>, so the runner attaches its <c>app.url</c> / <c>app.command</c> hint without parsing browser text.
/// </summary>
internal static partial class Unreachable
{
    /// <summary>Upstream's <c>unreachableReason</c>: the matched network error code when <paramref name="cause"/> reports an unreachable server, else null.</summary>
    public static string? Reason(Exception? cause) => cause is null ? null : Reason(cause.Message);

    /// <summary><see cref="Reason(Exception?)"/> over the text a failure says.</summary>
    public static string? Reason(string? text)
    {
        var match = string.IsNullOrEmpty(text) ? Match.Empty : UnreachablePattern().Match(text);
        return match.Success ? match.Value : null;
    }

    /// <summary>Upstream's <c>UNREACHABLE_PATTERN</c>.</summary>
    [GeneratedRegex(
        "ERR_CONNECTION_REFUSED|ECONNREFUSED|ERR_NAME_NOT_RESOLVED|ENOTFOUND|ERR_ADDRESS_UNREACHABLE|EHOSTUNREACH|ERR_CONNECTION_TIMED_OUT|ETIMEDOUT|NS_ERROR_CONNECTION_REFUSED|NS_ERROR_UNKNOWN_HOST|NS_ERROR_NET_TIMEOUT|NS_ERROR_NET_RESET|NS_ERROR_HOST_IS_UNREACHABLE|Could not connect to the server|A server with the specified hostname could not be found",
        RegexOptions.CultureInvariant,
        2000
    )]
    private static partial Regex UnreachablePattern();
}
