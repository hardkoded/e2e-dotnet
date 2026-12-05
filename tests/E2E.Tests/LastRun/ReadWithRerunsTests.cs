// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.LastRun.LastRunDocuments;
using Last = E2E.Reports.LastRun;

namespace E2E.Tests.LastRun;

/// <summary>Upstream's <c>describe('readWithReruns')</c> (<c>tests/unit/last-run.test.ts</c>).</summary>
public sealed class ReadWithRerunsTests : IDisposable
{
    private static readonly string[] UsageFields =
    [
        "maxAgentContextBytes",
        "maxLedgerBytes",
        "maxObservationBytes",
        "artifactBytes",
        "downloads",
        "events",
        "modelTokens",
        "maxModelCallsInStep",
        "maxActionStepsInStep",
    ];

    private readonly List<string> _roots = [];

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static JsonObject Usage()
    {
        var usage = new JsonObject();
        foreach (var field in UsageFields)
        {
            usage[field] = 0;
        }

        return usage;
    }

    // The run fields the fold reads, on the run `lastRun` is.
    private static JsonObject Foldable(string id = "run-2") =>
        Result(
            ("id", id),
            ("project", Result(("id", "p"))),
            ("startedAt", "2026-11-23T00:00:00.000Z"),
            ("durationMs", 1),
            ("usage", Usage())
        );

    private static JsonObject Row(string id, string status, int? repeat = 0) =>
        Result(("id", id), ("status", status), ("repeat", repeat));

    private static E2E.Reports.Report LastRunReport() =>
        Typed(Document([Row("a", "failed", null)], [], Result(("id", "run-2"))));

    [Fact]
    public async Task Reads_the_whole_run_only_when_it_is_a_report_of_the_same_run_as_report_json()
    {
        var lastRun = LastRunReport();
        var same = ReportFile(
            _roots,
            ReportText([Row("a", "failed"), Row("b", "passed")], [], Foldable())
        );
        var read = await Last.ReadWithRerunsAsync(same, lastRun);
        Assert.Equal(["a", "b"], read!.Run.Results.Select(result => result.TestId));

        // A report.json downloaded from CI beside a file an earlier local rerun left.
        Assert.Null(
            await Last.ReadWithRerunsAsync(
                ReportFile(_roots, ReportText([Row("b", "passed")], [], Foldable("run-1"))),
                lastRun
            )
        );
    }

    [Fact]
    public async Task Is_no_history_when_the_file_is_missing_unreadable_or_not_a_report()
    {
        var lastRun = LastRunReport();
        var missing = Path.Combine(Path.GetDirectoryName(ReportFile(_roots, "{}"))!, "absent.json");
        Assert.Null(await Last.ReadWithRerunsAsync(missing, lastRun));
        Assert.Null(await Last.ReadWithRerunsAsync(ReportFile(_roots, "{ not json"), lastRun));
        Assert.Null(
            await Last.ReadWithRerunsAsync(
                ReportFile(_roots, new JsonObject { ["schemaVersion"] = "report-1", ["run"] = Result(("id", "run-2")) }.ToJsonString()),
                lastRun
            )
        );

        // A serial group whose attempt lists no members, which the tally reads.
        var memberless = Foldable();
        memberless["serialGroups"] = new JsonArray(
            Result(
                ("id", "g"),
                ("repeat", 0),
                ("attempts", new JsonArray(Result(("artifacts", new JsonArray()))))
            )
        );
        Assert.Null(
            await Last.ReadWithRerunsAsync(
                ReportFile(_roots, ReportText([Row("a", "failed")], [], memberless)),
                lastRun
            )
        );

        // A report-1 file with the right id but without what the fold reads: a project, a start, usage.
        Assert.Null(
            await Last.ReadWithRerunsAsync(
                ReportFile(_roots, ReportText([Row("a", "failed")], [], Result(("id", "run-2")))),
                lastRun
            )
        );
    }
}
