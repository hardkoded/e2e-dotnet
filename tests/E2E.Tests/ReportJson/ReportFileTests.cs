// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Traces;
using GitInfo = E2E.Reports.GitInfo;

namespace E2E.Tests.ReportJson;

/// <summary>
/// .NET-only: <c>report.json</c> as the sessions of a process write it. Upstream builds the document once, when its runner ends the run;
/// a test framework runs the port's attempts as sessions, so each one adds its attempt and the file is written again.
/// </summary>
public sealed class ReportFileTests : IDisposable
{
    private readonly string _output = Directory.CreateTempSubdirectory("e2e-report-file-").FullName;

    public void Dispose()
    {
        Directory.Delete(_output, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Results => Path.Combine(_output, "results");

    private JsonNode Read()
    {
        var document = JsonNode.Parse(File.ReadAllText(Path.Combine(_output, "report.json")))!;
        ReportSchema.AssertValidReport(document);
        return document;
    }

    [Fact]
    public async Task Writes_a_valid_document_after_every_attempt_that_tells_the_run_so_far()
    {
        await using (var failing = await StartAsync("shop > pays", 1))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        var afterFailure = Read()["run"]!;
        Assert.Equal("failed", (string)afterFailure["status"]!);
        Assert.Equal(1, (int)afterFailure["exitCode"]!);
        Assert.Equal(1, (int)afterFailure["summary"]!["failed"]!);
        Assert.Equal("TEST_FAILED", (string)afterFailure["results"]![0]!["attempts"]![0]!["error"]!["code"]!);

        await using (var passing = await StartAsync("shop > pays", 2))
        {
            await passing.Screen.NavigateAsync("/");
            passing.Complete();
        }

        await using (var other = await StartAsync("shop > browses", 1))
        {
            await other.Screen.NavigateAsync("/");
            other.Complete();
        }

        var run = Read()["run"]!;
        Assert.Equal("passed", (string)run["status"]!);
        Assert.Equal(2, (int)run["summary"]!["selected"]!);
        Assert.Equal(1, (int)run["summary"]!["flaky"]!);
        Assert.Equal(1, (int)run["summary"]!["passed"]!);
        Assert.Equal(2, run["results"]!.AsArray().Select(result => (string)result!["id"]!).Distinct().Count());
        var flaky = run["results"]!.AsArray().Single(result => (string)result!["status"]! == "flaky")!;
        Assert.Equal(["failed", "passed"], flaky["attempts"]!.AsArray().Select(attempt => (string)attempt!["status"]!));
        Assert.Equal("document", (string)run["targets"]![0]!["platform"]!);
        Assert.Equal("http://127.0.0.1:4100/", (string)run["targets"]![0]!["appIdentity"]!);
    }

    [Fact]
    public async Task Names_the_test_of_a_result_by_its_class_and_method_so_every_row_of_a_parameterized_test_is_one_test()
    {
        foreach (var title in new[] { "App.Tests.CartTests.Pays(1)", "App.Tests.CartTests.Pays(2)" })
        {
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = new ReportEngine().Handle,
                    TestTitle = title,
                    TestFile = "App.Tests.CartTests",
                    TestMethod = "Pays",
                    BaseUrl = "http://127.0.0.1:4100",
                    ProjectRoot = ProjectRoot(),
                    ResultsDirectory = Results,
                    CacheEnabled = false,
                    Trace = new ResolvedRecording(RecordingMode.RetainOnFailure, RecordingSource.Target),
                }
            );
            session.Complete();
        }

        var results = Read()["run"]!["results"]!.AsArray();
        Assert.Equal(2, results.Count);
        Assert.All(results, result =>
            Assert.Equal(E2E.Internal.Ids.TestId("App.Tests.CartTests", ["Pays"]), (string)result!["testId"]!)
        );
    }

    [Fact]
    public async Task Writes_the_document_when_the_mode_keeps_no_trace_and_the_test_passes()
    {
        await using (var session = await StartAsync("quiet > passes", 1, RecordingMode.Off))
        {
            await session.Screen.NavigateAsync("/");
            session.Complete();
        }

        var run = Read()["run"]!;
        Assert.Equal("passed", (string)run["status"]!);
        Assert.Equal(1, (int)run["summary"]!["passed"]!);
        Assert.False(
            File.Exists(
                Path.Combine(Results, AttemptReport.ResultSegmentOf(null, "quiet > passes", "document"), "trace.md")
            )
        );
    }

    [Fact]
    public async Task Tells_a_skipped_test_with_its_reason()
    {
        await using (var session = await StartAsync("later > skips", 1))
        {
            session.Complete(new SkipException("not on this platform"));
        }

        var result = Read()["run"]!["results"]![0]!;
        Assert.Equal("skipped", (string)result["status"]!);
        Assert.Equal("not on this platform", (string)result["skip"]!["reason"]!);
        Assert.Null(result["attempts"]![0]!["error"]);
    }

    [Fact]
    public async Task Tells_what_the_filters_left_out_beside_the_tests_that_ran()
    {
        var leftOut = ReportBuilders.Result(id: new string('b', 64)) with
        {
            File = "tests/Login/LoginTests.cs",
            Selected = false,
            Status = ResultStatus.Skipped,
            Skip = new ReportSkip("filtered", "tests/Login/LoginTests.cs did not change", "changed-files"),
            Attempts = [],
        };
        var selection = new HostSelection(
            new Dictionary<string, string> { ["Login"] = "tests/Login/LoginTests.cs did not change" },
            [leftOut],
            [new ReportFilter("changed-files", 2, 1)],
            new ReportChanges("0123456789abcdef0123456789abcdef01234567", 1)
        );

        // Only the left-out tests are known: the run has its document before any test starts.
        var digest = new string('c', 64);
        await ReportFile.WriteLeftOutAsync(
            selection,
            new ReportTarget("document", 0, "web", BuildReport.DescribeTarget(null), "test-app"),
            _output,
            Results,
            new ResolvedConfig
            {
                ProjectRoot = _output,
                Targets = [],
                ConfigDigest = digest,
            }
        );
        var before = Read()["run"]!;
        Assert.Equal(digest, (string)before["project"]!["digest"]!);
        Assert.Equal("skipped", (string)before["results"]![0]!["status"]!);
        Assert.Equal("filtered", (string)before["results"]![0]!["skip"]!["cause"]!);
        Assert.Equal("changed-files", (string)before["results"]![0]!["skip"]!["filter"]!);
        Assert.False((bool)before["results"]![0]!["selected"]!);
        Assert.Equal(0, (int)before["summary"]!["selected"]!);

        await using (var session = await StartAsync("shop > browses", 1))
        {
            await session.Screen.NavigateAsync("/");
            session.Complete();
        }

        var run = Read()["run"]!;
        Assert.Equal("passed", (string)run["status"]!);
        Assert.Equal(2, run["results"]!.AsArray().Count);
        Assert.Equal(1, (int)run["summary"]!["selected"]!);
        Assert.Equal(digest, (string)run["project"]!["digest"]!);
        Assert.Equal("changed-files", (string)run["filters"]![0]!["name"]!);
        Assert.Equal(1, (int)run["filters"]![0]!["excluded"]!);
        Assert.Equal(1, (int)run["changes"]!["files"]!);
        Assert.Equal("document", (string)run["targets"]![0]!["platform"]!);
        Assert.Single(run["targets"]!.AsArray());
    }

    [Fact]
    public async Task Keeps_one_target_when_the_session_runs_on_a_target_the_left_out_tests_did_not_name()
    {
        var leftOut = ReportBuilders.Result(id: new string('c', 64)) with
        {
            File = "tests/Login/LoginTests.cs",
            TargetId = "web",
            Selected = false,
            Status = ResultStatus.Skipped,
            Skip = new ReportSkip("filtered", "did not change", "changed-files"),
            Attempts = [],
        };
        var selection = new HostSelection(
            new Dictionary<string, string>(),
            [leftOut],
            [new ReportFilter("changed-files", 2, 1)],
            new ReportChanges("0123456789abcdef0123456789abcdef01234567", 1)
        );

        // The config calls the target "web"; the session runs on "document".
        await ReportFile.WriteLeftOutAsync(
            selection,
            new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app"),
            _output,
            Results
        );
        await using (var session = await StartAsync("shop > browses", 1))
        {
            await session.Screen.NavigateAsync("/");
            session.Complete();
        }

        var run = Read()["run"]!;
        var target = Assert.Single(run["targets"]!.AsArray())!;
        Assert.Equal("document", (string)target["id"]!);
        Assert.All(run["results"]!.AsArray(), result => Assert.Equal("document", (string)result!["targetId"]!));
        Assert.Equal(2, run["results"]!.AsArray().Count);
    }

    [Fact]
    public async Task Carries_the_config_digest_of_a_session_into_the_run_document()
    {
        var digest = new string('d', 64);
        await using (
            var session = await StartAsync(
                "shop > pays",
                1,
                config: new ResolvedConfig
                {
                    ProjectRoot = _output,
                    Targets = [],
                    ConfigDigest = digest,
                }
            )
        )
        {
            await session.Screen.NavigateAsync("/");
            session.Complete();
        }

        Assert.Equal(digest, (string)Read()["run"]!["project"]!["digest"]!);

        // A later session that holds no config leaves the digest the run has.
        await using (var other = await StartAsync("shop > browses", 1))
        {
            await other.Screen.NavigateAsync("/");
            other.Complete();
        }

        Assert.Equal(digest, (string)Read()["run"]!["project"]!["digest"]!);
    }

    [Fact]
    public async Task Keeps_the_digest_of_a_session_when_the_left_out_tests_come_after_it()
    {
        var session = new string('d', 64);
        await using (
            var started = await StartAsync(
                "shop > pays",
                1,
                config: new ResolvedConfig
                {
                    ProjectRoot = _output,
                    Targets = [],
                    ConfigDigest = session,
                }
            )
        )
        {
            await started.Screen.NavigateAsync("/");
            started.Complete();
        }

        var selection = new HostSelection(new Dictionary<string, string>(), [], [], null);
        await ReportFile.WriteLeftOutAsync(
            selection,
            new ReportTarget("document", 0, "web", BuildReport.DescribeTarget(null), "test-app"),
            _output,
            Results,
            new ResolvedConfig
            {
                ProjectRoot = _output,
                Targets = [],
                ConfigDigest = new string('c', 64),
            }
        );

        Assert.Equal(session, (string)Read()["run"]!["project"]!["digest"]!);
    }

    [Fact]
    public async Task Redacts_the_secrets_of_a_test_from_every_text_of_its_result()
    {
        var report = new Report1Document(
            new ReportRun(
                Guid.CreateVersion7().ToString(),
                "1.0.0",
                [new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app")],
                [
                    ReportBuilders.Result(
                        id: new string('a', 64),
                        attempts:
                        [
                            ReportBuilders.Attempt(
                                AttemptStatus.Failed,
                                ReportBuilders.Error(message: "wrong password hunter2")
                            ),
                        ]
                    ) with
                    {
                        Status = ResultStatus.Failed,
                    },
                ]
            )
        );

        await ReportFile.WriteAsync(report, _output, Results, text =>
            text.Replace("hunter2", "<secret:password>", StringComparison.Ordinal)
        );

        var json = File.ReadAllText(Path.Combine(_output, "report.json"));
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.Contains("wrong password <secret:password>", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_secrets_of_a_test_from_the_branch_the_report_names()
    {
        await ReportFile.DetectGit(_output, _ =>
            Task.FromResult<global::E2E.Reports.GitInfo?>(
                new global::E2E.Reports.GitInfo(new string('a', 40), "fix/hunter2")
            )
        );
        var report = new Report1Document(
            new ReportRun(
                Guid.CreateVersion7().ToString(),
                "1.0.0",
                [new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app")],
                [
                    ReportBuilders.Result(
                        id: new string('a', 64),
                        attempts:
                        [
                            ReportBuilders.Attempt(
                                AttemptStatus.Failed,
                                ReportBuilders.Error(message: "wrong password hunter2")
                            ),
                        ]
                    ) with
                    {
                        Status = ResultStatus.Failed,
                    },
                ]
            )
        );

        await ReportFile.WriteAsync(report, _output, Results, text =>
            text.Replace("hunter2", "<secret:password>", StringComparison.Ordinal)
        );

        var json = File.ReadAllText(Path.Combine(_output, "report.json"));
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.Contains("fix/<secret:password>", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_secrets_of_a_test_from_the_branch_a_hosted_report_names()
    {
        await ReportFile.DetectGit(_output, _ =>
            Task.FromResult<global::E2E.Reports.GitInfo?>(
                new global::E2E.Reports.GitInfo(new string('a', 40), "fix/hunter2")
            )
        );
        var report = new Report1Document(
            new ReportRun(
                Guid.CreateVersion7().ToString(),
                "1.0.0",
                [new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app")],
                [
                    ReportBuilders.Result(
                        id: new string('a', 64),
                        attempts:
                        [
                            ReportBuilders.Attempt(
                                AttemptStatus.Failed,
                                ReportBuilders.Error(message: "wrong password hunter2")
                            ),
                        ]
                    ) with
                    {
                        Status = ResultStatus.Failed,
                    },
                ]
            )
        );

        var wire = await ReportFile.SingleAsync(report, _output, Results, text =>
            text.Replace("hunter2", "<secret:password>", StringComparison.Ordinal)
        );

        var json = wire.ToJsonString();
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.Equal("fix/<secret:password>", (string)wire["run"]!["git"]!["branch"]!);
    }

    [Theory]
    [InlineData("test", 1, "Failed")]
    [InlineData("configuration", 2, "Error")]
    [InlineData("infrastructure", 3, "Error")]
    [InlineData("internal", 4, "Error")]
    public void Exits_with_the_category_of_the_error_of_a_failed_result_when_that_is_worse_than_a_test_failure(
        string category,
        int exitCode,
        string status
    )
    {
        var failed = ReportBuilders.Result(
            attempts:
            [
                ReportBuilders.Attempt(AttemptStatus.Failed, ReportBuilders.Error() with { Category = category }),
            ]
        ) with
        {
            Status = ResultStatus.Failed,
        };

        Assert.Equal((Enum.Parse<ReportRunStatus>(status), exitCode), ReportFile.StatusOf([failed]));
    }

    [Fact]
    public void Exits_with_the_worst_exit_code_of_the_results()
    {
        var configuration = ReportBuilders.Result(
            id: new string('a', 64),
            attempts:
            [
                ReportBuilders.Attempt(
                    AttemptStatus.Failed,
                    ReportBuilders.Error() with
                    {
                        Category = "configuration",
                    }
                ),
            ]
        ) with
        {
            Status = ResultStatus.Failed,
        };
        var failed = ReportBuilders.Result(
            id: new string('b', 64),
            attempts: [ReportBuilders.Attempt(AttemptStatus.Failed)]
        ) with
        {
            Status = ResultStatus.Failed,
        };
        var interrupted = ReportBuilders.Result(
            id: new string('c', 64),
            attempts: [ReportBuilders.Attempt(AttemptStatus.Interrupted)]
        ) with
        {
            Status = ResultStatus.Interrupted,
        };

        Assert.Equal((ReportRunStatus.Error, 2), ReportFile.StatusOf([failed, configuration]));
        Assert.Equal((ReportRunStatus.Interrupted, 130), ReportFile.StatusOf([configuration, interrupted]));
        Assert.Equal((ReportRunStatus.Passed, 0), ReportFile.StatusOf([]));
    }

    [Fact]
    public void Exits_130_when_the_run_was_interrupted_whatever_the_results_say()
    {
        var failed = ReportBuilders.Result(attempts: [ReportBuilders.Attempt(AttemptStatus.Failed)]) with
        {
            Status = ResultStatus.Failed,
        };

        Assert.Equal((ReportRunStatus.Interrupted, 130), ReportFile.StatusOf([failed], interrupted: true));
        Assert.Equal((ReportRunStatus.Interrupted, 130), ReportFile.StatusOf([], interrupted: true));
        Assert.Equal((ReportRunStatus.Failed, 1), ReportFile.StatusOf([failed]));
    }

    [Fact]
    public async Task Exits_130_when_a_retry_after_a_failure_was_interrupted_and_keeps_the_failed_verdict()
    {
        await using (var failing = await StartAsync("shop > pays", 1))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var retry = await StartAsync("shop > pays", 2))
        {
            await retry.Screen.NavigateAsync("/");
            retry.Complete(new OperationCanceledException(), new CancellationToken(canceled: true));
        }

        var run = Read()["run"]!;
        Assert.Equal("failed", (string)run["results"]![0]!["status"]!);
        Assert.Equal("interrupted", (string)run["status"]!);
        Assert.Equal(130, (int)run["exitCode"]!);
    }

    [Fact]
    public async Task Keeps_a_failure_a_failure_when_the_runner_token_is_cancelled_too()
    {
        await using (var failed = await StartAsync("shop > pays", 1))
        {
            await failed.Screen.NavigateAsync("/");
            failed.Complete(
                new TestException("TEST_FAILED", "The test failed."),
                new CancellationToken(canceled: true)
            );
        }

        var run = Read()["run"]!;
        Assert.Equal("failed", (string)run["results"]![0]!["status"]!);
        Assert.Equal(1, (int)run["exitCode"]!);
    }

    [Fact]
    public async Task Does_not_exit_130_for_a_cancellation_the_user_did_not_ask_for()
    {
        await using (var failing = await StartAsync("shop > pays", 1))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var retry = await StartAsync("shop > pays", 2))
        {
            await retry.Screen.NavigateAsync("/");
            retry.Complete(new OperationCanceledException("an HTTP call timed out"));
        }

        var run = Read()["run"]!;
        Assert.Equal("failed", (string)run["status"]!);
        Assert.Equal(1, (int)run["exitCode"]!);
    }

    [Fact]
    public async Task Clears_the_interrupt_flag_when_a_rerun_replaces_the_interrupted_result()
    {
        await using (var interrupted = await StartAsync("shop > pays", 1))
        {
            await interrupted.Screen.NavigateAsync("/");
            interrupted.Complete(new OperationCanceledException(), new CancellationToken(canceled: true));
        }

        Assert.Equal(130, (int)Read()["run"]!["exitCode"]!);

        await using (var rerun = await StartAsync("shop > pays", 1))
        {
            await rerun.Screen.NavigateAsync("/");
            rerun.Complete();
        }

        var run = Read()["run"]!;
        Assert.Equal("passed", (string)run["status"]!);
        Assert.Equal(0, (int)run["exitCode"]!);
    }

    [Fact]
    public async Task Reads_a_cancellation_by_the_session_test_timeout_as_timed_out()
    {
        await using (
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = new ReportEngine().Handle,
                    TestTitle = "shop > slow",
                    BaseUrl = "http://127.0.0.1:4100",
                    ProjectRoot = ProjectRoot(),
                    ResultsDirectory = Results,
                    CacheEnabled = false,
                    Trace = new ResolvedRecording(RecordingMode.RetainOnFailure, RecordingSource.Target),
                    TestTimeout = TimeSpan.FromMilliseconds(100),
                }
            )
        )
        {
            var token = session.Context.CancellationToken;
            var timedOut = new TaskCompletionSource();
            using var registration = token.Register(() => timedOut.TrySetResult());
            await timedOut.Task.WaitAsync(TimeSpan.FromSeconds(30));
            session.Complete(new OperationCanceledException(token));
        }

        var run = Read()["run"]!;
        Assert.Equal("timed-out", (string)run["results"]![0]!["status"]!);
        Assert.Equal(1, (int)run["exitCode"]!);
    }

    [Fact]
    public async Task Does_not_exit_130_for_a_retry_that_timed_out()
    {
        await using (var failing = await StartAsync("shop > pays", 1))
        {
            await failing.Screen.NavigateAsync("/");
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var retry = await StartAsync("shop > pays", 2))
        {
            await retry.Screen.NavigateAsync("/");
            retry.Complete(new TestException("TEST_TIMEOUT", "too slow"));
        }

        var run = Read()["run"]!;
        Assert.Equal("timed-out", (string)run["results"]![0]!["status"]!);
        Assert.Equal(1, (int)run["exitCode"]!);
    }

    [Fact]
    public void Ignores_a_cleanup_error_of_an_attempt_whose_cleanup_completed()
    {
        var cleanup = ReportBuilders.Error() with { Category = "infrastructure", Phase = "cleanup" };
        var passed = ReportBuilders.Result(
            attempts: [ReportBuilders.Attempt(AttemptStatus.Passed, secondaryErrors: [cleanup])]
        );

        Assert.Equal((ReportRunStatus.Passed, 0), ReportFile.StatusOf([passed]));
    }

    [Fact]
    public async Task Asks_for_the_commit_once_per_project_root_however_many_sessions_ask_and_asks_again_after_a_failure()
    {
        var root = Path.Combine(_output, "project");
        var asked = 0;
        var info = new global::E2E.Reports.GitInfo("abc123", "main", false);
        Task<global::E2E.Reports.GitInfo?> Detect(string _)
        {
            Interlocked.Increment(ref asked);
            return Task.FromResult<global::E2E.Reports.GitInfo?>(info);
        }

        var all = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => Task.Run(() => ReportFile.DetectGit(root, Detect)))
        );

        Assert.All(all, found => Assert.Same(info, found));
        Assert.Equal(1, asked);

        var failing = Path.Combine(_output, "failing");
        var attempts = 0;
        Task<global::E2E.Reports.GitInfo?> Fail(string _) =>
            ++attempts == 1
                ? Task.FromException<global::E2E.Reports.GitInfo?>(new IOException("no git"))
                : Task.FromResult<global::E2E.Reports.GitInfo?>(info);

        await Assert.ThrowsAsync<IOException>(() => ReportFile.DetectGit(failing, Fail));
        Assert.Same(info, await ReportFile.DetectGit(failing, Fail));
        Assert.Equal(2, attempts);
    }

    [Fact]
    public void Reads_the_size_and_digest_of_an_artifact_from_its_file_and_trusts_only_a_log_to_hold_no_secret()
    {
        Directory.CreateDirectory(Path.Combine(Results, "t", "attempt-1"));
        File.WriteAllText(Path.Combine(Results, "t", "attempt-1", "screen.txt"), "abc");
        File.WriteAllBytes(Path.Combine(Results, "t", "attempt-1", "shot.png"), [1, 2]);

        var log = ReportWire.Artifact(new ReportArtifact("screen-0", "log", "t/attempt-1/screen.txt"), Results, null);
        var shot = ReportWire.Artifact(
            new ReportArtifact("shot-0", "screenshot", "t/attempt-1/shot.png"),
            Results,
            "step-3"
        );
        var gone = ReportWire.Artifact(new ReportArtifact("screen-1", "log", "t/attempt-1/missing.txt"), Results, null);

        Assert.Equal(("complete", 3L), ((string)log["redaction"]!, (long)log["size"]!));
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", (string)log["sha256"]!);
        Assert.Equal(
            ("incomplete", 2L, "step"),
            ((string)shot["redaction"]!, (long)shot["size"]!, (string)shot["producer"]!["kind"]!)
        );
        Assert.Equal("step-3", (string)shot["producer"]!["stepId"]!);
        Assert.Equal("incomplete", (string)gone["redaction"]!);
        Assert.Null(gone["path"]);
    }

    [Fact]
    public void Keeps_the_lists_of_a_result_within_the_schemas_counts_and_unique_where_it_asks()
    {
        var screen = new StepScreen
        {
            Nodes = 3,
            Since = 0,
            Changes = [.. Enumerable.Range(0, 20).Select(index => "added button " + index)],
        };
        var step = ReportBuilders.Step(screen: screen);
        var result = ReportBuilders.Result(
            id: new string('b', 64),
            attempts:
            [
                ReportBuilders.Attempt(
                    steps: [step],
                    appLog:
                    [
                        .. Enumerable
                            .Range(0, 400)
                            .Select(index => new AppLogRecord(
                                AppLogSource.Console,
                                AppLogLevel.Info,
                                "line " + index,
                                ReportBuilders.ReportAt
                            )),
                    ]
                ),
            ]
        ) with
        {
            Tags = ["smoke", "smoke"],
        };
        var report = new Report1Document(
            new ReportRun(
                Guid.CreateVersion7().ToString(),
                "1.0.0",
                [new ReportTarget("web", 0, "web", BuildReport.DescribeTarget(null), "test-app")],
                [result]
            )
        );

        var wire = ReportWire.Document(
            BuildReport.Build(
                new BuildReportOptions
                {
                    RunId = report.Run.Id,
                    StartedAt = ReportBuilders.ReportAt,
                    Status = ReportRunStatus.Passed,
                    ExitCode = 0,
                    Results = [result],
                    ReportTargets = report.Run.Targets,
                }
            ),
            "results"
        );

        ReportSchema.AssertValidReport(wire);
        Assert.Equal(
            12,
            wire["run"]!["results"]![0]!["attempts"]![0]!["steps"]![0]!["screen"]!["changes"]!.AsArray().Count
        );
    }

    [Fact]
    public void Cuts_text_at_the_schemas_bound_without_splitting_a_surrogate_pair()
    {
        // "😀" is two UTF-16 code units; a cut between them would leave a lone surrogate.
        var cut = ReportWire.Clip("a😀b", 2);

        Assert.Equal("a", cut);
        Assert.Equal("a😀", ReportWire.Clip("a😀b", 3));
        Assert.Equal("abc", ReportWire.Clip("abc", 3));

        // A lone surrogate cannot be written as JSON text; it reads as the replacement character, with a valid pair beside it kept.
        Assert.Equal("a\uFFFDb😀\uFFFD", ReportWire.Clip("a\uD800b😀\uDC00", 20));
    }

    private Task<E2ESession> StartAsync(
        string title,
        int attempt,
        RecordingMode mode = RecordingMode.RetainOnFailure,
        ResolvedConfig? config = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Config = config,
                EngineHandle = new ReportEngine().Handle,
                TestTitle = title,
                BaseUrl = "http://127.0.0.1:4100",
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ProjectRoot = ProjectRoot(),
                ResultsDirectory = Results,
                CacheEnabled = false,
                Trace = new ResolvedRecording(mode, RecordingSource.Target),
                Attempt = attempt,
            }
        );

    private static string ProjectRoot([CallerFilePath] string testFile = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(testFile))!;

    private sealed class ReportEngine
    {
        /// <summary>The handle of this engine.</summary>
        public EngineHandle Handle =>
            EngineManifest.DefineEngine(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Name = "document",
                    Version = "test",
                    Platform = "document",
                    Observe = (context, options) =>
                        Task.FromResult(
                            EngineHandleWrap.SnapshotOf(
                                new Observation
                                {
                                    Route = "/",
                                    Roots =
                                    [
                                        new SemanticNode(
                                            new NodeRef("root", ""),
                                            Role: "document",
                                            Children:
                                            [
                                                new SemanticNode(
                                                    new NodeRef("submit", ""),
                                                    Role: "button",
                                                    Name: "Submit"
                                                ),
                                            ]
                                        ),
                                    ],
                                }
                            )
                        ),
                    Locate = (expression, context) =>
                        Task.FromResult<IReadOnlyList<SemanticNode>>(
                            E2E.LocatorResolver.Resolve(
                                new Observation
                                {
                                    Route = "/",
                                    Roots =
                                    [
                                        new SemanticNode(
                                            new NodeRef("root", ""),
                                            Role: "document",
                                            Children:
                                            [
                                                new SemanticNode(
                                                    new NodeRef("submit", ""),
                                                    Role: "button",
                                                    Name: "Submit"
                                                ),
                                            ]
                                        ),
                                    ],
                                },
                                expression,
                                expression.IncludeHidden
                            )
                        ),
                    Perform = (nodeRef, action, context) => Task.CompletedTask,
                    Actions =
                    [
                        .. EngineActionKinds.Locator.Where(kind =>
                            kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                        ),
                    ],
                    Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
                }
            );
    }
}
