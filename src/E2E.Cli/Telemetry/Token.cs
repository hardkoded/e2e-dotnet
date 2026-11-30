// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Cli;

/// <summary>
/// The one rule for a name that leaves the machine as it is (upstream's <c>telemetry/token.ts</c>). An engine name, a platform, a public
/// model id, or a fleet name is a short token of letters, digits, dots, dashes, and underscores; a path, a URL, a hostname, or a sentence
/// is not, and folds to <c>other</c>. A runner error code is the upper-case form of the same rule and folds to <c>OTHER</c>.
/// </summary>
internal static partial class Token
{
    /// <summary>The name as it is when it is a plain token, <c>other</c> otherwise (upstream's <c>plainToken</c>).</summary>
    public static string PlainToken(string value) => PlainTokenPattern().IsMatch(value) ? value : "other";

    /// <summary>A runner error code as it is, <c>OTHER</c> for a code shaped like a project's own (upstream's <c>errorCodeToken</c>).</summary>
    public static string ErrorCodeToken(string code) => ErrorCodePattern().IsMatch(code) ? code : "OTHER";

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z", RegexOptions.None, 1000)]
    private static partial Regex PlainTokenPattern();

    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]{2,63}\z", RegexOptions.None, 1000)]
    private static partial Regex ErrorCodePattern();
}
