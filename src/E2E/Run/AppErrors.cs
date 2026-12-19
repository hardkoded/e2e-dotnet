// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// <c>failOnAppError</c>: a test that passed otherwise fails with <c>APP_ERROR</c> when the app threw an error nothing caught, in its own context
/// or a client it launched. A session that reports no errors cannot tell, so a test that asks for it there fails with
/// <c>UNSUPPORTED_CAPABILITY</c> instead (upstream's <c>run/app-errors.ts</c>).
/// </summary>
internal static class AppErrors
{
    /// <summary>UTF-8 bytes of one quoted error, its first line only (upstream's <c>QUOTED_APP_ERROR_BYTES</c>).</summary>
    private const int QuotedAppErrorBytes = 240;

    /// <summary>Whether <paramref name="options"/> fails on the app's uncaught errors: the test's own <c>failOnAppError</c>, else its target's.</summary>
    public static bool FailsOnAppError(ResolvedTestOptions options, bool targetFailOnAppError) =>
        options.FailOnAppError ?? targetFailOnAppError;

    /// <summary>
    /// Refuses an attempt that fails on the app's uncaught errors when its session reports none: such a test would pass whatever the app threw.
    /// The message names the test when its own or its group's option turned it on, else the config, since only the layer that turned it on can
    /// turn it off (upstream's <c>requireAppErrors</c>).
    /// </summary>
    public static void RequireAppErrors(
        string targetName,
        string engineName,
        bool failsOnAppError,
        bool turnedOnByTest,
        string? testTitle,
        string? testFile,
        bool reportsErrors
    )
    {
        if (!failsOnAppError || reportsErrors)
        {
            return;
        }

        var where =
            $"target \"{targetName}\" (engine {engineName}) reports no uncaught app errors: the handle it opened declares no errors";
        throw new ConfigurationException(
            "UNSUPPORTED_CAPABILITY",
            turnedOnByTest
                ? $"{where}, and test \"{testTitle}\" in {testFile} turns failOnAppError on in its own or its group's options; turn it off there, or keep the test off this target with its targets or platforms option"
                : $"{where}, and failOnAppError is on for it in the config; set failOnAppError on the targets whose engine reports errors instead, or failOnAppError: false on this one"
        );
    }

    /// <summary>
    /// The refusal of a context a test makes, when the context's session reports no errors and the test fails on the app's uncaught errors
    /// (upstream's <c>launch() opened context ...</c> refusal in <c>run/test-launch.ts</c>). The port's context is <see cref="Context.CreateAsync"/>.
    /// </summary>
    public static ConfigurationException ContextReportsNoErrors(string name, string targetName, string engineName) =>
        new(
            "UNSUPPORTED_CAPABILITY",
            $"context.create() opened context \"{name}\" on target \"{targetName}\" (engine {engineName}), which reports no uncaught app errors: the handle it opened declares no errors, and failOnAppError is on for the test; turn it off for the test, or create the context on a target whose engine reports errors"
        );

    /// <summary>
    /// The failure of a test <c>failOnAppError</c> fails: how many errors nothing caught arrived in <paramref name="stores"/> (the test's, and
    /// those of the clients it launched), with the first few quoted, one line each. Null when none did (upstream's
    /// <c>uncaughtAppErrorFailure</c>).
    /// </summary>
    public static TestException? UncaughtAppErrorFailure(IReadOnlyList<AppLogStore> stores)
    {
        var kept = stores.Select(store => store.UncaughtErrors()).ToList();
        var count = kept.Sum(each => each.Count);
        if (count == 0)
        {
            return null;
        }

        var quoted = kept.SelectMany(each => each.First)
            .OrderBy(error => error.At)
            .Take(AppLogStore.FirstUncaught)
            .Select(QuoteAppError)
            .ToList();
        var more = count - quoted.Count;
        return new TestException(
            "APP_ERROR",
            $"the app threw {(count == 1 ? "an error" : $"{count} errors")} nothing caught, and failOnAppError is on: {string.Join("; ", quoted)}{(more > 0 ? $"; and {more} more" : "")}. Read them with app.errors of the context that threw them, or set failOnAppError: false on a test that expects them"
        );
    }

    /// <summary>The first line of <paramref name="error"/> as it prints, <c>name: message</c>, bounded and quoted.</summary>
    private static string QuoteAppError(AppError error)
    {
        var header =
            error.Name.Length == 0 || error.Message.Length == 0
                ? error.Name + error.Message
                : $"{error.Name}: {error.Message}";
        var line = header.Split('\n', 2)[0];
        var bounded = TextRules.TruncateUtf8(line, QuotedAppErrorBytes);
        return JsonQuote.Of(bounded == line ? line : $"{bounded}...");
    }
}
