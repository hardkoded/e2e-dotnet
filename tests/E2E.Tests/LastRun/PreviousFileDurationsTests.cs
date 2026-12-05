// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.LastRun.LastRunDocuments;
using Last = E2E.Reports.LastRun;

namespace E2E.Tests.LastRun;

/// <summary>Upstream's <c>describe('previousFileDurations')</c> (<c>tests/unit/last-run.test.ts</c>).</summary>
public sealed class PreviousFileDurationsTests : IDisposable
{
    private readonly List<string> _roots = [];

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static JsonObject Attempt(long durationMs, string? status = null)
    {
        var attempt = Result(("durationMs", durationMs), ("artifacts", new JsonArray()));
        if (status is not null)
        {
            attempt["status"] = status;
        }

        return attempt;
    }

    private static JsonArray Attempts(params JsonObject[] attempts) => new([.. attempts.Select(a => (JsonNode)a)]);

    [Fact]
    public async Task Sums_every_attempt_of_every_result_per_target_and_file()
    {
        var durations = await Last.PreviousFileDurationsAsync(
            ReportFile(
                _roots,
                ReportText([
                    Result(("id", "one"), ("status", "passed"), ("attempts", Attempts(Attempt(120), Attempt(80)))),
                    Result(("id", "two"), ("status", "passed"), ("attempts", Attempts(Attempt(50)))),
                    Result(
                        ("id", "other"),
                        ("status", "passed"),
                        ("file", "tests/b.e2e.ts"),
                        ("attempts", Attempts(Attempt(7)))
                    ),
                    Result(
                        ("id", "mobile"),
                        ("status", "passed"),
                        ("targetId", "mobile"),
                        ("attempts", Attempts(Attempt(9)))
                    ),
                ])
            )
        );
        Assert.Equal(250, durations[Last.FileDurationKey("web", "tests/a.e2e.ts")]);
        Assert.Equal(7, durations[Last.FileDurationKey("web", "tests/b.e2e.ts")]);
        Assert.Equal(9, durations[Last.FileDurationKey("mobile", "tests/a.e2e.ts")]);
    }

    [Fact]
    public async Task Times_a_serial_file_by_its_group_and_leaves_a_file_that_never_ran_untimed()
    {
        var group = Result(
            ("id", "group"),
            ("file", "tests/serial.e2e.ts"),
            ("targetId", "web"),
            ("status", "passed"),
            (
                "attempts",
                new JsonArray(Result(("durationMs", 300), ("artifacts", new JsonArray()), ("members", new JsonArray())))
            )
        );
        var durations = await Last.PreviousFileDurationsAsync(
            ReportFile(
                _roots,
                ReportText(
                    [
                        Result(("id", "member"), ("status", "passed"), ("file", "tests/serial.e2e.ts")),
                        Result(("id", "skipped"), ("status", "skipped"), ("file", "tests/skipped.e2e.ts")),
                    ],
                    [],
                    Result(("serialGroups", new JsonArray(group)))
                )
            )
        );
        Assert.Equal(300, durations[Last.FileDurationKey("web", "tests/serial.e2e.ts")]);
        Assert.False(durations.ContainsKey(Last.FileDurationKey("web", "tests/skipped.e2e.ts")));
    }

    [Fact]
    public async Task Leaves_a_file_untimed_when_the_run_did_not_carry_out_all_of_it_and_counts_only_the_first_of_its_repeats()
    {
        JsonObject In(string id, string status, string file, params (string, JsonNode?)[] more) =>
            Result([("id", id), ("status", status), ("file", file), ("attempts", Attempts(Attempt(100))), .. more]);

        var filtered = LeftOut("filtered");
        filtered["file"] = "tests/filtered.e2e.ts";
        var durations = await Last.PreviousFileDurationsAsync(
            ReportFile(
                _roots,
                ReportText([
                    In("whole", "passed", "tests/whole.e2e.ts"),
                    In("failed", "failed", "tests/whole.e2e.ts"),
                    In("ran", "passed", "tests/filtered.e2e.ts"),
                    filtered,
                    In("cut", "passed", "tests/cut.e2e.ts"),
                    Result(
                        ("id", "never"),
                        ("status", "skipped"),
                        ("file", "tests/cut.e2e.ts"),
                        ("skip", Result(("cause", "failure-limit"), ("reason", "stopped")))
                    ),
                    In("stopped", "interrupted", "tests/interrupted.e2e.ts"),
                    Result(
                        ("id", "retry-cut"),
                        ("status", "failed"),
                        ("file", "tests/retry-cut.e2e.ts"),
                        ("attempts", Attempts(Attempt(100, "failed"), Attempt(5, "interrupted")))
                    ),
                    In("again-0", "passed", "tests/repeated.e2e.ts", ("repeat", 0)),
                    In("again-1", "passed", "tests/repeated.e2e.ts", ("repeat", 1)),
                ])
            )
        );
        Assert.Equal(
            [
                (Last.FileDurationKey("web", "tests/whole.e2e.ts"), 200L),
                (Last.FileDurationKey("web", "tests/repeated.e2e.ts"), 100L),
            ],
            durations.Select(pair => (pair.Key, pair.Value)).ToArray()
        );
    }

    [Fact]
    public async Task Times_a_file_whose_other_tests_a_platforms_or_targets_list_keeps_off_the_target_but_not_one_a_filter_left_out()
    {
        JsonObject Off(string id, string file, string cause, string reason) =>
            Result(
                ("id", id),
                ("status", "skipped"),
                ("selected", false),
                ("file", file),
                ("skip", Result(("cause", cause), ("reason", reason)))
            );

        JsonObject Ran(string id, string file) =>
            Result(("id", id), ("status", "passed"), ("file", file), ("attempts", Attempts(Attempt(100))));

        var durations = await Last.PreviousFileDurationsAsync(
            ReportFile(
                _roots,
                ReportText([
                    Ran("common", "tests/platforms.e2e.ts"),
                    Off("ios-only", "tests/platforms.e2e.ts", "platform-unavailable", "test declares platforms [ios]"),
                    Off("clean-only", "tests/platforms.e2e.ts", "target-unavailable", "test declares targets [clean]"),
                    Ran("grep-ran", "tests/grep.e2e.ts"),
                    Off("grep-out", "tests/grep.e2e.ts", "filtered", "title does not match --grep"),
                ])
            )
        );
        Assert.Equal(
            [(Last.FileDurationKey("web", "tests/platforms.e2e.ts"), 100L)],
            durations.Select(pair => (pair.Key, pair.Value)).ToArray()
        );
    }

    [Fact]
    public async Task Is_no_history_not_an_error_without_a_readable_report()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-last-run-").FullName;
        _roots.Add(dir);
        Assert.Empty(await Last.PreviousFileDurationsAsync(Path.Combine(dir, "report.json")));
        Assert.Empty(await Last.PreviousFileDurationsAsync(ReportFile(_roots, "not json")));
    }
}
