// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// Upstream's <c>describe('app.logs and app.errors')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>): the console entries and uncaught errors an
/// engine reports, kept whole for the attempt apart from the trace's app log. Not ported: <c>refuses arguments to app.%s.snapshot() and watch()</c>,
/// since a C# method takes no argument it does not declare.
/// </summary>
public sealed partial class AppLogsAndAppErrorsTests
{
    [GeneratedRegex(@"^([\s\S]*)…\[cut: (\d+) more characters\]$")]
    private static partial Regex Marker();

    private static (string Kept, int Left)? CutParts(string field)
    {
        var match = Marker().Match(field);
        return match.Success ? (match.Groups[1].Value, int.Parse(match.Groups[2].Value)) : null;
    }

    private static void ExpectCutFrom(string field, string whole, int cap)
    {
        var parts = CutParts(field);
        Assert.True(field.Length <= cap);
        Assert.NotNull(parts);
        Assert.StartsWith(parts!.Value.Kept, whole, StringComparison.Ordinal);
        Assert.Equal(whole.Length - parts.Value.Kept.Length, parts.Value.Left);
        Assert.False(parts.Value.Kept.Length > 0 && char.IsHighSurrogate(parts.Value.Kept[^1]));
    }

    [Fact]
    public async Task Return_the_console_entries_and_errors_whole_in_the_order_they_arrived_leaving_network_and_system_lines_to_the_trace()
    {
        var attempt = AppLogsAttempt.Open();
        var longText = new string('x', 400) + " end";
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                longText,
                Location: new LogLocation("https://shop.test/app.js", 3, 7)
            )
        );
        attempt.Report(new AppLogEntry(AppLogSource.Network, AppLogLevel.Error, "GET /api 500"));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "TypeError: x is undefined",
                Error: new ErrorParts("TypeError", "x is undefined", "TypeError: x is undefined\n    at f (app.js:1:1)")
            )
        );
        attempt.Report(new AppLogEntry(AppLogSource.System, AppLogLevel.Warning, "low memory"));
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "Uncaught boom"));
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, "careful"));

        Assert.Equal(
            [
                new LogEntry(
                    AppLogsAttempt.At,
                    AppLogLevel.Info,
                    longText,
                    new LogLocation("https://shop.test/app.js", 3, 7)
                ),
                new LogEntry(AppLogsAttempt.At, AppLogLevel.Warning, "careful"),
            ],
            await attempt.App.Logs.SnapshotAsync()
        );
        Assert.Equal(
            [
                new AppError(
                    AppLogsAttempt.At,
                    "TypeError",
                    "x is undefined",
                    "TypeError: x is undefined\n    at f (app.js:1:1)"
                ),
                new AppError(AppLogsAttempt.At, "", "Uncaught boom", ""),
            ],
            await attempt.App.Errors.SnapshotAsync()
        );
    }

    [Fact]
    public async Task Cuts_each_text_field_to_65_536_characters_after_redacting_it_never_inside_a_character_saying_how_much_it_left_out()
    {
        const int cap = 65_536;
        var attempt = AppLogsAttempt.Open(redact: text => text.Replace("hunter2", "S", StringComparison.Ordinal));
        var url = "https://shop.test/" + new string('u', cap);
        var message = new string('m', cap + 5);
        // The emoji's first half sits just before where a 5-digit marker starts.
        var stack = new string('s', cap - 30) + "😀" + new string('t', 100);
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "hunter2" + new string('x', cap),
                Location: new LogLocation(url)
            )
        );
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, new string('x', cap)));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "Error",
                Error: new ErrorParts("Error", message, stack)
            )
        );

        var logs = await attempt.App.Logs.SnapshotAsync();
        var cut = logs[0];
        Assert.StartsWith("S", cut.Text, StringComparison.Ordinal);
        ExpectCutFrom(cut.Text, "S" + new string('x', cap), cap);
        ExpectCutFrom(cut.Location!.Url, url, cap);
        Assert.Equal(new string('x', cap), logs[1].Text);
        var error = (await attempt.App.Errors.SnapshotAsync())[0];
        Assert.Equal("Error", error.Name);
        ExpectCutFrom(error.Message, message, cap);
        ExpectCutFrom(error.Stack, stack, cap);
        Assert.Equal(new string('s', cap - 30), CutParts(error.Stack)!.Value.Kept);
    }

    [Fact]
    public async Task Returns_a_new_array_each_time_and_records_each_read_as_a_resource_step()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "one"));
        var first = await attempt.App.Logs.SnapshotAsync();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "two"));
        Assert.Equal(["one"], AppLogsAttempt.Texts(first));
        Assert.Equal(["one", "two"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
        await attempt.App.Errors.SnapshotAsync();
        Assert.Equal(
            [
                (StepKind.Resource, "app.logs.snapshot", "", StepStatus.Passed),
                (StepKind.Resource, "app.logs.snapshot", "", StepStatus.Passed),
                (StepKind.Resource, "app.errors.snapshot", "", StepStatus.Passed),
            ],
            attempt.Steps.All().Select(step => (step.Kind, step.Api, step.Label, step.Status))
        );
    }

    [Fact]
    public async Task Reads_nothing_before_the_app_opens_never_failing_for_it()
    {
        var attempt = AppLogsAttempt.Open();
        Assert.Empty(await attempt.App.Logs.SnapshotAsync());
        Assert.Empty(await attempt.App.Errors.SnapshotAsync());
        Assert.Empty(await attempt.App.Logs.Watch().SnapshotAsync());
        attempt.App.Logs.Subscribe(_ => { }).Dispose();
    }

    [Fact]
    public async Task Keeps_debug_entries_out_of_the_trace_and_trace_only_entries_out_of_app_logs_and_app_errors()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Debug, "tick"));
        attempt.Report(
            new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, "[engine] dialog dismissed", TraceOnly: true)
        );
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "engine notice", TraceOnly: true));
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "ready"));

        Assert.Equal(
            [(AppLogLevel.Debug, "tick"), (AppLogLevel.Info, "ready")],
            (await attempt.App.Logs.SnapshotAsync()).Select(entry => (entry.Level, entry.Text))
        );
        Assert.Empty(await attempt.App.Errors.SnapshotAsync());
        Assert.Equal(
            [
                (AppLogSource.Console, AppLogLevel.Warning, "[engine] dialog dismissed"),
                (AppLogSource.Error, AppLogLevel.Error, "engine notice"),
                (AppLogSource.Console, AppLogLevel.Info, "ready"),
            ],
            attempt.Steps.AppLog().Select(record => (record.Source, record.Level, record.Text))
        );
    }

    [Fact]
    public async Task Keeps_500_entries_in_each_of_its_three_buffers_dropping_the_oldest_so_chatter_never_pushes_out_an_error()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "first error"));
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, "first console error"));
        for (var index = 0; index < 600; index++)
        {
            attempt.Report(
                new AppLogEntry(
                    AppLogSource.Console,
                    index % 2 == 0 ? AppLogLevel.Info : AppLogLevel.Debug,
                    $"chatter {index}"
                )
            );
        }

        for (var index = 0; index < 499; index++)
        {
            attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, $"warning {index}"));
        }

        for (var index = 0; index < 499; index++)
        {
            attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, $"error {index}"));
        }

        var logs = await attempt.App.Logs.SnapshotAsync();
        var errors = await attempt.App.Errors.SnapshotAsync();
        var chatter = Enumerable.Range(0, 500).Select(index => $"chatter {index + 100}").ToArray();
        Assert.Equal(
            chatter,
            logs.Where(entry => entry.Level is AppLogLevel.Info or AppLogLevel.Debug).Select(entry => entry.Text)
        );
        Assert.Equal(500, logs.Count(entry => entry.Level is AppLogLevel.Error or AppLogLevel.Warning));
        Assert.Equal("first console error", logs.First(entry => entry.Level == AppLogLevel.Error).Text);
        Assert.Equal(500, errors.Count);
        Assert.Equal("first error", errors[0].Message);
        // Both console buffers read back as one list, oldest first.
        Assert.Equal(
            ["first console error", .. chatter, .. Enumerable.Range(0, 499).Select(index => $"warning {index}")],
            AppLogsAttempt.Texts(logs)
        );

        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, "one more"));
        var after = (await attempt.App.Logs.SnapshotAsync())
            .Where(entry => entry.Level is AppLogLevel.Error or AppLogLevel.Warning)
            .ToArray();
        Assert.Equal(500, after.Length);
        Assert.Equal("warning 0", after[0].Text);
        Assert.Equal("one more", after[^1].Text);
    }
}
