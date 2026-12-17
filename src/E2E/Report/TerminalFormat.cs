// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Reports;

/// <summary>
/// The terminal form of untrusted text and the failure line. .NET-only split: upstream's <c>report/format.ts</c> is one module the runner and the CLI both import, but
/// <c>Format</c> lives in <c>E2E.Cli</c> here, so the part the run needs (<c>bounded</c>, <c>failureLine</c>) sits in the core and <c>Format</c> forwards to it.
/// </summary>
internal static partial class TerminalFormat
{
    /// <summary>Every untrusted field is capped here before it reaches the terminal.</summary>
    private const int MaxFieldBytes = 8192;

    /// <summary>Vendor text is untrusted: escape sequences are stripped whole, and the other terminal control characters are dropped.</summary>
    public static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in EscapeSequence().Replace(text, string.Empty))
        {
            if (!char.IsControl(c) || c is '\n' or '\t')
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>Sanitized and bounded: the one form untrusted text takes on the terminal. Tabs become spaces, since a tab's width depends on the column it lands in.</summary>
    public static string Bounded(string text)
    {
        var clean = Clean(text);
        if (Encoding.UTF8.GetByteCount(clean) > MaxFieldBytes)
        {
            // Whole characters only, in one pass.
            int bytes = 0,
                end = 0;
            foreach (var rune in clean.EnumerateRunes())
            {
                if (bytes + rune.Utf8SequenceLength > MaxFieldBytes)
                {
                    break;
                }

                bytes += rune.Utf8SequenceLength;
                end += rune.Utf16SequenceLength;
            }

            clean = clean[..end];
        }

        return clean.Replace('\t', ' ');
    }

    /// <summary>
    /// A failure for stderr, <c>CODE: message</c>: how the CLI prints what stopped a command before its run, and how the run prints a run error when no reporter shows it.
    /// The message is redacted through <see cref="TextRules.RecordedText"/> before it is cleaned, so a key a terminal escape split is still found. Upstream's <c>failureLine</c> (<c>report/format.ts</c>).
    /// </summary>
    public static string FailureLine(string code, string message) =>
        Bounded(code) + ": " + Bounded(TextRules.RecordedText(message, Secrecy.RedactError)) + "\n";

    /// <summary>A CSI sequence, a terminated string sequence (OSC, DCS, SOS, PM, APC), or a two-character escape.</summary>
    [GeneratedRegex(@"\u001b(?:\[[0-?]*[ -/]*[@-~]|[\]PX^_][^\u0007\u001b]*(?:\u0007|\u001b\\)|[@-Z\\-_])")]
    private static partial Regex EscapeSequence();
}
