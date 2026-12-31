// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// Upstream's <c>describe('the failOnAppError failure')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>): the message a test
/// <c>failOnAppError</c> fails with, read over the app logs of the test and the contexts it launched.
/// </summary>
public sealed class TheFailOnAppErrorFailureTests
{
    [Fact]
    public void Ignores_console_errors_and_traceOnly_notices_counts_every_uncaught_error_including_dropped_ones_and_quotes_the_first_bounded_lines()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, "logged, not thrown"));
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "engine notice", TraceOnly: true));
        Assert.Null(AppErrors.UncaughtAppErrorFailure([attempt.Steps.AppLogs]));

        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "x",
                Error: new ErrorParts("TypeError", "first line\nsecond line", "")
            )
        );
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "Uncaught (in promise) no name"));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "x",
                Error: new ErrorParts("RangeError", new string('y', 400), "")
            )
        );
        attempt.Report(
            new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "x", Error: new ErrorParts("Error", "fourth", ""))
        );
        var appError = AppErrors.UncaughtAppErrorFailure([attempt.Steps.AppLogs]);
        Assert.NotNull(appError);
        Assert.Equal("APP_ERROR", appError!.Code);
        Assert.Equal(
            $"the app threw 4 errors nothing caught, and failOnAppError is on: \"TypeError: first line\"; \"Uncaught (in promise) no name\"; \"RangeError: {new string('y', 228)}...\"; and 1 more. Read them with app.errors of the context that threw them, or set failOnAppError: false on a test that expects them",
            appError.Message
        );

        var many = AppLogsAttempt.Open();
        for (var index = 0; index < 501; index += 1)
        {
            many.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, $"error {index}"));
        }

        Assert.StartsWith(
            "the app threw 501 errors nothing caught, and failOnAppError is on: \"error 0\"; \"error 1\"; \"error 2\"; and 498 more.",
            AppErrors.UncaughtAppErrorFailure([many.Steps.AppLogs])?.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Reads_every_context_of_the_test_oldest_error_first()
    {
        var own = AppLogsAttempt.Open();
        var made = AppLogsAttempt.Open();
        made.Report(
            new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "made first"),
            DateTimeOffset.Parse("2026-01-01T00:00:01.000Z", System.Globalization.CultureInfo.InvariantCulture)
        );
        own.Report(
            new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "own second"),
            DateTimeOffset.Parse("2026-01-01T00:00:02.000Z", System.Globalization.CultureInfo.InvariantCulture)
        );
        Assert.StartsWith(
            "the app threw 2 errors nothing caught, and failOnAppError is on: \"made first\"; \"own second\".",
            AppErrors.UncaughtAppErrorFailure([own.Steps.AppLogs, made.Steps.AppLogs])?.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Quotes_a_failure_with_its_secrets_redacted_one_that_spans_the_name_and_message_too()
    {
        var attempt = AppLogsAttempt.Open(
            redact: AppLogsAttempt.Redactor(new HashSet<string>(StringComparer.Ordinal) { "hunter2", "Token: abc" })
        );
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "x",
                Error: new ErrorParts("Error", "hunter2 failed", "Error: hunter2 failed")
            )
        );
        attempt.Report(
            new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "x", Error: new ErrorParts("Token", "abc: def", ""))
        );

        Assert.StartsWith(
            "the app threw 2 errors nothing caught, and failOnAppError is on: \"Error: [secret] failed\"; \"[secret]: def\".",
            AppErrors.UncaughtAppErrorFailure([attempt.Steps.AppLogs])?.Message,
            StringComparison.Ordinal
        );
    }
}
