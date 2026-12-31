// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>describe('the app log file')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>).</summary>
public sealed class TheAppLogFileTests : IDisposable
{
    private static readonly DateTimeOffset At = AppLogsAttempt.At;

    private static readonly LoggedLine Ours = new(new LogEntry(At, AppLogLevel.Info, "ours"));

    private readonly AttemptArtifacts _artifacts = ArtifactPaths.CreateAttemptArtifacts(
        new AttemptArtifactsOptions
        {
            ArtifactsRoot = Directory.CreateTempSubdirectory("e2e-app-log-").FullName,
            Segments = [],
            AttemptId = "a",
        }
    );

    public void Dispose()
    {
        _artifacts.SettleAsync().GetAwaiter().GetResult();
        Directory.Delete(_artifacts.Dir, recursive: true);
    }

    [Fact]
    public void Holds_the_console_entries_and_errors_together_oldest_first_told_by_kind_every_text_field_redacted()
    {
        var store = new AppLogStore(AppLogsAttempt.Redactor(new HashSet<string> { "hunter2", "Token: abc" }));
        store.Push(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Info,
                "token hunter2",
                Location: new LogLocation("https://shop.test/?t=hunter2")
            ),
            At
        );
        store.Push(
            new AppLogEntry(
                AppLogSource.Error,
                AppLogLevel.Error,
                "x",
                Error: new ErrorParts("Token", "abc failed", "Token: abc failed")
            ),
            At
        );
        store.Push(
            new AppLogEntry(
                AppLogSource.Console,
                AppLogLevel.Error,
                "failed",
                Location: new LogLocation("https://shop.test/app.js", 4)
            ),
            At
        );
        store.Push(new AppLogEntry(AppLogSource.Network, AppLogLevel.Error, "GET /api 500"), At);

        Assert.Equal(
            [
                new LoggedLine(
                    new LogEntry(
                        At,
                        AppLogLevel.Info,
                        "token [secret]",
                        new LogLocation("https://shop.test/?t=[secret]")
                    )
                ),
                new ErroredLine(new AppError(At, "", "[secret] failed", "[secret] failed")),
                new LoggedLine(
                    new LogEntry(At, AppLogLevel.Error, "failed", new LogLocation("https://shop.test/app.js", 4))
                ),
            ],
            store.Lines()
        );
    }

    [Fact]
    public async Task Writes_one_JSON_object_per_line_under_logs_named_after_the_context_and_registers_it_as_a_redacted_log()
    {
        AppLogLine[] lines =
        [
            new LoggedLine(
                new LogEntry(
                    At,
                    AppLogLevel.Debug,
                    "line one\nline two",
                    new LogLocation("https://shop.test/app.js", 3, 7)
                )
            ),
            new ErroredLine(
                new AppError(At, "RangeError", "out of range", "RangeError: out of range\n    at f (app.js:1:1)")
            ),
        ];

        var records = await WriteAsync("made", lines, new ArtifactRegistration { Actor = "made" });

        var record = Assert.Single(records);
        Assert.Equal(ArtifactKind.Log, record.Kind);
        Assert.Equal("logs/made.jsonl", record.Path);
        Assert.Equal("application/x-ndjson", record.MediaType);
        Assert.Equal(ArtifactRedaction.Complete, record.Redaction);
        Assert.Equal("made", record.Actor);
        Assert.Equal(
            3,
            (await File.ReadAllTextAsync(Path.Combine(_artifacts.Dir, "logs/made.jsonl"))).Split('\n').Length
        );
        var read = Read("logs/made.jsonl");
        Assert.Equal(2, read.Count);
        Assert.Equal("log", read[0].GetProperty("kind").GetString());
        Assert.Equal("2026-01-01T00:00:00.000Z", read[0].GetProperty("at").GetString());
        Assert.Equal("debug", read[0].GetProperty("level").GetString());
        Assert.Equal("line one\nline two", read[0].GetProperty("text").GetString());
        Assert.Equal("https://shop.test/app.js", read[0].GetProperty("location").GetProperty("url").GetString());
        Assert.Equal(3, read[0].GetProperty("location").GetProperty("line").GetInt32());
        Assert.Equal(7, read[0].GetProperty("location").GetProperty("column").GetInt32());
        Assert.Equal("error", read[1].GetProperty("kind").GetString());
        Assert.Equal("RangeError", read[1].GetProperty("name").GetString());
        Assert.Equal("out of range", read[1].GetProperty("message").GetString());
        Assert.Equal("RangeError: out of range\n    at f (app.js:1:1)", read[1].GetProperty("stack").GetString());
    }

    [Fact]
    public async Task Writes_half_of_a_surrogate_pair_as_the_replacement_character_not_as_a_failure()
    {
        var record = Assert.Single(
            await WriteAsync("default", [new LoggedLine(new LogEntry(At, AppLogLevel.Info, "a\ud800b \ud83d\ude00"))])
        );
        Assert.Equal("a\uFFFDb \ud83d\ude00", Assert.Single(Read(record.Path!)).GetProperty("text").GetString());
    }

    [Fact]
    public async Task Writes_and_registers_nothing_for_no_lines()
    {
        Assert.Empty(await WriteAsync("default", []));
        Assert.False(Directory.Exists(Path.Combine(_artifacts.Dir, "logs")));
    }

    [Fact]
    public async Task Keeps_a_file_already_at_its_path_such_as_one_the_engine_wrote_and_takes_the_next_free_name()
    {
        _ = Directory.CreateDirectory(Path.Combine(_artifacts.Dir, "logs"));
        await File.WriteAllTextAsync(Path.Combine(_artifacts.Dir, "logs/default.jsonl"), "the engine's own\n");
        await File.WriteAllTextAsync(Path.Combine(_artifacts.Dir, "logs/default~copy2.jsonl"), "another\n");

        var record = Assert.Single(await WriteAsync("default", [Ours]));
        Assert.Equal("logs/default~copy3.jsonl", record.Path);
        var read = Assert.Single(Read("logs/default~copy3.jsonl"));
        Assert.Equal("ours", read.GetProperty("text").GetString());
        Assert.Equal(
            "the engine's own\n",
            await File.ReadAllTextAsync(Path.Combine(_artifacts.Dir, "logs/default.jsonl"))
        );
        Assert.Equal(
            "another\n",
            await File.ReadAllTextAsync(Path.Combine(_artifacts.Dir, "logs/default~copy2.jsonl"))
        );
    }

    [Fact]
    public async Task Takes_the_next_free_name_when_a_directory_is_at_its_path()
    {
        _ = Directory.CreateDirectory(Path.Combine(_artifacts.Dir, "logs/default.jsonl"));

        var record = Assert.Single(await WriteAsync("default", [Ours]));
        Assert.Equal("logs/default~copy2.jsonl", record.Path);
    }

    [Fact]
    public async Task Fails_when_the_directory_cannot_be_made_writing_and_registering_nothing()
    {
        await File.WriteAllTextAsync(Path.Combine(_artifacts.Dir, "logs"), "a file where the directory goes");

        _ = await Assert.ThrowsAnyAsync<IOException>(() => WriteAsync("default", [Ours]));
        Assert.Empty(_artifacts.Records);
        Assert.Equal(
            "a file where the directory goes",
            await File.ReadAllTextAsync(Path.Combine(_artifacts.Dir, "logs"))
        );
    }

    // Writes `lines` as the app log file `name` into the attempt directory, with the records the sink took once measured.
    private async Task<IReadOnlyList<ArtifactRecord>> WriteAsync(
        string name,
        IReadOnlyList<AppLogLine> lines,
        ArtifactRegistration? registration = null
    )
    {
        await ArtifactPaths.WriteAppLogFileAsync(_artifacts.Sink, name, lines, registration);
        await _artifacts.SettleAsync();
        return _artifacts.Records;
    }

    // The file at `relative` under the attempt directory, one parsed object per line.
    private List<JsonElement> Read(string relative) =>
        [
            .. File.ReadAllText(Path.Combine(_artifacts.Dir, relative))
                .Split('\n')
                .Where(line => line != "")
                .Select(line => JsonDocument.Parse(line).RootElement.Clone()),
        ];
}
