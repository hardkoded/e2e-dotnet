// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using Microsoft.Extensions.Time.Testing;
using State = E2E.ExploreState;

namespace E2E.Tests.ExploreState;

public sealed class ExploreStateTests
{
    internal static ReportExploreFinding Finding(State state, FindingInput? input = null) =>
        state.AddFinding(
            input
                ?? new FindingInput(
                    ReportExploreFindingKind.Issue,
                    4,
                    "Total shows $0.00",
                    "The total reflects the cart",
                    "Total: $0.00",
                    ["Add two items", "Open the cart"]
                )
        );

    [Fact]
    public void Records_steps_in_order_with_their_outcome_and_timing()
    {
        var clock = new FakeTimeProvider();
        var state = new State("Explore checkout", new ExploreBudgets(4, TimeSpan.FromMinutes(5)), clock);
        Assert.Equal(1, state.BeginStep("Cart", "Add two items and open the cart").Index);
        clock.Advance(TimeSpan.FromMilliseconds(2_500));
        var step = state.EndStep(ReportExploreStepStatus.Passed, "Cart opened with both items");
        Assert.Equal(1, step.Index);
        Assert.Equal("Cart", step.Title);
        Assert.Equal(ReportExploreStepStatus.Passed, step.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(2_500), step.Duration);
        Assert.Equal("Cart opened with both items", step.Summary);
        Assert.Equal(2, state.BeginStep("Checkout", "Pay for the cart").Index);
        state.EndStep(ReportExploreStepStatus.Failed, "agent.act failed: the pay button did nothing", "ACTION_FAILED");
        Assert.Equal(
            [ReportExploreStepStatus.Passed, ReportExploreStepStatus.Failed],
            state.Steps.Select(entry => entry.Status)
        );
        Assert.Equal("ACTION_FAILED", state.Steps[1].ErrorCode);
    }

    [Fact]
    public void Refuses_to_open_a_second_step_while_one_is_open_and_to_close_none()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        Assert.Matches(
            "no exploration step is open",
            Assert.Throws<InvalidOperationException>(() => state.EndStep(ReportExploreStepStatus.Passed)).Message
        );
        state.BeginStep("One", "do one");
        Assert.Matches(
            "step 1 is still open",
            Assert.Throws<InvalidOperationException>(() => state.BeginStep("Two", "do two")).Message
        );
    }

    [Fact]
    public void Redacts_secret_values_from_a_findings_text_before_it_reaches_the_record_and_the_progress_event()
    {
        const string value = "finding-Secret-9Kp2Lx";
        var state = new State(
            "goal",
            new ExploreBudgets(2, TimeSpan.FromMinutes(5)),
            redact: Redactor.For([Secret.Create("probe", value)]).Redact
        );
        var seen = new List<ExploreProgress>();
        state.Subscribe(seen.Add);
        var finding = Finding(
            state,
            new FindingInput(
                ReportExploreFindingKind.Issue,
                4,
                "Token " + value + " is shown",
                "No token on screen " + value,
                "Token: " + value,
                ["Open the page with " + value]
            )
        );

        Assert.Equal("Token <secret:probe> is shown", finding.Title);
        Assert.Equal("Token: <secret:probe>", finding.Actual);
        var reported = Assert.IsType<ExploreProgress.FindingReported>(Assert.Single(seen)).Finding;
        Assert.Equal(finding, reported);
        Assert.DoesNotContain(
            value,
            System.Text.Json.JsonSerializer.Serialize(state.Snapshot()),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Attributes_findings_to_the_step_in_progress_and_keeps_them_ordered()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        var early = Finding(
            state,
            new FindingInput(ReportExploreFindingKind.Issue, 4, "Reported before any step", "a", "b", ["x"])
        );
        Assert.Null(early.Step);
        state.BeginStep("Cart", "open the cart");
        var inStep = Finding(
            state,
            new FindingInput(
                ReportExploreFindingKind.Issue,
                4,
                "Total shows $0.00",
                "a",
                "b",
                ["x"],
                ArtifactId: "screenshots/001-finding-1.png"
            )
        );
        Assert.Equal(1, inStep.Index);
        Assert.Equal(1, inStep.Step);
        Assert.Equal(ReportExploreFindingKind.Issue, inStep.Kind);
        Assert.Equal(4, inStep.Severity);
        Assert.Equal("screenshots/001-finding-1.png", inStep.ArtifactId);
        Assert.Equal(2, state.Issues.Count);
    }

    [Fact]
    public void Records_a_finding_against_the_step_it_was_reported_in_also_once_that_step_has_ended()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        var reportedIn = new ReportedIn(state.OpenStep);
        state.BeginStep("Cart", "open the cart");
        Assert.Equal(1, state.OpenStep);
        var inStep = new ReportedIn(state.OpenStep);
        state.EndStep(ReportExploreStepStatus.Exhausted);
        Assert.Null(state.OpenStep);
        state.BeginStep("Checkout", "pay");
        var late = new FindingInput(ReportExploreFindingKind.Issue, 3, "Late", "e", "a", ["r"]);
        var before = new FindingInput(ReportExploreFindingKind.Issue, 3, "Before", "e", "a", ["r"]);
        Assert.Equal(1, state.AddFinding(late, inStep).Step);
        Assert.Null(state.AddFinding(before, reportedIn).Step);
    }

    [Fact]
    public void Refuses_a_finding_once_the_record_is_closed()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        state.End(ReportExploreEnded.Time);
        state.Close();
        var error = Assert.Throws<InvalidOperationException>(() => Finding(state));
        Assert.Matches("exploration is over", error.Message);
        Assert.Empty(state.Snapshot().Findings);
    }

    [Fact]
    public void Opens_a_step_as_the_report_will_record_it_and_runs_an_over_long_charter_as_recorded()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        var opened = state.BeginStep("  " + new string('x', 400) + "  ", new string('y', 5_000));
        Assert.Equal(1, opened.Index);
        Assert.Equal(200, opened.Title.Length);
        Assert.Equal(2_000, opened.Instruction.Length);
        Assert.Equal(opened.Instruction, opened.Charter);
        var step = state.EndStep(ReportExploreStepStatus.Passed);
        Assert.Equal(opened.Title, step.Title);
        Assert.Equal(opened.Instruction, step.Instruction);
    }

    [Fact]
    public void Redacts_secrets_from_model_authored_steps_findings_and_the_closing_assessment()
    {
        static string Redact(string text) => text.Replace("hunter2", "<secret:password>", StringComparison.Ordinal);
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)), redact: Redact);
        var seen = new List<ExploreProgress>();
        state.Subscribe(seen.Add);
        var opened = state.BeginStep("Log in with hunter2", "Type hunter2 and submit");
        Assert.Equal(1, opened.Index);
        Assert.Equal("Log in with <secret:password>", opened.Title);
        Assert.Equal("Type <secret:password> and submit", opened.Instruction);
        Assert.Equal(
            "Submitted <secret:password>",
            state.EndStep(ReportExploreStepStatus.Passed, "Submitted hunter2").Summary
        );
        var record = Finding(
            state,
            new FindingInput(
                ReportExploreFindingKind.Issue,
                3,
                "hunter2 shown",
                "Password hunter2 stays hidden",
                "Value hunter2 is visible",
                ["Type hunter2", "Check hunter2"],
                Path: "/reset?token=hunter2"
            )
        );
        Assert.Equal("<secret:password> shown", record.Title);
        Assert.Equal("Password <secret:password> stays hidden", record.Expected);
        Assert.Equal("Value <secret:password> is visible", record.Actual);
        Assert.Equal(["Type <secret:password>", "Check <secret:password>"], record.Reproduction);
        Assert.Equal("/reset?token=<secret:password>", record.Path);
        state.End(ReportExploreEnded.Finished, "Assessment mentions hunter2");
        var snapshot = state.Snapshot();
        Assert.Equal("Assessment mentions <secret:password>", snapshot.Summary);
        var options = new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        var written = System.Text.Json.JsonSerializer.Serialize(
            new object[] { snapshot, seen.Cast<object>().ToArray() },
            options
        );
        Assert.DoesNotContain("hunter2", written, StringComparison.Ordinal);
    }

    [Fact]
    public void Redacts_before_it_cuts_so_a_secret_the_ceiling_falls_inside_leaves_no_part_in_the_record_or_the_charter()
    {
        static string Redact(string text) => text.Replace("hunter2", "<secret:password>", StringComparison.Ordinal);
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)), redact: Redact);
        var opened = state.BeginStep(new string('x', 195) + " hunter2", new string('y', 1_995) + " hunter2 and submit");
        Assert.Equal(new string('x', 195) + " <se…", opened.Title);
        Assert.Equal(new string('y', 1_995) + " <se…", opened.Instruction);
        Assert.Equal(opened.Instruction, opened.Charter);
    }

    [Fact]
    public void Counts_failed_and_blocked_steps_in_a_row_skipping_steps_that_ended_at_their_limit()
    {
        var state = new State("goal", new ExploreBudgets(8, TimeSpan.FromMinutes(5)));
        void Record(ReportExploreStepStatus status)
        {
            state.BeginStep(status.ToString(), "step " + status);
            state.EndStep(status);
        }

        Record(ReportExploreStepStatus.Failed);
        Record(ReportExploreStepStatus.Passed);
        Assert.Equal(0, state.ConsecutiveFailures());
        Record(ReportExploreStepStatus.Failed);
        Record(ReportExploreStepStatus.Exhausted);
        Record(ReportExploreStepStatus.Blocked);
        Assert.Equal(2, state.ConsecutiveFailures());
        Record(ReportExploreStepStatus.Failed);
        Assert.Equal(3, state.ConsecutiveFailures());
    }

    [Fact]
    public void Does_not_count_a_failed_step_that_recorded_a_finding()
    {
        var state = new State("goal", new ExploreBudgets(8, TimeSpan.FromMinutes(5)));
        state.BeginStep("Orders", "inspect orders");
        Finding(state);
        state.EndStep(ReportExploreStepStatus.Failed, "agent.act failed: count mismatch reported");
        state.BeginStep("Account", "save the profile");
        state.EndStep(ReportExploreStepStatus.Failed);
        Assert.Equal(1, state.ConsecutiveFailures());
    }

    // Upstream also validates the snapshot against the report's JSON schema, which the port does not have.
    [Fact]
    public void Snapshots_an_explore_block_with_bounded_text()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        state.BeginStep(new string('x', 400), new string('y', 5_000));
        state.EndStep(ReportExploreStepStatus.Passed, new string('z', 9_000));
        Finding(
            state,
            new FindingInput(
                ReportExploreFindingKind.Issue,
                4,
                new string('t', 300),
                new string('e', 2_500),
                new string('a', 2_500),
                [.. Enumerable.Repeat(new string('r', 900), 30)],
                new string('p', 2_500)
            )
        );
        state.End(ReportExploreEnded.Finished, new string('s', 9_000));
        var snapshot = state.Snapshot();
        Assert.Equal(200, snapshot.Steps[0].Title.Length);
        Assert.Equal(2_000, snapshot.Steps[0].Instruction.Length);
        Assert.Equal(4_000, snapshot.Steps[0].Summary!.Length);
        Assert.Equal(200, snapshot.Findings[0].Title.Length);
        Assert.Equal(2_000, snapshot.Findings[0].Expected.Length);
        Assert.Equal(2_000, snapshot.Findings[0].Actual.Length);
        Assert.Equal(2_048, snapshot.Findings[0].Path!.Length);
        Assert.Equal(20, snapshot.Findings[0].Reproduction.Count);
        Assert.All(snapshot.Findings[0].Reproduction, entry => Assert.Equal(500, entry.Length));
        Assert.Equal(4_000, snapshot.Summary!.Length);
        Assert.Equal(ReportExploreEnded.Finished, snapshot.Ended);
    }

    [Fact]
    public void Is_aborted_with_no_assessment_until_ended_and_drops_a_blank_assessment()
    {
        var state = new State("goal", new ExploreBudgets(2, TimeSpan.FromMinutes(5)));
        Assert.Equal(ReportExploreEnded.Aborted, state.Ended);
        Assert.Null(state.Summary);
        state.End(ReportExploreEnded.Time, "   ");
        Assert.Equal(ReportExploreEnded.Time, state.Ended);
        Assert.Null(state.Snapshot().Summary);
    }

    [Fact]
    public void Clip_trims_and_marks_truncation_counting_code_points_so_no_surrogate_pair_is_split()
    {
        Assert.Equal("hello", State.Clip("  hello  ", 10));
        Assert.Equal("abc…", State.Clip("abcdef", 4));
        Assert.Equal("😀😀…", State.Clip("😀😀😀😀", 3));
        Assert.Equal("😀😀", State.Clip("😀😀", 2));
    }
}
