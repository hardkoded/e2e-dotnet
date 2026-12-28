// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.RunUserOutput;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.Reporters;

/// <summary>
/// Upstream's <c>describe('reporter objects')</c> (<c>tests/integration/reporters.test.ts</c>). The port has no runner: a run is what the run fixtures drive,
/// so each test starts a run, runs a passing test as a session over a fake engine, and ends the run (see <see cref="ReporterRunKit"/>). Not ported: the
/// <c>scalar</c> reporter of the third <c>it</c>, whose <c>onRunFinished</c> answers with something other than rows (untyped JavaScript); a C# reporter
/// returns a list of <see cref="ReporterSummaryRow"/> or nothing, so the case cannot be written. Not ported: the quiet-run one, since the port has no quiet run.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ReporterObjectsTests : IDisposable
{
    private readonly ReporterRunKit _kit = new();

    public void Dispose()
    {
        _kit.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Receives_the_event_stream_and_the_finished_run_whose_artifact_paths_resolve_and_leaves_no_work_behind()
    {
        var recording = new RecordingReporter();

        var (finished, _) = await _kit.RunAsync([recording], Runner.ReporterTimeout);

        Assert.False(AbandonedWork.LeftWorkBehind);
        Assert.IsType<RunStartedEvent>(recording.Events[0].Fact);
        Assert.IsType<RunFinishedEvent>(recording.Events[^1].Fact);
        Assert.Contains(recording.Events, runEvent => runEvent.Fact is TestFinishedEvent);
        // The process counts its events from the first, so a reporter sees a run of consecutive numbers from wherever it began listening.
        Assert.Equal(
            Enumerable.Range(0, recording.Events.Count).Select(offset => recording.Events[0].Seq + offset),
            recording.Events.Select(runEvent => runEvent.Seq)
        );

        var run = recording.Finished.Single(each => each.ArtifactsRoot == _kit.Results);
        Assert.Equal(ReportRunStatus.Passed, run.Status);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(finished.Report.Run.Id, run.Report.Run.Id);

        // The document a reporter uploads is the file on disk.
        var onDisk = JsonNode.Parse(File.ReadAllText(run.ReportPath))!;
        Assert.Equal((string)onDisk["run"]!["id"]!, run.Report.Run.Id);
        Assert.Equal(Path.Combine(_kit.ProjectRoot, "report.json"), run.ReportPath);
        Assert.Equal(_kit.ProjectRoot, run.ProjectRoot);
        Assert.Equal(_kit.Results, run.ArtifactsRoot);
        var artifacts = run
            .Report.Run.Results.SelectMany(result => result.Attempts)
            .SelectMany(attempt => attempt.Artifacts)
            .ToList();
        Assert.NotEmpty(artifacts);
        foreach (var artifact in artifacts)
        {
            Assert.True(File.Exists(Path.Combine(run.ArtifactsRoot, artifact.Path!)));
        }
    }

    [Fact]
    public async Task Redacts_the_configured_secrets_and_fragments_of_them_in_text_a_reporter_brings_from_elsewhere()
    {
        const string token = "reporter-redact-token-42";
        string? redacted = null;
        var reading = new ReadingReporter(run =>
            redacted = run.Redact($"fill('{token}') then '{token.Substring(3, 12)}'")
        );
        var config = new ResolvedConfig
        {
            ProjectRoot = _kit.ProjectRoot,
            Targets = [],
            AllSecrets = [("apiToken", token)],
        };

        await _kit.RunAsync([reading], Runner.ReporterTimeout, config: config);

        Assert.NotNull(redacted);
        Assert.DoesNotContain(token.Substring(3, 12), redacted, StringComparison.Ordinal);
        Assert.Contains("apiToken", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Never_calls_a_reporter_when_the_run_was_forced_to_stop_before_reporting_so_it_leaves_no_work_behind()
    {
        var recording = new RecordingReporter { Label = "uploading" };
        using var force = new CancellationTokenSource();
        await force.CancelAsync();

        var (_, stderr) = await _kit.RunAsync([recording], Runner.ReporterTimeout, force.Token);

        Assert.Empty(recording.Finished);
        Assert.False(AbandonedWork.LeftWorkBehind);
        Assert.Contains(
            "e2e: reporter \"uploading\" abandoned: the run was forced to stop",
            stderr,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Warns_on_stderr_for_a_throwing_hanging_or_malformed_reporter_leaves_the_outcome_alone_and_records_the_hanging_one_as_work_left_behind()
    {
        var hanging = new HangingReporter();
        var malformed = new RecordingReporter
        {
            Label = "malformed",
            Rows =
            [
                new ReporterSummaryRow("", "https://example.test"),
                new ReporterSummaryRow("ok", "https://example.test/ok"),
            ],
        };
        var loud = new LoudReporter();
        var quiet = new RecordingReporter { Label = "quiet" };

        // The host's own sink: upstream's `runOptions.onEvent`.
        using var host = E2E.RunEvents.Subscribe(
            new RunEventSubscriber("onEvent", _ => throw new InvalidOperationException("host bang"))
        );
        var (finished, stderr) = await _kit.RunAsync(
            [new ThrowingReporter(), hanging, malformed, loud, quiet],
            TimeSpan.FromMilliseconds(200)
        );

        Assert.Equal(ReportRunStatus.Passed, finished.Status);
        Assert.Equal(0, finished.ExitCode);

        // The budget running out cancels the reporter's own token, so it can stop its work.
        Assert.True(hanging.Token.IsCancellationRequested);
        Assert.True(AbandonedWork.LeftWorkBehind);
        Assert.Contains("e2e: reporter \"throwing\" failed: boom", stderr, StringComparison.Ordinal);
        Assert.Contains("e2e: reporter \"hanging\" did not finish within 200ms", stderr, StringComparison.Ordinal);
        Assert.Contains(
            "e2e: reporter \"malformed\" returned 1 row(s) without a label and text; dropped",
            stderr,
            StringComparison.Ordinal
        );
        const string loudLine =
            "e2e: reporter \"loud\" threw on run-started: bang; ignoring it for the rest of the run";
        Assert.Equal(2, stderr.Split(loudLine).Length);
        Assert.Contains(
            "e2e: reporter \"onEvent\" threw on run-started: host bang; ignoring it for the rest of the run",
            stderr,
            StringComparison.Ordinal
        );

        // The quarantine is per sink: the reporter beside the loud one still sees the whole run.
        var seen = quiet.Events.Select(runEvent => runEvent.Fact).ToList();
        Assert.IsType<RunStartedEvent>(seen[0]);
        Assert.Contains(seen, fact => fact is TestFinishedEvent);
        Assert.IsType<RunFinishedEvent>(seen[^1]);
    }

    [Fact]
    public async Task Abandons_a_reporter_when_the_run_is_forced_to_stop()
    {
        using var force = new CancellationTokenSource();

        // The second Ctrl-C lands while the upload is in flight.
        var uploading = new HangingReporter { Label = "uploading", OnStart = () => force.CancelAfter(50) };

        var (finished, stderr) = await _kit.RunAsync([uploading], TimeSpan.FromSeconds(30), force.Token);

        Assert.Equal(ReportRunStatus.Passed, finished.Status);
        Assert.Equal(0, finished.ExitCode);
        Assert.Contains(
            "e2e: reporter \"uploading\" abandoned: the run was forced to stop",
            stderr,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Gives_report_files_a_few_seconds_after_a_forced_stop_then_gives_up_on_them()
    {
        using var force = new CancellationTokenSource();
        var stuck = new StuckFilesReporter { OnRunFinished = force.Cancel, Results = _kit.Results };

        var (finished, stderr) = await _kit.RunAsync([stuck], TimeSpan.FromMinutes(1), force.Token);

        Assert.Equal(0, finished.ExitCode);
        Assert.Contains(
            "e2e: reporter \"stuck\" abandoned: the run was forced to stop",
            stderr,
            StringComparison.Ordinal
        );

        // Far short of the one-minute budget, and not at once.
        Assert.True(stuck.Waited >= TimeSpan.FromMilliseconds(4_500), stuck.Waited.ToString());
        Assert.True(stuck.Waited < TimeSpan.FromSeconds(30), stuck.Waited.ToString());
        Assert.True(stuck.Aborted);
    }

    /// <summary>The built-in <c>ctrf</c> reporter stands for upstream's <c>junit</c>, which the port does not have.</summary>
    [Fact]
    public async Task Hands_every_onSummary_the_rows_of_every_report_file_and_onRunFinished_in_reporters_order()
    {
        var seen = new Dictionary<string, IReadOnlyList<ReporterSummaryRow>>();
        ActingReporter Summary(string name) => new(name, onSummary: (rows, run) =>
            {
                // The process holds the report of every run its tests wrote.
                if (run.ArtifactsRoot == _kit.Results)
                {
                    seen[name] = rows;
                }

                return Task.CompletedTask;
            });
        var uploading = new RecordingReporter { Label = "uploading" };

        var (finished, _) = await _kit.RunAsync(
            [Summary("socket"), new CtrfReporter(), uploading, Summary("overlay")],
            Runner.ReporterTimeout
        );

        Assert.Equal(0, finished.ExitCode);
        ReporterSummaryRow[] rows =
        [
            new("CTRF", Path.GetRelativePath(finished.ProjectRoot, Path.Combine(finished.OutputDir, "ctrf.json"))),
            new("Results", "https://example.test/runs/1"),
        ];
        Assert.Equal(["overlay", "socket"], seen.Keys.Order());
        Assert.Equal(rows, seen["socket"]);
        Assert.Equal(rows, seen["overlay"]);
    }

    [Fact]
    public async Task Writes_report_files_after_a_forced_stop_but_never_over_report_json()
    {
        using var force = new CancellationTokenSource();

        // The second Ctrl-C lands once the report is on disk, before the reporters finish.
        var pages = new PagesReporter { OnRunFinished = force.Cancel };

        var (finished, stderr) = await _kit.RunAsync([pages], TimeSpan.FromMinutes(1), force.Token);

        Assert.True(force.IsCancellationRequested);
        Assert.Equal("passed", await File.ReadAllTextAsync(Path.Combine(_kit.ProjectRoot, "reports", "run.txt")));
        var report = JsonNode.Parse(await File.ReadAllTextAsync(finished.ReportPath))!;
        Assert.Equal(finished.Report.Run.Id, (string)report["run"]!["id"]!);
        Assert.Contains(
            $"e2e: reporter \"pages\" cannot write {Path.Combine(_kit.ProjectRoot, "report.json")}: it is the run's report",
            stderr,
            StringComparison.Ordinal
        );
    }

    private sealed class StuckFilesReporter : Reporter
    {
        private DateTimeOffset _started;

        public override string Name => "stuck";

        public Action? OnRunFinished { get; init; }

        /// <summary>The run this reporter sticks on: the process holds the report of every run its tests wrote, and each would wait out the grace.</summary>
        public string Results { get; init; } = "";

        public TimeSpan Waited { get; private set; }

        public bool Aborted { get; private set; }

        public override void OnEvent(RunEvent runEvent)
        {
            // The stop comes before the call, which is what the clock runs from.
            if (runEvent.Fact is RunFinishedEvent)
            {
                OnRunFinished?.Invoke();
            }
        }

        public override Task<IReadOnlyList<ReportFileRequest>> ReportFilesAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        )
        {
            if (run.ArtifactsRoot != Results)
            {
                return Task.FromResult<IReadOnlyList<ReportFileRequest>>([]);
            }

            _started = DateTimeOffset.UtcNow;
            cancellationToken.Register(() =>
            {
                Aborted = true;
                Waited = DateTimeOffset.UtcNow - _started;
            });
            return new TaskCompletionSource<IReadOnlyList<ReportFileRequest>>().Task;
        }
    }

    private sealed class PagesReporter : Reporter
    {
        public override string Name => "pages";

        public Action? OnRunFinished { get; init; }

        public override void OnEvent(RunEvent runEvent)
        {
            if (runEvent.Fact is RunFinishedEvent)
            {
                OnRunFinished?.Invoke();
            }
        }

        public override Task<IReadOnlyList<ReportFileRequest>> ReportFilesAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult<IReadOnlyList<ReportFileRequest>>([
                new ReportFileRequest("reports/run.txt", run.Status.ToString().ToLowerInvariant()),
                new ReportFileRequest(Path.Combine(run.OutputDir, "report.json"), "clobbered"),
            ]);
    }

    private sealed class ReadingReporter(Action<FinishedRun> read) : Reporter
    {
        public override string Name => "reading";

        public override Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        )
        {
            read(run);
            return Task.FromResult<IReadOnlyList<ReporterSummaryRow>?>(null);
        }
    }

    private sealed class RecordingReporter : Reporter
    {
        public override string Name => Label;

        public string Label { get; init; } = "recording";

        public List<RunEvent> Events { get; } = [];

        public List<FinishedRun> Finished { get; } = [];

        public IReadOnlyList<ReporterSummaryRow> Rows { get; init; } = [new("Results", "https://example.test/runs/1")];

        public override void OnEvent(RunEvent runEvent) => Events.Add(runEvent);

        public override Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        )
        {
            Finished.Add(run);
            return Task.FromResult<IReadOnlyList<ReporterSummaryRow>?>(Rows);
        }
    }

    private sealed class LoudReporter : Reporter
    {
        public override string Name => "loud";

        public override void OnEvent(RunEvent runEvent) => throw new InvalidOperationException("bang");
    }

    private sealed class ThrowingReporter : Reporter
    {
        public override string Name => "throwing";

        public override Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("boom");
    }

    private sealed class HangingReporter : Reporter
    {
        public override string Name => Label;

        public string Label { get; init; } = "hanging";

        public CancellationToken Token { get; private set; }

        public Action? OnStart { get; init; }

        public override Task<IReadOnlyList<ReporterSummaryRow>?> OnRunFinishedAsync(
            FinishedRun run,
            CancellationToken cancellationToken
        )
        {
            Token = cancellationToken;
            OnStart?.Invoke();
            return new TaskCompletionSource<IReadOnlyList<ReporterSummaryRow>?>().Task;
        }
    }
}
