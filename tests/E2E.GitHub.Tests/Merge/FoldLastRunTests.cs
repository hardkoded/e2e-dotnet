// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using static E2E.GitHub.Tests.Fixtures;
using Folding = E2E.GitHub.Merge;

namespace E2E.GitHub.Tests.Merge;

/// <summary>
/// Upstream's <c>describe('foldLastRun')</c> (<c>packages/github/tests/unit/fold.test.ts</c>): a rerun folded into the run before it,
/// and what the page shows for each kind of test.
/// </summary>
public sealed class FoldLastRunTests
{
    private static readonly ReportAttempt FailedAttempt = Attempt(
        AttemptStatus.Failed,
        error: Error("ASSERTION_FAILED", "no cart")
    );

    private static readonly ReportAttempt InterruptedAttempt = Attempt(
        AttemptStatus.Interrupted,
        error: new ReportError
        {
            Category = ErrorCategory.Interrupted,
            Code = "INTERRUPTED",
            Message = "run interrupted in phase test",
        }
    );

    private static readonly SkipInfo LeftOut = new()
    {
        Cause = SkipCause.Filtered,
        Reason = "did not fail in the last run",
    };

    private static SkipInfo Grepped => new() { Cause = SkipCause.Filtered, Reason = "title does not match --grep" };

    private static readonly Report FirstPass = ReportOf(
        ReportRunStatus.Failed,
        [
            Result("steady", ResultStatus.Passed, attempts: [Attempt(durationMs: 500)]),
            Result("recovers", ResultStatus.Failed, attempts: [FailedAttempt, FailedAttempt]),
            Result("still broken", ResultStatus.Failed, attempts: [FailedAttempt]),
            Result(
                "never wanted",
                ResultStatus.Skipped,
                skip: new SkipInfo { Cause = SkipCause.Explicit, Reason = "later" }
            ),
        ],
        durationMs: 2_000
    );

    private static readonly Report Rerun = ReportOf(
        ReportRunStatus.Failed,
        [
            Result("steady", ResultStatus.Skipped, selected: false, skip: LeftOut),
            Result("recovers", ResultStatus.Passed, attempts: [Attempt(durationMs: 900)]),
            Result("still broken", ResultStatus.Failed, attempts: [FailedAttempt]),
            Result("never wanted", ResultStatus.Skipped, selected: false, skip: LeftOut),
            Result("new since", ResultStatus.Passed, attempts: [Attempt()]),
        ],
        durationMs: 1_000
    );

    private static Dictionary<string, ReportResult> ByTitle(Report document)
    {
        var entries = new Dictionary<string, ReportResult>(StringComparer.Ordinal);
        foreach (var entry in document.Run.Results)
        {
            entries[$"{entry.TitlePath[0]}#{entry.Repeat}"] = entry;
        }

        return entries;
    }

    private const string MemberTestId = "tests/example.e2e.ts::wizard::step%20one";

    private static readonly SkipInfo Parked = new()
    {
        Cause = SkipCause.Filtered,
        Reason = "title does not match --grep",
    };

    /// <summary>A serial group of one member, with one attempt in the given state.</summary>
    private static ReportSerialGroup SerialGroup(string id, string memberTestId, AttemptStatus status)
    {
        var failed = status == AttemptStatus.Failed;
        var error = failed
            ? new ReportError
            {
                Category = ErrorCategory.Test,
                Code = "ASSERTION_FAILED",
                Message = "step one broke",
            }
            : null;
        var started = new DateTimeOffset(2026, 7, 24, 12, 0, 0, TimeSpan.Zero);
        return new ReportSerialGroup
        {
            Id = id,
            SerialId = "wizard",
            File = "tests/example.e2e.ts",
            Source = new ReportSource
            {
                File = "tests/example.e2e.ts",
                Line = 1,
                Column = 1,
            },
            TitlePath = ["wizard"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = [memberTestId],
            Status = failed ? ResultStatus.Failed : ResultStatus.Passed,
            Attempts =
            [
                new ReportSerialAttempt
                {
                    Id = $"{id}:attempt",
                    Index = 0,
                    Status = status,
                    StartedAt = started,
                    DurationMs = 700,
                    Cleanup = AttemptCleanup.Complete,
                    Error = error,
                    Members =
                    [
                        new ReportSerialMember
                        {
                            Id = $"{id}:member",
                            Index = 0,
                            TestId = memberTestId,
                            Status = status,
                            StartedAt = started,
                            DurationMs = 700,
                            Error = error,
                        },
                    ],
                },
            ],
        };
    }

    private static ReportResult Member(
        ResultStatus status,
        string? group,
        int repeat = 0,
        SkipInfo? skip = null,
        bool selected = true
    ) =>
        Result(
            "wizard",
            status,
            titlePath: ["wizard", "step one"],
            serialGroupId: group,
            repeat: repeat,
            skip: skip,
            selected: selected
        );

    private static Report Failed(IReadOnlyList<ReportResult> results, IReadOnlyList<ReportSerialGroup> groups) =>
        ReportOf(ReportRunStatus.Failed, results, serialGroups: groups);

    private static Report Passed(IReadOnlyList<ReportResult> results, IReadOnlyList<ReportSerialGroup> groups) =>
        ReportOf(results: results, serialGroups: groups);

    private static string Page(Report document) => MarkdownReport.RenderMarkdownReport(document);

    [Fact]
    public void Leaves_the_rerun_as_it_is_when_the_run_before_was_an_exploration()
    {
        var explored = ReportOf(
            ReportRunStatus.Failed,
            [Result("Explore checkout", ResultStatus.Failed, attempts: [FailedAttempt])],
            explore: new ReportExplore(
                "Explore checkout",
                new ExploreBudgets(8, TimeSpan.FromMilliseconds(600_000)),
                ReportExploreEnded.Finished,
                [],
                [],
                null
            )
        );
        Assert.Same(Rerun, Folding.FoldLastRun(Rerun, explored));
    }

    [Fact]
    public void Carries_the_tests_the_rerun_left_out_marks_a_recovered_test_flaky_with_both_runs_attempts_and_keeps_a_still_failing_one_failed()
    {
        var folded = Folding.FoldLastRun(Rerun, FirstPass);
        var entries = ByTitle(folded);
        Assert.Equal(ResultStatus.Passed, entries["steady#0"].Status);
        Assert.True(entries["steady#0"].Selected);
        Assert.Single(entries["steady#0"].Attempts);
        Assert.Equal(ResultStatus.Flaky, entries["recovers#0"].Status);
        Assert.True(entries["recovers#0"].Selected);
        Assert.Equal(
            [AttemptStatus.Failed, AttemptStatus.Failed, AttemptStatus.Passed],
            entries["recovers#0"].Attempts.Select(entry => entry.Status)
        );
        Assert.Equal(ResultStatus.Failed, entries["still broken#0"].Status);
        Assert.Equal(2, entries["still broken#0"].Attempts.Count);

        // An explicit skip stays what the run before said it was; a test the run before never had is the rerun's.
        Assert.Equal(ResultStatus.Skipped, entries["never wanted#0"].Status);
        Assert.Equal(SkipCause.Explicit, entries["never wanted#0"].Skip!.Cause);
        Assert.Equal(ResultStatus.Passed, entries["new since#0"].Status);
        Assert.True(entries["new since#0"].Selected);
        Assert.Equal(
            new ReportSummary
            {
                Discovered = 5,
                Selected = 5,
                Executed = 4,
                Passed = 2,
                Flaky = 1,
                Failed = 1,
                Interrupted = 0,
                Skipped = 1,
            },
            folded.Run.Summary
        );

        Assert.Equal(ReportRunStatus.Failed, folded.Run.Status);
        Assert.Equal(FirstPass.Run.StartedAt, folded.Run.StartedAt);
        Assert.Equal(Rerun.Run.FinishedAt, folded.Run.FinishedAt);
        Assert.Contains("· 3.0s ·", Page(folded));
    }

    [Fact]
    public void Adds_the_wall_time_of_an_older_saved_run_to_the_rerun_duration()
    {
        var saved = ReportOf(
            ReportRunStatus.Failed,
            durationMs: null,
            finishedAt: new DateTimeOffset(2026, 7, 24, 12, 0, 7, TimeSpan.Zero)
        );
        Assert.Contains("· 8.0s ·", Page(Folding.FoldLastRun(Rerun, saved)));
    }

    [Fact]
    public void Folds_the_repeats_a_plain_rerun_ran_once_into_its_one_result_and_carries_the_repeats_of_a_test_it_left_out()
    {
        var before = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("wobbly", ResultStatus.Passed, attempts: [Attempt()], repeat: 0),
                Result("wobbly", ResultStatus.Failed, attempts: [FailedAttempt], repeat: 1),
                Result("wobbly", ResultStatus.Failed, attempts: [FailedAttempt], repeat: 2),
                Result("solid", ResultStatus.Passed, attempts: [Attempt()], repeat: 0),
                Result("solid", ResultStatus.Passed, attempts: [Attempt()], repeat: 1),
            ]
        );
        var once = ReportOf(
            results:
            [
                Result("wobbly", ResultStatus.Passed, attempts: [Attempt()]),
                Result("solid", ResultStatus.Skipped, selected: false, skip: LeftOut),
            ]
        );
        var folded = Folding.FoldLastRun(once, before);
        var entries = ByTitle(folded);
        Assert.Equal(3, folded.Run.Results.Count);
        Assert.Equal(ResultStatus.Flaky, entries["wobbly#0"].Status);
        Assert.Equal(
            [AttemptStatus.Passed, AttemptStatus.Failed, AttemptStatus.Failed, AttemptStatus.Passed],
            entries["wobbly#0"].Attempts.Select(entry => entry.Status)
        );
        Assert.False(entries.ContainsKey("wobbly#1"));
        Assert.Equal(ResultStatus.Passed, entries["solid#0"].Status);
        Assert.True(entries["solid#0"].Selected);
        Assert.Equal(ResultStatus.Passed, entries["solid#1"].Status);
        Assert.True(entries["solid#1"].Selected);
        Assert.Equal(3, folded.Run.Summary.Discovered);
        Assert.Equal(2, folded.Run.Summary.Passed);
        Assert.Equal(1, folded.Run.Summary.Flaky);
        Assert.Equal(0, folded.Run.Summary.Failed);
        Assert.Equal(ReportRunStatus.Passed, folded.Run.Status);
    }

    [Fact]
    public void Joins_a_rerun_serial_group_s_attempts_to_the_run_before_s_so_a_member_that_passed_after_failing_shows_its_failure()
    {
        var before = Failed(
            [Member(ResultStatus.Failed, "g1")],
            [SerialGroup("g1", MemberTestId, AttemptStatus.Failed)]
        );
        var after = Passed(
            [Member(ResultStatus.Passed, "g1")],
            [SerialGroup("g1", MemberTestId, AttemptStatus.Passed)]
        );
        var folded = Folding.FoldLastRun(after, before);
        Assert.Single(folded.Run.SerialGroups);
        Assert.Equal(
            [(0, AttemptStatus.Failed), (1, AttemptStatus.Passed)],
            folded.Run.SerialGroups[0].Attempts.Select(entry => (entry.Index, entry.Status))
        );
        Assert.Equal(ResultStatus.Flaky, folded.Run.Results[0].Status);
        var page = Page(folded);
        Assert.Contains("1 flaky test passed on a retry", page, StringComparison.Ordinal);
        Assert.Contains("step one broke", page, StringComparison.Ordinal);

        // A group of a repeat the rerun never had stays beside the rerun's.
        var twoGroups = Folding.FoldLastRun(
            after,
            before with
            {
                Run = before.Run with
                {
                    SerialGroups = [.. before.Run.SerialGroups, SerialGroup("g2", MemberTestId, AttemptStatus.Passed)],
                },
            }
        );
        Assert.Equal(["g2", "g1"], twoGroups.Run.SerialGroups.Select(group => group.Id));
    }

    [Fact]
    public void Turns_the_page_red_when_a_filter_kept_a_failed_test_out_of_the_rerun_since_the_page_lists_that_failure()
    {
        var before = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("A", ResultStatus.Failed, attempts: [FailedAttempt]),
                Result("B", ResultStatus.Failed, attempts: [FailedAttempt]),
            ]
        );
        var onlyB = ReportOf(
            results:
            [
                Result("A", ResultStatus.Skipped, selected: false, skip: Grepped),
                Result("B", ResultStatus.Passed, attempts: [Attempt()]),
            ]
        );
        var folded = Folding.FoldLastRun(onlyB, before);
        Assert.Equal(ResultStatus.Failed, ByTitle(folded)["A#0"].Status);
        Assert.True(ByTitle(folded)["A#0"].Selected);
        Assert.Equal(ResultStatus.Flaky, ByTitle(folded)["B#0"].Status);
        Assert.Equal(ReportRunStatus.Failed, folded.Run.Status);
        Assert.Equal(1, folded.Run.ExitCode);
        Assert.Contains("### 🔴 e2e: 1 failed, 1 flaky", Page(folded), StringComparison.Ordinal);
    }

    [Fact]
    public void Counts_an_interrupted_test_apart_from_failures_one_that_passes_on_the_rerun_is_not_flaky_and_a_carried_one_keeps_the_page_from_reading_green()
    {
        var before = ReportOf(
            ReportRunStatus.Interrupted,
            [
                Result("A", ResultStatus.Interrupted, attempts: [InterruptedAttempt]),
                Result("B", ResultStatus.Interrupted, attempts: [InterruptedAttempt]),
            ]
        );
        var onlyA = ReportOf(
            results:
            [
                Result("A", ResultStatus.Passed, attempts: [Attempt()]),
                Result("B", ResultStatus.Skipped, selected: false, skip: Grepped),
            ]
        );
        var folded = Folding.FoldLastRun(onlyA, before);
        Assert.Equal(ResultStatus.Passed, ByTitle(folded)["A#0"].Status);
        Assert.Equal(ResultStatus.Interrupted, ByTitle(folded)["B#0"].Status);
        Assert.True(ByTitle(folded)["B#0"].Selected);
        Assert.Equal(
            new ReportSummary
            {
                Discovered = 2,
                Selected = 2,
                Executed = 2,
                Passed = 1,
                Failed = 0,
                Interrupted = 1,
                Flaky = 0,
                Skipped = 0,
            },
            folded.Run.Summary
        );
        Assert.Equal(ReportRunStatus.Passed, folded.Run.Status);
        Assert.Contains("### ⏹️ e2e: 1 interrupted, 1 passed", Page(folded), StringComparison.Ordinal);

        // The runner carries B, still owed; a carried interrupted test reached no verdict, so it does not red the page.
        var carryingB = ReportOf(
            results: onlyA.Run.Results,
            carried: new ReportCarried { Results = [before.Run.Results[1]] }
        );
        var foldedCarried = Folding.FoldLastRun(carryingB, before);
        Assert.Equal(ResultStatus.Interrupted, ByTitle(foldedCarried)["B#0"].Status);
        Assert.True(ByTitle(foldedCarried)["B#0"].Selected);
        Assert.Equal(ReportRunStatus.Passed, foldedCarried.Run.Status);
        Assert.Equal(0, foldedCarried.Run.ExitCode);
        Assert.Contains("### ⏹️ e2e: 1 interrupted, 1 passed", Page(foldedCarried), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_first_pass_s_failure_when_the_rerun_of_that_test_is_interrupted()
    {
        var before = ReportOf(ReportRunStatus.Failed, [Result("A", ResultStatus.Failed, attempts: [FailedAttempt])]);
        var cut = ReportOf(
            ReportRunStatus.Interrupted,
            [Result("A", ResultStatus.Interrupted, attempts: [InterruptedAttempt])]
        );
        var folded = Folding.FoldLastRun(cut, before);
        Assert.Equal(ResultStatus.Failed, ByTitle(folded)["A#0"].Status);
        Assert.Equal(1, folded.Run.Summary.Failed);
        Assert.Equal(0, folded.Run.Summary.Interrupted);
        Assert.Contains("### 🔴 e2e: 1 failed", Page(folded), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_page_red_while_the_rerun_carries_a_hook_failure_or_a_failed_test_it_did_not_run_again_with_their_evidence()
    {
        var hook = new ReportError
        {
            Category = ErrorCategory.Test,
            Code = "HOOK_FAILED",
            Message = "afterAll failed: teardown broke",
            Phase = ErrorPhase.AfterAll,
            ScopeId = "file",
            Scope = new HookScope
            {
                File = "tests/a.e2e.ts",
                TargetId = "web",
                TitlePath = [],
            },
        };
        var evidence = Attempt(artifacts: [ArtifactKind.Screenshot]);
        var inHookScope = Result("A", ResultStatus.Passed, file: "tests/a.e2e.ts", attempts: [evidence]);
        var before = ReportOf(
            ReportRunStatus.Failed,
            [inHookScope, Result("B", ResultStatus.Failed, attempts: [FailedAttempt])],
            errors: [hook]
        );
        var onlyB = ReportOf(
            results:
            [
                Result("A", ResultStatus.Skipped, file: "tests/a.e2e.ts", selected: false, skip: Grepped),
                Result("B", ResultStatus.Passed, attempts: [Attempt()]),
            ],
            carried: new ReportCarried { Results = [inHookScope], Errors = [hook] }
        );
        var folded = Folding.FoldLastRun(onlyB, before);
        Assert.Same(inHookScope, ByTitle(folded)["A#0"]);
        Assert.Equal(ResultStatus.Flaky, ByTitle(folded)["B#0"].Status);
        Assert.Equal([hook], folded.Run.Errors);
        Assert.Equal(ReportRunStatus.Failed, folded.Run.Status);
        Assert.Equal(1, folded.Run.ExitCode);
        var page = Page(folded);
        Assert.Contains("### 🔴 e2e: 1 flaky, 1 passed", page, StringComparison.Ordinal);
        Assert.Contains("HOOK_FAILED", page, StringComparison.Ordinal);

        // A carried test that failed reds the page on its own.
        var carriedFailure = Result("C", ResultStatus.Failed, attempts: [FailedAttempt]);
        var withFailure = ReportOf(
            results:
            [
                Result("C", ResultStatus.Skipped, selected: false, skip: LeftOut),
                Result("B", ResultStatus.Passed, attempts: [Attempt()]),
            ],
            carried: new ReportCarried { Results = [carriedFailure] }
        );
        Assert.Equal(
            ReportRunStatus.Failed,
            Folding
                .FoldLastRun(
                    withFailure,
                    ReportOf(results: [Result("B", ResultStatus.Skipped, selected: false, skip: LeftOut)])
                )
                .Run.Status
        );

        // So does one the failure limit stopped before it ever ran.
        var neverRan = Result(
            "D",
            ResultStatus.Skipped,
            skip: new SkipInfo
            {
                Cause = SkipCause.FailureLimit,
                Reason = "run stopped after 1 failure (--max-failures 1)",
            }
        );
        var withLimit = ReportOf(
            results:
            [
                Result("D", ResultStatus.Skipped, selected: false, skip: LeftOut),
                Result("B", ResultStatus.Passed, attempts: [Attempt()]),
            ],
            carried: new ReportCarried { Results = [neverRan] }
        );
        var limited = Folding
            .FoldLastRun(
                withLimit,
                ReportOf(results: [Result("B", ResultStatus.Skipped, selected: false, skip: LeftOut)])
            )
            .Run;
        Assert.Equal(ReportRunStatus.Failed, limited.Status);
        Assert.Equal(1, limited.ExitCode);
    }

    [Fact]
    public void Reads_a_test_the_run_before_carried_by_the_row_it_carried_so_a_rerun_that_runs_it_at_last_folds_in_its_first_failure()
    {
        var firstFailure = Result("A", ResultStatus.Failed, attempts: [FailedAttempt]);
        var narrowed = ReportOf(
            results:
            [
                Result("A", ResultStatus.Skipped, selected: false, skip: Grepped),
                Result("B", ResultStatus.Passed, attempts: [Attempt()]),
            ],
            carried: new ReportCarried { Results = [firstFailure] }
        );
        var atLast = ReportOf(
            results:
            [
                Result("A", ResultStatus.Passed, attempts: [Attempt()]),
                Result("B", ResultStatus.Skipped, selected: false, skip: LeftOut),
            ]
        );
        var folded = Folding.FoldLastRun(atLast, narrowed);
        Assert.Equal(ResultStatus.Flaky, ByTitle(folded)["A#0"].Status);
        Assert.Equal(
            [AttemptStatus.Failed, AttemptStatus.Passed],
            ByTitle(folded)["A#0"].Attempts.Select(entry => entry.Status)
        );
        Assert.Equal(ResultStatus.Passed, ByTitle(folded)["B#0"].Status);
        Assert.True(ByTitle(folded)["B#0"].Selected);
        Assert.Equal(ReportRunStatus.Passed, folded.Run.Status);
    }

    [Fact]
    public void Shows_a_carried_serial_member_s_group_where_its_attempts_live()
    {
        var member = Member(ResultStatus.Failed, "g1");
        var group = SerialGroup("g1", MemberTestId, AttemptStatus.Failed);
        var narrowed = ReportOf(
            results: [member with { Status = ResultStatus.Skipped, Selected = false, Skip = Parked }],
            carried: new ReportCarried { Results = [member], SerialGroups = [group] }
        );
        var folded = Folding.FoldLastRun(
            narrowed,
            ReportOf(results: [member with { Status = ResultStatus.Skipped, Selected = false, Skip = LeftOut }])
        );
        Assert.Equal([group], folded.Run.SerialGroups);
        Assert.Equal(ReportRunStatus.Failed, folded.Run.Status);
        Assert.Contains("step one broke", Page(folded), StringComparison.Ordinal);
    }

    [Fact]
    public void Keeps_the_filters_and_the_change_of_the_run_before_beside_the_tests_its_filters_left_out_since_a_last_failed_rerun_runs_no_filter()
    {
        const string Base = "0123456789abcdef0123456789abcdef01234567";
        var before = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("alpha", ResultStatus.Failed, attempts: [FailedAttempt]),
                Result("beta", ResultStatus.Passed, attempts: [Attempt()]),
                Result(
                    "gamma",
                    ResultStatus.Skipped,
                    selected: false,
                    skip: new SkipInfo
                    {
                        Cause = SkipCause.Filtered,
                        Reason = "Jev: 5% likely affected",
                        Filter = "jev",
                    }
                ),
            ],
            filters:
            [
                new ReportFilter
                {
                    Name = "jev",
                    Candidates = 3,
                    Excluded = 1,
                },
            ],
            changes: new ReportChanges { Base = Base, Files = 4 }
        );
        var lastFailed = ReportOf(
            results:
            [
                Result("alpha", ResultStatus.Passed, attempts: [Attempt()]),
                Result("beta", ResultStatus.Skipped, selected: false, skip: LeftOut),
                Result("gamma", ResultStatus.Skipped, selected: false, skip: LeftOut),
            ],
            changes: new ReportChanges { Skipped = "--last-failed" }
        );
        var folded = Folding.FoldLastRun(lastFailed, before);
        Assert.Same(before.Run.Filters, folded.Run.Filters);
        Assert.Same(before.Run.Changes, folded.Run.Changes);
        Assert.False(ByTitle(folded)["gamma#0"].Selected);
        Assert.Equal("jev", ByTitle(folded)["gamma#0"].Skip!.Filter);
        var page = Page(folded);
        Assert.Contains(", 1 left out by filters\n", page, StringComparison.Ordinal);
        Assert.Contains("**Filter** `jev` kept 2 of 3 tests, left out 1\n", page, StringComparison.Ordinal);

        // A first pass that ran no filter folds to no run.filters and no run.changes, not even the rerun's `--last-failed` record.
        var unfiltered = Folding.FoldLastRun(
            lastFailed,
            ReportOf(ReportRunStatus.Failed, [.. before.Run.Results.Take(2)])
        );
        Assert.Null(unfiltered.Run.Filters);
        Assert.Null(unfiltered.Run.Changes);
    }

    [Fact]
    public void Counts_only_the_tests_still_left_out_on_the_page_when_the_rerun_ran_one_the_run_before_s_filter_left_out()
    {
        var before = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("sign in", ResultStatus.Failed, attempts: [FailedAttempt]),
                Result(
                    "member b",
                    ResultStatus.Skipped,
                    selected: false,
                    skip: new SkipInfo
                    {
                        Cause = SkipCause.Filtered,
                        Reason = "unaffected",
                        Filter = "pages",
                    }
                ),
                Result("guest page", ResultStatus.Passed, attempts: [Attempt()]),
            ],
            filters:
            [
                new ReportFilter
                {
                    Name = "pages",
                    Candidates = 2,
                    Excluded = 1,
                },
            ],
            changes: new ReportChanges { Base = "0123456789abcdef0123456789abcdef01234567", Files = 2 }
        );
        var lastFailed = ReportOf(
            results:
            [
                Result("sign in", ResultStatus.Passed, attempts: [Attempt()]),
                Result("member b", ResultStatus.Passed, attempts: [Attempt()]),
                Result("guest page", ResultStatus.Skipped, selected: false, skip: LeftOut),
            ],
            changes: new ReportChanges { Skipped = "--last-failed" }
        );
        var folded = Folding.FoldLastRun(lastFailed, before);
        Assert.True(ByTitle(folded)["member b#0"].Selected);
        Assert.Equal(ResultStatus.Passed, ByTitle(folded)["member b#0"].Status);
        var page = Page(folded);
        Assert.Contains("**Filter** `pages` kept all 2 tests\n", page, StringComparison.Ordinal);
        Assert.DoesNotContain("left out by filters", page, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SkipCause.Explicit)]
    [InlineData(SkipCause.Fixme)]
    public void Counts_a_serial_member_executed_when_its_body_ran_in_any_group_attempt_one_that_skipped_itself_cause_included(
        SkipCause cause
    )
    {
        string[] titles = ["one", "two", "three"];
        var memberIds = titles.Select(title => $"tests/example.e2e.ts::wizard::{title}").ToList();
        var blocked = new SkipInfo
        {
            Cause = SkipCause.SerialPredecessorFailed,
            Reason = "member 0 failed in this group attempt",
        };
        var selfSkip = new SkipInfo { Cause = cause, Reason = "not here" };

        // "failed", "skipped" (blocked by a predecessor), or "self-skipped".
        Report Run(params string[] statuses)
        {
            var group = SerialGroup("g1", memberIds[0], AttemptStatus.Failed);
            var members = statuses
                .Select(
                    (status, index) =>
                        group.Attempts[0].Members[0] with
                        {
                            Id = $"g1:member:{index}",
                            Index = index,
                            TestId = memberIds[index],
                            Status = status == "failed" ? AttemptStatus.Failed : AttemptStatus.Skipped,
                            Error = status == "failed" ? group.Attempts[0].Members[0].Error : null,
                            Skip = status switch
                            {
                                "failed" => null,
                                "self-skipped" => selfSkip,
                                _ => blocked,
                            },
                        }
                )
                .ToList();
            return ReportOf(
                ReportRunStatus.Failed,
                [
                    .. statuses.Select(
                        (status, index) =>
                            Result(
                                "wizard",
                                status == "failed" ? ResultStatus.Failed : ResultStatus.Skipped,
                                titlePath: ["wizard", titles[index]],
                                serialGroupId: "g1",
                                skip: members[index].Skip
                            )
                    ),
                ],
                serialGroups:
                [
                    group with
                    {
                        MemberTestIds = memberIds,
                        Attempts = [group.Attempts[0] with { Members = members }],
                    },
                ]
            );
        }

        var folded = Folding.FoldLastRun(Run("self-skipped", "failed", "skipped"), Run("failed", "skipped", "skipped"));

        // One ran in both runs and skipped itself in the rerun, two ran in the rerun, three never started.
        Assert.Equal(3, folded.Run.Summary.Selected);
        Assert.Equal(2, folded.Run.Summary.Executed);
        Assert.Equal(1, folded.Run.Summary.Failed);
        Assert.Equal(2, folded.Run.Summary.Skipped);

        // Two ran only in the rerun, where it skipped itself.
        var selfSkippedOnly = Folding.FoldLastRun(
            Run("failed", "self-skipped", "skipped"),
            Run("failed", "skipped", "skipped")
        );
        Assert.Equal(3, selfSkippedOnly.Run.Summary.Selected);
        Assert.Equal(2, selfSkippedOnly.Run.Summary.Executed);
        Assert.Equal(1, selfSkippedOnly.Run.Summary.Failed);
        Assert.Equal(2, selfSkippedOnly.Run.Summary.Skipped);
    }

    [Fact]
    public void Leaves_the_rerun_alone_when_the_run_before_is_another_projects()
    {
        var other = ReportOf(ReportRunStatus.Failed, FirstPass.Run.Results, projectId: "dev.example.other");
        Assert.Same(Rerun, Folding.FoldLastRun(Rerun, other));
    }

    [Fact]
    public void Keeps_a_test_flaky_when_it_passes_again_after_a_run_that_was_already_flaky()
    {
        var before = ReportOf(results: [Result("wobbly", ResultStatus.Flaky, attempts: [FailedAttempt, Attempt()])]);
        var again = ReportOf(results: [Result("wobbly", ResultStatus.Passed, attempts: [Attempt()])]);
        var folded = ByTitle(Folding.FoldLastRun(again, before))["wobbly#0"];
        Assert.Equal(ResultStatus.Flaky, folded.Status);
        Assert.Equal(
            [(AttemptStatus.Failed, 0), (AttemptStatus.Passed, 1), (AttemptStatus.Passed, 2)],
            folded.Attempts.Select(entry => (entry.Status, entry.Index))
        );
    }

    [Fact]
    public void Keeps_every_attempt_of_a_test_the_run_before_holds_a_result_for_over_the_last_result_the_rerun_carries_for_it()
    {
        // A fold of two runs that both failed `owed`, then a rerun another filter kept it out of.
        var history = ReportOf(
            ReportRunStatus.Failed,
            [Result("owed", ResultStatus.Failed, attempts: [FailedAttempt, FailedAttempt])]
        );
        var carriedRow = Result("owed", ResultStatus.Failed, attempts: [FailedAttempt]);
        var leftOutRerun = ReportOf(
            ReportRunStatus.Failed,
            [Result("owed", ResultStatus.Skipped, selected: false, skip: Parked)],
            carried: new ReportCarried { Results = [carriedRow] }
        );
        var folded = Folding.FoldLastRun(leftOutRerun, history);
        Assert.Equal(2, ByTitle(folded)["owed#0"].Attempts.Count);

        // And the next fold reads that row over the carried one too.
        var passes = ReportOf(results: [Result("owed", ResultStatus.Passed, attempts: [Attempt()])]);
        var next = ByTitle(Folding.FoldLastRun(passes, folded))["owed#0"];
        Assert.Equal(ResultStatus.Flaky, next.Status);
        Assert.Equal(3, next.Attempts.Count);
    }

    [Fact]
    public void Folds_the_group_of_a_serial_member_s_further_repeat_into_the_group_of_the_result_a_plain_rerun_ran()
    {
        var firstMember = Member(ResultStatus.Passed, "g0");
        var before = Failed(
            [firstMember, Member(ResultStatus.Failed, "g1", repeat: 1)],
            [
                SerialGroup("g0", firstMember.TestId, AttemptStatus.Passed),
                SerialGroup("g1", firstMember.TestId, AttemptStatus.Failed) with
                {
                    Repeat = 1,
                },
            ]
        );
        var again = Passed(
            [Member(ResultStatus.Passed, "g0")],
            [SerialGroup("g0", firstMember.TestId, AttemptStatus.Passed)]
        );
        var folded = Folding.FoldLastRun(again, before);
        var group = Assert.Single(folded.Run.SerialGroups);
        Assert.Equal("g0", group.Id);
        Assert.Equal(
            [AttemptStatus.Passed, AttemptStatus.Failed, AttemptStatus.Passed],
            group.Attempts.Select(entry => entry.Status)
        );
        var row = Assert.Single(folded.Run.Results);
        Assert.Equal((0, ResultStatus.Flaky, "g0"), (row.Repeat, row.Status, row.SerialGroupId));
    }

    [Fact]
    public void Keeps_the_earlier_verdict_and_serial_group_of_a_test_the_rerun_never_reached_so_a_later_pass_is_flaky()
    {
        var first = Member(ResultStatus.Failed, "g1");
        var failedRun = Failed([first], [SerialGroup("g1", first.TestId, AttemptStatus.Failed)]);

        // A failure limit stopped the rerun before the group started: the member was never reached and names no group.
        var stopped = ReportOf(
            ReportRunStatus.Failed,
            [
                Member(
                    ResultStatus.Skipped,
                    null,
                    skip: new SkipInfo
                    {
                        Cause = SkipCause.FailureLimit,
                        Reason = "the run stopped at --max-failures 1",
                    }
                ),
            ]
        );
        var unreached = Folding.FoldLastRun(stopped, failedRun);
        var row = Assert.Single(unreached.Run.Results);
        Assert.Equal((ResultStatus.Failed, "g1"), (row.Status, row.SerialGroupId));
        Assert.Equal(1, unreached.Run.Summary.Executed);
        Assert.Equal(1, unreached.Run.Summary.Failed);
        var passes = Passed(
            [Member(ResultStatus.Passed, "g1")],
            [SerialGroup("g1", first.TestId, AttemptStatus.Passed)]
        );
        Assert.Equal(
            [ResultStatus.Flaky],
            Folding.FoldLastRun(passes, unreached).Run.Results.Select(entry => entry.Status)
        );
    }

    [Fact]
    public void Keeps_the_flaky_verdict_when_a_standalone_test_becomes_serial_and_its_earlier_attempt_cannot_be_folded()
    {
        var standalone = ReportOf(
            ReportRunStatus.Failed,
            [Result("wizard", ResultStatus.Failed, titlePath: ["wizard", "step one"], attempts: [FailedAttempt])]
        );
        var nowSerial = Member(ResultStatus.Passed, "g1");
        var again = Passed([nowSerial], [SerialGroup("g1", nowSerial.TestId, AttemptStatus.Passed)]);
        var folded = Folding.FoldLastRun(again, standalone);
        var row = Assert.Single(folded.Run.Results);
        Assert.Equal((ResultStatus.Flaky, 0, "g1"), (row.Status, row.Attempts.Count, row.SerialGroupId));
        Assert.Single(folded.Run.SerialGroups[0].Attempts);
    }

    [Fact]
    public void Partial_Counts_a_row_an_older_report_wrote_without_selected_as_selected_the_way_the_page_reads_it()
    {
        // Partial: the public record always has a value, so a missing `selected` is its default (true), not an absent field.
        var older = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("steady", ResultStatus.Passed, attempts: [Attempt()]),
                Result("broken", ResultStatus.Failed, attempts: [FailedAttempt]),
            ]
        );
        var again = ReportOf(
            results:
            [
                Result("steady", ResultStatus.Skipped, selected: false, skip: LeftOut),
                Result("broken", ResultStatus.Passed, attempts: [Attempt()]),
            ]
        );
        var summary = Folding.FoldLastRun(again, older).Run.Summary;
        Assert.Equal(2, summary.Selected);
        Assert.Equal(1, summary.Passed);
        Assert.Equal(1, summary.Flaky);
    }

    [Fact]
    public void Keeps_no_skip_on_a_row_whose_kept_verdict_is_not_skipped_and_keeps_an_earlier_pass_of_a_test_the_rerun_never_reached()
    {
        var limit = new SkipInfo { Cause = SkipCause.FailureLimit, Reason = "the run stopped at --max-failures 1" };
        var before = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("broken", ResultStatus.Failed, attempts: [FailedAttempt]),
                Result("steady", ResultStatus.Passed, attempts: [Attempt()]),
            ]
        );
        var stopped = ReportOf(
            ReportRunStatus.Failed,
            [Result("broken", ResultStatus.Skipped, skip: limit), Result("steady", ResultStatus.Skipped, skip: limit)]
        );
        var folded = Folding.FoldLastRun(stopped, before);
        Assert.Equal(
            [("broken", ResultStatus.Failed, (SkipInfo?)null), ("steady", ResultStatus.Passed, null)],
            folded.Run.Results.Select(entry => (entry.TitlePath[0], entry.Status, entry.Skip))
        );

        // A row the rerun did reach and skip keeps its skip.
        var parked = new SkipInfo { Cause = SkipCause.Explicit, Reason = "later" };
        var reached = ReportOf(results: [Result("steady", ResultStatus.Skipped, skip: parked)]);
        Assert.Equal(
            parked,
            Folding.FoldLastRun(reached, before).Run.Results.Single(entry => entry.TitlePath[0] == "steady").Skip
        );
    }

    [Fact]
    public void Gives_a_failed_test_that_became_a_test_todo_none_of_its_earlier_attempts()
    {
        var before = ReportOf(
            ReportRunStatus.Failed,
            [Result("later", ResultStatus.Failed, attempts: [FailedAttempt])]
        );
        var todo = new SkipInfo { Cause = SkipCause.Todo, Reason = "todo" };
        var again = ReportOf(results: [Result("later", ResultStatus.Skipped, skip: todo, attempts: [])]);
        var folded = ByTitle(Folding.FoldLastRun(again, before))["later#0"];
        Assert.Equal(ResultStatus.Skipped, folded.Status);
        Assert.Equal(todo, folded.Skip);
        Assert.Empty(folded.Attempts);
    }

    [Fact]
    public void Takes_the_shard_from_the_run_that_chose_the_tests_and_none_when_it_was_not_sharded()
    {
        var whole = ReportOf(
            ReportRunStatus.Failed,
            [Result("owed", ResultStatus.Failed, attempts: [FailedAttempt])]
        );
        var sharded = Rerun with { Run = Rerun.Run with { Shard = new ReportShard(1, 2) } };
        Assert.Null(Folding.FoldLastRun(sharded, whole).Run.Shard);
        var firstShard = whole with { Run = whole.Run with { Shard = new ReportShard(3, 4) } };
        Assert.Equal(new ReportShard(3, 4), Folding.FoldLastRun(Rerun, firstShard).Run.Shard);
        Assert.Equal(new ReportShard(3, 4), Folding.FoldLastRun(sharded, firstShard).Run.Shard);
    }

    [Fact]
    public void Adds_up_the_runs_usage_and_keeps_the_larger_of_each_per_step_maximum_guard()
    {
        static ReportUsage Usage(int n, long? cachedTokens = null, double? cost = null) =>
            new()
            {
                DiscoveredResults = 9,
                MaxAgentContextBytes = n,
                MaxLedgerBytes = n,
                MaxObservationBytes = n,
                ArtifactBytes = n,
                Downloads = n,
                Events = n,
                ModelTokens = n,
                MaxModelCallsInStep = n,
                MaxActionStepsInStep = n,
                ModelCachedTokens = cachedTokens,
                EstimatedCostUsd = cost,
            };

        var before = FirstPass with { Run = FirstPass.Run with { Usage = Usage(5, 2, 0.25) } };
        var after = Rerun with { Run = Rerun.Run with { Usage = Usage(3) } };
        Assert.Equal(
            new ReportUsage
            {
                DiscoveredResults = 5,
                MaxAgentContextBytes = 5,
                MaxLedgerBytes = 5,
                MaxObservationBytes = 5,
                ArtifactBytes = 8,
                Downloads = 8,
                Events = 8,
                ModelTokens = 8,
                MaxModelCallsInStep = 5,
                MaxActionStepsInStep = 5,
                ModelCachedTokens = 2,
                EstimatedCostUsd = 0.25,
            },
            Folding.FoldLastRun(after, before).Run.Usage
        );
    }

    [Fact]
    public void Keeps_a_row_the_first_run_gave_another_shard_as_it_was_whatever_the_rerun_ran()
    {
        var otherShards = new SkipInfo
        {
            Cause = SkipCause.Filtered,
            Reason = "outside the shard",
            OtherShard = true,
        };
        var shard = ReportOf(
            ReportRunStatus.Failed,
            [
                Result("theirs", ResultStatus.Skipped, selected: false, skip: otherShards),
                Result("ours", ResultStatus.Failed, attempts: [FailedAttempt]),
            ],
            shard: new ReportShard(2, 2)
        );

        // A failed setup widened the rerun to every consumer, the other shard's too.
        var widened = ReportOf(
            results:
            [
                Result("theirs", ResultStatus.Passed, attempts: [Attempt()]),
                Result("ours", ResultStatus.Passed, attempts: [Attempt()]),
            ]
        );
        var folded = Folding.FoldLastRun(widened, shard);
        Assert.Equal(
            [("theirs", false, ResultStatus.Skipped, (bool?)true), ("ours", true, ResultStatus.Flaky, null)],
            folded.Run.Results.Select(entry => (entry.TitlePath[0], entry.Selected, entry.Status, entry.Skip?.OtherShard))
        );
        Assert.Equal(1, folded.Run.Summary.Selected);
        Assert.Equal(1, folded.Run.Summary.Flaky);
        Assert.Equal(0, folded.Run.Summary.Passed);
    }

    [Fact]
    public void Explains_a_foreign_serial_failure_after_a_later_rerun_filters_it_out()
    {
        var foreign = Result("foreign", ResultStatus.Failed, serialGroupId: "outside");
        var group = SerialGroup("outside", foreign.TestId, AttemptStatus.Failed);
        var initial = ReportOf(
            results:
            [
                Result(
                    "foreign",
                    ResultStatus.Skipped,
                    selected: false,
                    skip: LeftOut with
                    {
                        OtherShard = true,
                    }
                ),
            ]
        );
        var widened = ReportOf(ReportRunStatus.Failed, [foreign], serialGroups: [group]);
        var firstFold = Folding.FoldLastRun(widened, initial);
        Assert.Contains("step one broke", Assert.Single(firstFold.Run.Errors).Message);
        Assert.Empty(firstFold.Run.SerialGroups);

        var filtered = ReportOf(
            results: [Result("foreign", ResultStatus.Skipped, selected: false, skip: LeftOut)],
            carried: new ReportCarried { Results = [foreign], SerialGroups = [group] }
        );
        var folded = Folding.FoldLastRun(filtered, firstFold);
        Assert.Equal(ReportRunStatus.Failed, folded.Run.Status);
        var row = Assert.Single(folded.Run.Results);
        Assert.False(row.Selected);
        Assert.True(row.Skip?.OtherShard);
        Assert.Empty(folded.Run.SerialGroups);
        Assert.Contains("step one broke", Assert.Single(folded.Run.Errors).Message);

        var again = Folding.FoldLastRun(widened, folded);
        Assert.Equal(folded.Run.Results, again.Run.Results);
        Assert.Empty(again.Run.SerialGroups);
    }
}
