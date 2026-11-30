// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>
/// What kind of failure hides behind a code that only says where it surfaced (upstream's <c>telemetry/failure-kind.ts</c>).
/// <c>ENGINE_FAILURE</c> is anything the engine could not name, <c>MODEL_PROVIDER_FAILED</c> anything the provider refused, <c>ERROR</c> a
/// plain throw. For those the message is matched against a closed list of kinds, and the kind's name is all that leaves the machine.
/// </summary>
internal static partial class FailureKind
{
    private static readonly HashSet<string> KindedCodes = new(StringComparer.Ordinal)
    {
        "ENGINE_FAILURE",
        "MODEL_PROVIDER_FAILED",
        "ERROR",
    };

    // First match wins, so the order is the rule: an exact status before its family (503 is overloaded, not server; 429 is rate-limit, not
    // bad-request), the protocol word before the surface it happened on (timeout and network before device and browser), and the surface
    // before what was missing on it (browser before not-found).
    private static readonly (string Kind, Regex Pattern)[] Kinds =
    [
        ("auth", Word(@"401|403|unauthori[sz]ed|forbidden|api key|credentials?|authentication")),
        ("rate-limit", Word(@"429|rate.?limits?|quota|too many requests")),
        ("overloaded", Word(@"529|503|overloaded|capacity|service unavailable")),
        ("timeout", Word(@"timed?\s?out|timeouts?|ETIMEDOUT")),
        ("network", Word(@"ECONNREFUSED|ECONNRESET|ENOTFOUND|EAI_AGAIN|EPIPE|fetch failed|socket hang up|network")),
        ("server", Word(@"5\d\d|internal server error|bad gateway")),
        ("bad-request", Word(@"400|422|bad request|invalid request|unprocessable")),
        ("device", Word(@"simulator|emulator|simctl|xcrun|xcodebuild|adb|idb|devices?")),
        ("daemon", Word(@"daemon")),
        ("browser", Word(@"browser|chromium|chrome|webkit|firefox|cdp|page crashed|target closed")),
        ("permission", Word(@"EACCES|EPERM|permission denied|not permitted")),
        ("not-found", Word(@"ENOENT|no such file|not found")),
        ("memory", Word(@"out of memory|heap|ENOMEM")),
    ];

    /// <summary><c>CODE:kind</c> for an error whose code only says where it surfaced; nothing for every other code (upstream's <c>failureKind</c>).</summary>
    public static IReadOnlyList<string> Of(Reports.ReportError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (!KindedCodes.Contains(error.Code))
        {
            return [];
        }

        var kind = Kinds.FirstOrDefault(entry => entry.Pattern.IsMatch(error.Message)).Kind ?? "other";
        return [error.Code + ":" + kind];
    }

    private static Regex Word(string alternatives) =>
        new(
            @"\b(?:" + alternatives + @")\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1)
        );
}
