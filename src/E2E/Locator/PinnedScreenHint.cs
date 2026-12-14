// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E;

/// <summary>
/// The hint for a locator or an assertion that found nothing on a context's own <c>screen</c>: that screen stays on the first one, and a test written for a
/// <c>screen</c> that followed the active tab looks for its element on the wrong one once the app opens another. Upstream's <c>pinned-hint.ts</c>
/// (<c>pinnedScreenHint</c>).
/// </summary>
internal static partial class PinnedScreenHint
{
    /// <summary>A title longer than this is left out of the hint's <c>screens({ title })</c>: the matcher would not fit a line (upstream's <c>MAX_QUOTED_TITLE</c>).</summary>
    private const int MaxQuotedTitle = 80;

    /// <summary>JSON as <c>JSON.stringify</c> writes it: a quote, a backslash, and a control character escaped, anything else as it is.</summary>
    private static readonly JsonSerializerOptions Literal = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [GeneratedRegex(@"['\\\n\r]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NeedsJson();

    /// <summary>
    /// What to add to an error that found nothing on <paramref name="screen"/>, or nothing to add: only for the pinned first screen of an engine that
    /// addresses screens, and only when its listing says another screen is the active one. One listing, on the failure path; a listing that fails adds
    /// nothing, so the error it would explain is still the one thrown. Upstream's <c>pinnedScreenHint</c>.
    /// </summary>
    internal static async Task<string> OfAsync(
        ISessionWindows? windows,
        string? screen,
        Func<OperationContext> operation,
        CancellationToken cancellationToken
    )
    {
        if (screen != OperationContext.FirstScreen || windows is not { Addressable: true })
        {
            return "";
        }

        string title;
        try
        {
            var listed = await windows
                .ListAsync(OperationContext.DiagnosticCall(operation() with { Signal = cancellationToken }))
                .ConfigureAwait(false);
            var active = listed.FirstOrDefault(each => each.Active);
            if (active is null || active.First)
            {
                return "";
            }

            title = active.Title;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return "";
        }

        if (title == "" || title.Length > MaxQuotedTitle)
        {
            return "screen stays on the first screen, and another is active: take it with context.waitForScreen() or context.screens()";
        }

        // A title with a quote or a backslash in it is written as JSON, which is the same string in a test file.
        var quoted = JsonSerializer.Serialize(title, Literal);
        var literal = NeedsJson().IsMatch(title) ? quoted : $"'{title}'";
        return $"screen stays on the first screen, and {quoted} is active: take it with context.waitForScreen() or context.screens({{ title: {literal} }})";
    }
}
