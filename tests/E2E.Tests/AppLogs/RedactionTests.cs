// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>describe('redaction')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>).</summary>
public sealed class RedactionTests
{
    public static TheoryData<string, string[], string[]> Cases =>
        new()
        {
            { "learned after it arrived", [], ["hunter2"] },
            {
                "known when it arrived, and taken back since, as a session beside the attempt does when it closes",
                ["hunter2"],
                []
            },
        };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Redacts_every_text_field_of_an_entry_and_an_error_with_a_secret_when(
        string when,
        string[] before,
        string[] after
    )
    {
        Assert.NotEmpty(when);
        var known = new HashSet<string>(before);
        var attempt = AppLogsAttempt.Open(redact: AppLogsAttempt.Redactor(known));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "token hunter2",
                Location: new LogLocation("https://shop.test/?t=hunter2", 1)
            )
        );
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "x",
                Error: new ErrorParts("hunter2Error", "bad hunter2", "at hunter2 (app.js)")
            )
        );

        known.Clear();
        known.UnionWith(after);
        Assert.Equal(
            [
                new LogEntry(
                    AppLogsAttempt.At,
                    AppLogLevel.Info,
                    "token [secret]",
                    new LogLocation("https://shop.test/?t=[secret]", 1)
                ),
            ],
            await attempt.App.Logs.SnapshotAsync()
        );
        Assert.Equal(
            [new AppError(AppLogsAttempt.At, "[secret]Error", "bad [secret]", "at [secret] (app.js)")],
            await attempt.App.Errors.SnapshotAsync()
        );
        var replayed = new List<string>();
        using var logs = attempt.App.Logs.Subscribe(entry => replayed.Add(entry.Text));
        using var errors = attempt.App.Errors.Subscribe(error => replayed.Add($"{error.Name} {error.Message}"));
        await attempt.Steps.AppLogs.SettleAsync();
        Assert.Equal(["token [secret]", "[secret]Error bad [secret]"], replayed);
        Assert.Equal(
            ["token [secret] (at https://shop.test/?t=[secret]:1)", "x"],
            attempt.Steps.AppLog().Select(record => record.Text)
        );
    }

    [Fact]
    public async Task Redacts_a_secret_learned_mid_attempt_in_the_traces_app_log_before_cutting_it()
    {
        var known = new HashSet<string>();
        var attempt = AppLogsAttempt.Open(redact: AppLogsAttempt.Redactor(known));
        attempt.Report(
            new AppLogEntry(AppLogSource.Console, AppLogLevel.Error, new string('x', 295) + "hunter2 and more")
        );
        attempt.Report(new AppLogEntry(AppLogSource.Network, AppLogLevel.Warning, "GET /?t=hunter2 401"));

        known.Add("hunter2");
        Assert.Equal(
            [new string('x', 295) + "[sec…", "GET /?t=[secret] 401"],
            attempt.Steps.AppLog().Select(record => record.Text)
        );
        Assert.Equal(
            [new string('x', 295) + "[secret] and more"],
            AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync())
        );
    }

    [Fact]
    public async Task Keeps_a_secret_that_spans_an_errors_name_and_message_redacted_whether_known_when_it_arrived_or_learned_later()
    {
        var known = new HashSet<string> { "Error: hunt" };
        var attempt = AppLogsAttempt.Open(redact: AppLogsAttempt.Redactor(known));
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

        // Learned after the second error arrived: it spans the name, the `: `, and the message.
        known.Add("Token: abc");
        var errors = await attempt.App.Errors.SnapshotAsync();
        Assert.Equal(
            ("", "[secret]er2 failed", "[secret]er2 failed"),
            (errors[0].Name, errors[0].Message, errors[0].Stack)
        );
        Assert.Equal(("", "[secret]: def", ""), (errors[1].Name, errors[1].Message, errors[1].Stack));
    }

    [Fact]
    public async Task Redacts_an_entry_it_delivers_live_with_what_the_attempt_knows_by_then()
    {
        var known = new HashSet<string>();
        var attempt = AppLogsAttempt.Open(redact: AppLogsAttempt.Redactor(known));
        var delivered = new List<string>();
        using var subscription = attempt.App.Logs.Subscribe(entry => delivered.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "token hunter2"));
        known.Add("hunter2");
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "again hunter2"));
        Assert.Equal(["token hunter2", "again [secret]"], delivered);
    }

    [Fact]
    public async Task Redacts_a_provider_key_a_test_sets_after_an_entry_arrived()
    {
        var key = "sk-late-" + new string('k', 24);
        var attempt = AppLogsAttempt.Open(redact: global::E2E.OpenSession.Redact);
        attempt.Report(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, $"using {key}"));
        Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", key);
        try
        {
            var entry = (await attempt.App.Logs.SnapshotAsync())[0];
            Assert.DoesNotContain(key, entry.Text, StringComparison.Ordinal);
            var replayed = new List<string>();
            using var subscription = attempt.App.Logs.Subscribe(each => replayed.Add(each.Text));
            await attempt.Steps.AppLogs.SettleAsync();
            var only = Assert.Single(replayed);
            Assert.DoesNotContain(key, only, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
        }
    }

    [Fact]
    public async Task Tells_where_a_console_line_came_from_in_the_traces_app_log_its_URL_redacted_and_keeps_it_apart_in_app_logs()
    {
        var attempt = AppLogsAttempt.Open(redact: AppLogsAttempt.Redactor(new HashSet<string> { "hunter2" }));
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Warning,
                "careful",
                Location: new LogLocation("https://shop.test/app.js?t=hunter2", 12, 3)
            )
        );
        attempt.Report(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "no line",
                Location: new LogLocation("node:internal/main")
            )
        );
        attempt.Report(
            new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "no url", Location: new LogLocation(""))
        );
        Assert.Equal(
            ["careful (at https://shop.test/app.js?t=[secret]:12)", "no line (at node:internal/main)", "no url"],
            attempt.Steps.AppLog().Select(record => record.Text)
        );
        var first = (await attempt.App.Logs.SnapshotAsync())[0];
        Assert.Equal("careful", first.Text);
        Assert.Equal(new LogLocation("https://shop.test/app.js?t=[secret]", 12, 3), first.Location);
    }
}
