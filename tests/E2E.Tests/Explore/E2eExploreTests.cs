// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Agent;
using E2E.Tests.AgentAct;
using E2E.Tests.RunEvents;
using static E2E.Tests.AgentAct.ExecutorKit;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>
/// <c>e2e explore</c> end to end against the counter page, with one scripted model serving both surfaces: the planner's
/// structured call and the explorer's tool loop. The port has no runner or report here, so these tests read the outcome
/// <see cref="Explorer.ExploreAsync"/> returns where upstream's read the run's report. The tests of <c>--session</c>
/// (runs only the setup, attaches a screenshot to the findings of a session whose setup filled a secret, an agentic setup, an unknown session) are not ported: the port has no saved sessions.
/// </summary>
[Collection(ExploreCollection.Name)]
public sealed class E2eExploreTests
{
    private static ExploreModel Model(Func<string, PlanReply> plan, Func<LoopCall, ModelResponse> loop) =>
        new(plan, loop);

    [Fact]
    public async Task Keeps_a_screenshot_per_finding_when_the_model_reports_two_in_one_turn()
    {
        var model = Model(
            instruction =>
                instruction.Contains("(none yet", StringComparison.Ordinal)
                    ? ExploreModel.Step("Counter", "Look at the counter")
                    : ExploreModel.Finish("Two defects on the home page."),
            call =>
                call.Turn == 1
                    ? CounterPage.Batch(
                        ExploreModel.ReportFinding(ExploreModel.CounterFinding()),
                        ExploreModel.ReportFinding(
                            ExploreModel.CounterFinding("Increment button has no accessible description", severity: 2)
                        )
                    )
                    : ExploreModel.Done("passed", "Looked")
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, []));

        var record = outcome.Explore;
        Assert.Equal(
            new[]
            {
                "Counter starts at 0 with no label of what it counts",
                "Increment button has no accessible description",
            }.Order(StringComparer.Ordinal),
            record.Findings.Select(finding => finding.Title).Order(StringComparer.Ordinal)
        );
        var ids = record.Findings.Select(finding => finding.ArtifactId).ToList();
        Assert.Equal(2, ids.Distinct().Count());
        var paths = ids.Select(id => outcome.Artifacts.Single(artifact => artifact.Id == id).Path).ToList();
        Assert.All(paths, path =>
            Assert.True(path is not null && File.Exists(Path.Combine(outcome.ArtifactsRoot!, path)))
        );
        Assert.Equal(
            ["finding-1.png", "finding-2.png"],
            paths.Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Accepts_a_severity_written_as_a_whole_number_with_a_fraction_part()
    {
        var model = Model(
            instruction =>
                instruction.Contains("(none yet", StringComparison.Ordinal)
                    ? ExploreModel.Step("Counter", "Look at the counter")
                    : ExploreModel.Finish("One defect."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(
                        new
                        {
                            title = "Counter starts at 0 with no label of what it counts",
                            kind = "issue",
                            severity = System.Text.Json.Nodes.JsonNode.Parse("3.0"),
                            expected = "The counter says what it counts",
                            actual = "output \"Counter\" reads 0",
                            reproduction = new[] { "Open the home page" },
                        }
                    )
                    : ExploreModel.Done("passed", "Looked")
        );
        var outcome = await Explorer.ExploreAsync(Options(TempRoot(), model.Model, []));

        Assert.Equal(3, Assert.Single(outcome.Explore.Findings).Severity);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Surfaces_a_cancel_from_the_finding_tool_as_a_cancel_and_not_as_a_refused_evidence_capture(
        bool refuseAttach
    )
    {
        var state = new E2E.ExploreState("goal", new ExploreBudgets(4, TimeSpan.FromMinutes(5)));
        var tool = global::E2E.ExploreExecutor.CreateFindingTool(state);
        var input = (JsonObject)JsonNode.Parse(JsonSerializer.Serialize(ExploreModel.CounterFinding()))!;

        // The refusal is an I/O error of the screen or the file system, and the cancel arrives with it.
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tool.RunAsync(
                input,
                new AgentToolContext(RefusingContext.Create(refuseAttach, cts), mutates: false),
                cts.Token
            )
        );
        Assert.Empty(state.Findings);

        // Without a cancel, the same refusal leaves the finding standing without its evidence.
        await tool.RunAsync(
            input,
            new AgentToolContext(RefusingContext.Create(refuseAttach, null), mutates: false),
            CancellationToken.None
        );
        Assert.Null(Assert.Single(state.Findings).ArtifactId);
    }

    /// <summary>A step context whose observation, or its screenshot attachment, is refused as the file system and the screen refuse.</summary>
    private sealed class RefusingContext(bool refuseAttach, CancellationTokenSource? cancel) : StepExecutorContext
    {
        public static RefusingContext Create(bool refuseAttach, CancellationTokenSource? cancel) =>
            new(refuseAttach, cancel)
            {
                Step = new ExecutorStep { Kind = ExecutorStepKind.Act, Instruction = "explore" },
                Attempt = new ExecutorAttempt { TestId = "t", AttemptId = "a" },
                Target = new ExecutorTargetInfo { Name = "web", Platform = "web" },
                Budgets = null!,
                Actions = null!,
            };

        public override Task<ExecutorObservation> ObserveAsync(
            ExecutorObserveOptions? options = null,
            CancellationToken cancellationToken = default
        )
        {
            if (refuseAttach)
            {
                return Task.FromResult(
                    new ExecutorObservation("screen") { Pixels = new ExecutorPixels([1], "image/png", 1, 1, 1, 0) }
                );
            }

            cancel?.Cancel();
            throw new IOException("the screen is gone");
        }

        public override Task<string> AttachScreenshotAsync(
            ExecutorPixels pixels,
            string label,
            CancellationToken cancellationToken = default
        )
        {
            cancel?.Cancel();
            throw new UnauthorizedAccessException("the results directory is read-only");
        }
    }

    // Upstream also reads the report: its schema, the artifact record behind the evidence and the step that produced it, the
    // attempt's timeline, the observation revision, and report.json. The port keeps the record in the outcome and the evidence as a file.
    [Fact]
    public async Task Plans_steps_records_the_finding_with_its_screenshot_and_ends_the_outcome_failed_for_the_issue()
    {
        var planPrompts = new List<string>();
        var model = Model(
            instruction =>
            {
                planPrompts.Add(instruction);
                return planPrompts.Count == 1
                    ? ExploreModel.Step("Counter", "Tap Increment once and check the counter")
                    : ExploreModel.Finish("The counter works but says nothing about what it counts.");
            },
            call =>
                call.Turn switch
                {
                    1 => ModelResponses.Tap("button", "Increment"),
                    2 => ExploreModel.ReportFinding(ExploreModel.CounterFinding()),
                    _ => ExploreModel.Done("passed", "Counter went to 1"),
                }
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, []));

        // The planner saw the goal each time, then the record of the step and its finding.
        Assert.Equal(2, planPrompts.Count);
        Assert.Contains("Goal: Explore the home page and find bugs", planPrompts[0], StringComparison.Ordinal);
        Assert.Contains("1. [passed] Counter — Counter went to 1", planPrompts[1], StringComparison.Ordinal);
        Assert.Contains(
            "- [issue, severity 3] " + "Counter starts at 0 with no label of what it counts",
            planPrompts[1],
            StringComparison.Ordinal
        );
        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(RunStatus.Failed, outcome.Status);
        var error = Assert.IsType<AgentException>(outcome.Error);
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Contains("exploration found 1 issue(s)", error.Message, StringComparison.Ordinal);

        var record = outcome.Explore;
        Assert.Equal("Explore the home page and find bugs", record.Goal);
        Assert.Equal(new ExploreBudgets(2, TimeSpan.FromMinutes(3)), record.Budgets);
        Assert.Equal(ReportExploreEnded.Finished, record.Ended);
        Assert.Equal("The counter works but says nothing about what it counts.", record.Summary);
        var step = Assert.Single(record.Steps);
        Assert.Equal(1, step.Index);
        Assert.Equal("Counter", step.Title);
        Assert.Equal(ReportExploreStepStatus.Passed, step.Status);
        Assert.Equal("Counter went to 1", step.Summary);
        var finding = Assert.Single(record.Findings);
        Assert.Equal(1, finding.Step);
        Assert.Equal(ReportExploreFindingKind.Issue, finding.Kind);
        Assert.Equal(3, finding.Severity);
        Assert.Equal("Counter starts at 0 with no label of what it counts", finding.Title);
        Assert.Equal("/", finding.Path);
        Assert.NotNull(finding.ObservationRevision);

        // The evidence is a screenshot file under the attempt's results, named for the finding.
        // The finding names a report artifact by its id, not a file by its path.
        var artifact = Assert.Single(outcome.Artifacts, record => record.Id == finding.ArtifactId);
        Assert.Equal(E2E.Reports.ArtifactKind.Screenshot, artifact.Kind);
        Assert.Equal("image/png", artifact.MediaType);
        Assert.Equal(E2E.Reports.ArtifactProducerKind.Step, artifact.Producer.Kind);
        Assert.Equal(
            AttemptReport.ResultSegmentOf(E2E.Explore.ExploreFile, "Explore the home page and find bugs", "web")
                + "/attempt-1/finding-1.png",
            artifact.Path
        );
        Assert.Equal(
            ScreenshotEngine.Png(),
            await File.ReadAllBytesAsync(Path.Combine(outcome.ArtifactsRoot!, artifact.Path!))
        );

        // The explorer's loop saw the finding tool beside the grammar.
        Assert.Contains(
            global::E2E.ExploreExecutor.FindingToolName,
            model.LoopCalls.First().Tools.Select(tool => tool.Name)
        );

        // The planner's prompts opened with the goal, the test's title.
        Assert.Contains(
            "Test: Explore the home page and find bugs",
            model.PlannerCalls.First().Messages[0].Content,
            StringComparison.Ordinal
        );
    }

    // The plan schema the planner's structured call is asked to fill: an object with every plan field required and a
    // decision of step or finish.
    private static void AssertPlanSchemaShape(JsonElement? schema)
    {
        if (schema is not JsonElement element)
        {
            throw new InvalidOperationException("no schema");
        }

        var json = Assert.IsType<JsonObject>(JsonNode.Parse(element.GetRawText()));
        Assert.Equal("object", json["type"]!.GetValue<string>());
        var required = ((JsonArray)json["required"]!).Select(node => node!.GetValue<string>()).ToArray();
        Assert.Equal(["decision", "title", "instruction", "summary"], required);
        var decision = Assert.IsType<JsonObject>(json["properties"]!["decision"]!);
        var enumValues = ((JsonArray)decision["enum"]!).Select(node => node!.GetValue<string>()).ToArray();
        Assert.Equal(["step", "finish"], enumValues);
    }

    /// <summary>A project on its way to a throwaway repository, as upstream's <c>createProject</c> and <c>initRepo</c>: one commit of the README and the ignore file, and a <c>base</c> branch at it.</summary>
    private static string ChangedProject()
    {
        var root = TempRoot();
        GitRepo.InitRepo(root);
        GitRepo.CommitFiles(
            root,
            new Dictionary<string, string> { ["README.md"] = "app\n", [".gitignore"] = ".e2e/\n" },
            "project"
        );
        GitRepo.RunGit(root, "branch", "--quiet", "base");
        return root;
    }

    // Upstream also reads the report: its schema, `run.changes`, and the step labels of the attempt. The port keeps the record in the
    // outcome, which carries no run, so the labels are read where the record puts a charter: its title and instruction.
    [Fact]
    public async Task Partial_Plans_from_the_change_since_changed_since_in_every_calls_context_defaulting_the_goal_to_it_and_records_the_change()
    {
        var changed = ChangedProject();
        try
        {
            // Past the report's 8192-character step label: the change must never become one.
            var files = new Dictionary<string, string> { ["src/counter.tsx"] = "<output>{count}</output>\n" };
            foreach (var index in Enumerable.Range(0, 20))
            {
                files[$"src/page-{index}.tsx"] = string.Concat(Enumerable.Repeat("<p>row</p>\n", 60));
            }

            GitRepo.CommitFiles(changed, files, "Show the counter value");
            var plans = 0;
            var model = Model(
                _ =>
                    ++plans == 1
                        ? ExploreModel.Step("Counter", "Look at the counter")
                        : ExploreModel.Finish("The changed counter renders."),
                _ => ExploreModel.Done("passed", "Looked")
            );
            var notices = new List<string>();
            var outcome = await Explorer.ExploreAsync(
                Options(changed, model.Model, notices, goal: null, changedSince: "base")
            );

            var instruction = model.PlannerCalls.First().Messages[0].Content;
            Assert.Contains(
                "Goal: Explore what this change affects and find bugs in it",
                instruction,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "Plan from the code change between <change> and </change> in the context.",
                instruction,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("<output>{count}</output>", instruction, StringComparison.Ordinal);

            // The planner and the explorer both read the change in their trusted context.
            Assert.Contains("- Show the counter value", model.PlannerCalls.First().System, StringComparison.Ordinal);
            Assert.Contains(
                "src/counter.tsx (+1 -0; full patch below)\n@@ -0,0 +1 @@\n+<output>{count}</output>",
                model.PlannerCalls.First().System,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "src/counter.tsx (+1 -0; full patch below)",
                model.LoopCalls.Last().System,
                StringComparison.Ordinal
            );
            Assert.Equal(
                new ReportExploreChange(GitRepo.RunGit(changed, "rev-parse", "base"), 21),
                outcome.Explore.Change
            );
            Assert.All(outcome.Explore.Steps, step =>
            {
                Assert.DoesNotContain(
                    "<output>{count}</output>",
                    step.Title + step.Instruction,
                    StringComparison.Ordinal
                );
            });

            // No change since the ref: a notice, and the context says so.
            var unchanged = await Explorer.ExploreAsync(
                Options(changed, model.Model, notices, goal: null, changedSince: "HEAD")
            );
            Assert.Contains("no files changed since HEAD", notices);
            Assert.Equal("Explore what this change affects and find bugs in it", unchanged.Explore.Goal);
            Assert.Equal(
                new ReportExploreChange(GitRepo.RunGit(changed, "rev-parse", "HEAD"), 0),
                unchanged.Explore.Change
            );
            Assert.Contains(
                $"<change>\nNo files changed since {GitRepo.RunGit(changed, "rev-parse", "--short=7", "HEAD")}.\n</change>",
                model.PlannerCalls.Last().System,
                StringComparison.Ordinal
            );
            var unknown = await Assert.ThrowsAsync<ConfigurationException>(() =>
                Explorer.ExploreAsync(Options(changed, model.Model, [], changedSince: "no-such-ref"))
            );
            Assert.Equal("INVALID_CHANGED_SINCE", unknown.Code);

            // A ref that reads as a git option never reaches git.
            var option = await Assert.ThrowsAsync<ConfigurationException>(() =>
                Explorer.ExploreAsync(Options(changed, model.Model, [], changedSince: "--output=/tmp/x"))
            );
            Assert.Equal("INVALID_CHANGED_SINCE", option.Code);
            Assert.Equal(
                "--changed-since must name a git ref, such as origin/main; got \"--output=/tmp/x\"",
                option.Message
            );
        }
        finally
        {
            GitRepo.RemoveRepo(changed);
        }
    }

    [Fact]
    public async Task Passes_when_the_planner_skips_a_change_with_nothing_a_user_can_see_and_offers_no_skip_without_a_change_or_with_a_goal()
    {
        var changed = ChangedProject();
        try
        {
            GitRepo.CommitFiles(
                changed,
                new Dictionary<string, string> { ["README.md"] = "app, documented\n" },
                "Document the app"
            );
            var model = Model(
                _ => ExploreModel.Skip("Only README.md changed: documentation, nothing a user sees."),
                _ => ExploreModel.Done("passed", "Looked")
            );
            var skipped = await Explorer.ExploreAsync(
                Options(changed, model.Model, [], goal: null, changedSince: "base")
            );
            Assert.Equal(RunStatus.Passed, skipped.Status);
            Assert.Equal(0, skipped.ExitCode);
            Assert.Equal(ReportExploreEnded.Skipped, skipped.Explore.Ended);
            Assert.Empty(skipped.Explore.Steps);
            Assert.Empty(skipped.Explore.Findings);
            Assert.Equal("Only README.md changed: documentation, nothing a user sees.", skipped.Explore.Summary);

            // No file changed and a clean working tree: the skip is offered too.
            var empty = await Explorer.ExploreAsync(
                Options(changed, model.Model, [], goal: null, changedSince: "HEAD")
            );
            Assert.Equal(ReportExploreEnded.Skipped, empty.Explore.Ended);
            Assert.Equal(0, empty.Explore.Change!.Files);

            // Without a change, or with a goal someone wrote, the grammar has no skip: the answer is invalid, and the built-in survey runs instead.
            foreach (
                var options in new[]
                {
                    Options(changed, model.Model, []),
                    Options(changed, model.Model, [], goal: "Check the counter", changedSince: "base"),
                }
            )
            {
                var explored = await Explorer.ExploreAsync(options);
                Assert.NotEqual(ReportExploreEnded.Skipped, explored.Explore.Ended);
                Assert.Equal(["Survey the app"], explored.Explore.Steps.Select(step => step.Title));
            }

            // A working tree that differs from HEAD: the brief is not whole, so no skip.
            File.WriteAllText(Path.Combine(changed, "README.md"), "app, edited locally\n");
            var dirty = await Explorer.ExploreAsync(
                Options(changed, model.Model, [], goal: null, changedSince: "base")
            );
            Assert.NotEqual(ReportExploreEnded.Skipped, dirty.Explore.Ended);
        }
        finally
        {
            GitRepo.RemoveRepo(changed);
        }
    }

    [Fact]
    public async Task Passes_with_warnings_only()
    {
        var plans = 0;
        var model = Model(
            _ => ++plans == 1 ? ExploreModel.Step("Menu", "Open the menu") : ExploreModel.Finish("Only polish items."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding(kind: "warning", severity: 1))
                    : ExploreModel.Done("passed", "Menu toggles")
        );
        var notices = new List<string>();
        var outcome = await Explorer.ExploreAsync(Options(TempRoot(), model.Model, notices));

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Equal(ReportExploreFindingKind.Warning, outcome.Explore.Findings[0].Kind);
        Assert.Equal(1, outcome.Explore.Findings[0].Severity);
        Assert.Empty(notices);
    }

    // Upstream also reads the report and report.json for the secret value.
    [Fact]
    public async Task Redacts_a_registered_secret_value_the_goal_spells_out_from_the_title_artifact_names_outcome_and_model_input()
    {
        const string value = "goal-Secret-5Tq8Wz";
        var plans = 0;
        var model = Model(
            _ => ++plans == 1 ? ExploreModel.Step("Counter", "Look at the counter") : ExploreModel.Finish("One issue."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding())
                    : ExploreModel.Done("passed", "Looked")
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(
            Options(
                root,
                model.Model,
                [],
                goal: "Explore the home page with key " + value,
                maxSteps: 1,
                config: ExploreHarness.Config(root, "\"secrets\": { \"probe\": \"" + value + "\" }")
            )
        );

        Assert.Equal("Explore the home page with key <secret:probe>", outcome.Explore.Goal);
        Assert.Contains(
            "Test: Explore the home page with key <secret:probe>",
            model.PlannerCalls.First().Messages[0].Content,
            StringComparison.Ordinal
        );

        // The explorer's loop ran, its prompt opening with the goal.
        Assert.Contains(
            "Test: Explore the home page with key <secret:probe>",
            model.LoopCalls.First().Messages[0].Content,
            StringComparison.Ordinal
        );
        Assert.Contains(Files(root), file =>
            file.Contains("explore-the-home-page-with-key-", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(value, Everything(model.Model.Requests), StringComparison.Ordinal);
        Assert.DoesNotContain(value, JsonSerializer.Serialize(outcome.Explore), StringComparison.Ordinal);
        Assert.All(Files(root), file =>
            Assert.DoesNotContain(value, file + File.ReadAllText(file), StringComparison.Ordinal)
        );

        // A goal at the ceiling that the markers push past it is refused before anything starts.
        var longGoal = new string('a', 2_000 - value.Length - 1) + " " + value;
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(
                Options(
                    root,
                    model.Model,
                    [],
                    goal: longGoal,
                    config: ExploreHarness.Config(root, "\"secrets\": { \"a-long-secret-name\": \"" + value + "\" }")
                )
            )
        );
        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Equal(
            "the goal must be at most 2000 characters with its secret values redacted, got 2009",
            refused.Message
        );
    }

    [Fact]
    public async Task Redacts_a_registered_secret_value_the_planner_and_finding_tool_echo_into_the_exploration_record()
    {
        const string value = "echoed-Secret-73Kq9W";
        var plans = 0;
        var model = Model(
            _ =>
                ++plans == 1
                    ? ExploreModel.Step("Found " + value, "Check that " + value + " is hidden")
                    : ExploreModel.Finish("Done with " + value + "."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(
                        new
                        {
                            title = "Counter shows " + value,
                            kind = "issue",
                            severity = 3,
                            expected = "No " + value,
                            actual = "Output " + value,
                            reproduction = new[] { "Open " + value },
                        }
                    )
                    : ExploreModel.Done("passed", "Saw " + value)
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(
            Options(
                root,
                model.Model,
                [],
                goal: "Explore the home page",
                maxSteps: 1,
                config: ExploreHarness.Config(root, "\"secrets\": { \"probe\": \"" + value + "\" }")
            )
        );

        var step = outcome.Explore.Steps[0];
        Assert.Equal("Found <secret:probe>", step.Title);
        Assert.Equal("Check that <secret:probe> is hidden", step.Instruction);
        Assert.Equal("Saw <secret:probe>", step.Summary);
        var finding = outcome.Explore.Findings[0];
        Assert.Equal("Counter shows <secret:probe>", finding.Title);
        Assert.Equal("No <secret:probe>", finding.Expected);
        Assert.Equal("Output <secret:probe>", finding.Actual);
        Assert.Equal(["Open <secret:probe>"], finding.Reproduction);
        Assert.Equal("Done with <secret:probe>.", outcome.Explore.Summary);
        Assert.Contains(
            "Check that <secret:probe> is hidden",
            Everything([model.LoopCalls.First()]),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(value, JsonSerializer.Serialize(outcome.Explore), StringComparison.Ordinal);
        Assert.DoesNotContain(value, Everything(model.LoopCalls), StringComparison.Ordinal);
        Assert.DoesNotContain(
            value,
            await File.ReadAllTextAsync(Assert.Single(Files(root), file => Path.GetFileName(file) == "report.json")),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Gives_a_tool_factory_the_configs_services_while_it_explores()
    {
        var plans = 0;
        string? lastToolResult = null;
        var model = Model(
            _ => ++plans == 1 ? ExploreModel.Step("Inbox", "Read the inbox") : ExploreModel.Finish("Read the inbox."),
            call =>
            {
                lastToolResult = call.LastToolResult;
                return call.Turn == 1
                    ? ModelResponses.Call("read_inbox", new { })
                    : ExploreModel.Done("passed", "read it");
            }
        );
        var root = TempRoot();
        var config = ExploreHarness
            .Config(root)
            .WithService("inbox", Define.DefineService(_ => Once(new InboxService(to => $"code for {to}"))));
        var agent = new AgentOptions
        {
            Model = model.Model,
            ToolFactories = new Dictionary<string, AgentToolFactory>
            {
                ["read_inbox"] = services =>
                {
                    var inbox = services.Get<InboxService>("inbox");
                    return new AgentTool(
                        "reads the inbox",
                        new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject(),
                            ["additionalProperties"] = false,
                        },
                        false,
                        (_, _) => Task.FromResult(inbox.Latest("ada"))
                    );
                },
            },
        };
        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, [], agent: agent, config: config));

        Assert.Null(outcome.Error);
        Assert.Contains("code for ada", lastToolResult, StringComparison.Ordinal);
    }

    private sealed record InboxService(Func<string, string> Latest);

    private static async IAsyncEnumerable<object> Once(object value)
    {
        await Task.Yield();
        yield return value;
    }

    // Upstream also reads the status of each act step in the attempt's timeline and validates the report.
    [Theory]
    [InlineData("blocked", RunStatus.Blocked, 3)]
    [InlineData("passed", RunStatus.Passed, 0)]
    public async Task Reports_the_run_status_when_the_first_charter_ends_and_the_second_was_blocked(
        string firstStatus,
        RunStatus expectedStatus,
        int exitCode
    )
    {
        var plans = 0;
        var model = Model(
            _ =>
                ++plans switch
                {
                    1 => ExploreModel.Step("Catalog", "Explore the catalog"),
                    2 => ExploreModel.Step("Account", "Explore the account"),
                    _ => ExploreModel.Finish("Account was unavailable; no product issues were confirmed."),
                },
            _ =>
                plans == 1 && firstStatus == "passed"
                    ? ExploreModel.Done("passed", "Catalog is reachable")
                    : ExploreModel.Done("blocked", "Required service is unavailable", "ENVIRONMENT_UNAVAILABLE")
        );
        var outcome = await Explorer.ExploreAsync(Options(TempRoot(), model.Model, []));

        Assert.Equal(expectedStatus, outcome.Status);
        Assert.Equal(exitCode, outcome.ExitCode);
        Assert.Equal(
            [
                firstStatus == "passed" ? ReportExploreStepStatus.Passed : ReportExploreStepStatus.Blocked,
                ReportExploreStepStatus.Blocked,
            ],
            outcome.Explore.Steps.Select(step => step.Status)
        );
        Assert.Empty(outcome.Explore.Findings);
        if (expectedStatus == RunStatus.Blocked)
        {
            var error = Assert.IsType<AgentException>(outcome.Error);
            Assert.Equal("ENVIRONMENT_UNAVAILABLE", error.Code);
            Assert.Contains("Required service is unavailable", error.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Null(outcome.Error);
        }
    }

    // Partial: the outcome carries no run report, so the test does not check the report's target id or its first step's api; the app being open
    // when the explorer looked stands for the second. The config that does not resolve is rejected through the run's own config load.
    [Fact]
    public async Task Partial_Explores_the_first_of_several_targets_the_target_opening_its_app_first_and_rejects_a_config_that_does_not_resolve_before_anything_starts()
    {
        var plans = 0;
        var model = Model(
            _ => ++plans == 1 ? ExploreModel.Step("Look", "Look around") : ExploreModel.Finish("Looked around."),
            _ => ExploreModel.Done("passed", "unused")
        );
        var root = TempRoot();
        var notices = new List<string>();

        // The first target leaves its name to the platform; the run must still explore exactly that one.
        var several = E2EConfig.Parse(
            "{ \"targets\": [{ \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }, { \"name\": \"second\", \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }], \"actionTimeout\": 10000 }",
            root
        );
        var outcome = await Explorer.ExploreAsync(
            Options(root, model.Model, notices, goal: "Look around", maxSteps: 1, config: several)
        );
        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Equal(["exploring target \"web\"; pass --target to explore another"], notices);

        // The app was open when the explorer looked.
        Assert.Contains("button \"Increment\"", model.LoopCalls.First().Messages[0].Content, StringComparison.Ordinal);

        var configPath = Path.Combine(root, "bad.config.json");
        await File.WriteAllTextAsync(
            configPath,
            """{ "targets": [{ "name": "web", "platform": "web" }], "workers": 2 }"""
        );
        var invalid = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(
                new ExploreOptions
                {
                    Cwd = root,
                    ConfigPath = configPath,
                    Goal = "Look around",
                }
            )
        );
        Assert.Equal("INVALID_CONFIG", invalid.Code);
        Assert.Contains("config key \"workers\" is not supported", invalid.Message, StringComparison.Ordinal);

        var unknown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], target: "nope"))
        );
        Assert.Equal("UNKNOWN_TARGET", unknown.Code);
        Assert.Equal("unknown target ID \"nope\"; the config declares \"web\"", unknown.Message);
    }

    // Upstream also reads the agent each step records, like `e2e run --agent`.
    [Fact]
    public async Task Runs_as_the_agent_it_names_built_from_it_keeps_the_other_agents_and_rejects_an_unknown_name_before_anything_starts()
    {
        var plans = 0;
        var seen = new List<IReadOnlyList<string>>();
        var model = Model(
            _ =>
                ++plans == 1
                    ? ExploreModel.Step("Look", "Look around")
                    : ExploreModel.Finish("Seen everything there was."),
            call =>
            {
                seen.Add(call.ToolNames);
                return call.Turn == 1 ? ModelResponses.Call("ping", new { }) : ExploreModel.Done("passed", "looked");
            }
        );
        var other = new ScriptedModel(_ => ModelResponses.Done("passed", "not this one"));
        var ping = new AgentTool(
            "answers pong",
            JsonNode.Parse("""{ "type": "object", "properties": {} }""")!.AsObject(),
            mutates: false,
            (_, _) => Task.FromResult("pong")
        );
        var agents = new Dictionary<string, AgentOptions>
        {
            ["default"] = new() { Model = other },
            ["ux"] = new()
            {
                Model = model.Model,
                Tools = new Dictionary<string, AgentTool> { ["ping"] = ping },
            },
        };
        var notices = new List<string>();
        var outcome = await Explorer.ExploreAsync(
            Options(TempRoot(), null, notices, goal: "Look around", maxSteps: 1, agents: agents, agentName: "ux")
        );

        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Equal(["exploring with agent \"ux\""], notices);

        // The ux agent's model drove every step, the planner included, and its tool is in the explorer's vocabulary.
        Assert.Equal(0, other.CallCount);
        Assert.Contains("ping", seen[0]);
        Assert.Contains(global::E2E.ExploreExecutor.FindingToolName, seen[0]);
        Assert.Contains(
            "pong",
            model.LoopCalls.Last().Messages.Where(message => message.Role == "tool").Select(message => message.Content)
        );

        var root = TempRoot();
        var unknown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], agentName: "nope"))
        );
        Assert.Equal("INVALID_CONFIG", unknown.Code);
        Assert.Equal("unknown agent \"nope\"; configured: default", unknown.Message);
    }

    [Fact]
    public async Task Rejects_an_agent_with_no_model_before_anything_starts_naming_it_a_custom_executor_that_brought_none_included()
    {
        var custom = new TestExecutor("math-brain", (_, _) => Task.FromResult(Passed("never runs")));
        var model = Model(_ => ExploreModel.Finish(""), _ => ExploreModel.Done("passed", "unused"));
        var agents = new Dictionary<string, AgentOptions>
        {
            ["default"] = new() { Model = model.Model },
            ["custom"] = new() { Executor = custom },
        };
        var notices = new List<string>();
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            Explorer.ExploreAsync(Options(TempRoot(), null, notices, agents: agents, agentName: "custom"))
        );

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.Contains(
            "explore runs the built-in agent, which requires a model, and agents.custom has none",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "agents.custom is a custom executor (\"math-brain\"); explore runs the built-in agent instead",
            notices
        );
        Assert.Equal(0, model.Model.CallCount);
    }

    [Fact]
    public async Task Replaces_a_custom_executor_with_the_built_in_agent_on_the_model_it_brought_and_is_blocked_when_nothing_is_explored()
    {
        var model = Model(_ => ExploreModel.Finish("Nothing here."), _ => ExploreModel.Done("passed", "unused"));
        var custom = new TestExecutor("house-brain", (_, _) => Task.FromResult(Passed("never runs")))
        {
            Model = model.Model,
        };
        var notices = new List<string>();
        var outcome = await Explorer.ExploreAsync(
            Options(TempRoot(), null, notices, agent: new AgentOptions { Executor = custom })
        );

        Assert.Equal(RunStatus.Blocked, outcome.Status);
        Assert.Equal(ReportExploreEnded.Finished, outcome.Explore.Ended);
        Assert.Empty(outcome.Explore.Steps);
        Assert.Empty(outcome.Explore.Findings);
        Assert.Equal("AUTOMATION_UNSUPPORTED", outcome.Error!.Code);
        Assert.Equal(
            [
                "agents.default is a custom executor (\"house-brain\"); explore runs the built-in agent instead, with the model that executor brought",
            ],
            notices
        );
    }

    [Fact]
    public async Task Explores_on_a_custom_executor_that_takes_an_extension_and_answers_the_planner_with_no_model_configured()
    {
        var questions = new List<string>();
        var extensions = new List<ExecutorExtension>();
        var steps = new List<string>();

        TestExecutor Brain(ExecutorExtension? extension) =>
            new("house-brain", async (context, token) =>
            {
                steps.Add(context.Step.Instruction);
                var report = Assert.Single(
                    AgentTools.CreateProjectTools(context, extension?.Tools ?? new Dictionary<string, AgentTool>())
                );
                await report.ExecuteAsync(
                    new ModelToolCall
                    {
                        Id = "call-1",
                        Name = report.Definition.Name,
                        Arguments = JsonSerializer.SerializeToElement(ExploreModel.CounterFinding()),
                    },
                    token
                );
                return Passed("Looked at the counter");
            })
            {
                Answer = (question, _) =>
                {
                    questions.Add(question.Prompt);
                    // The first answer is the not-found judgment, the second is the bare plan, and later answers
                    // are plans wrapped in the former extract envelope.
                    string text;
                    if (questions.Count == 1)
                    {
                        text = "{\"found\":false,\"value\":null,\"missing\":null}";
                    }
                    else if (questions.Count == 2)
                    {
                        text =
                            "{\"decision\":\"step\",\"title\":\"Counter\",\"instruction\":\"Look at the counter\",\"summary\":\"\"}";
                    }
                    else
                    {
                        text = ModelResponses
                            .Extraction(
                                new
                                {
                                    decision = "finish",
                                    title = "",
                                    instruction = "",
                                    summary = "One defect.",
                                }
                            )
                            .Content!;
                    }
                    return Task.FromResult(new ExecutorAnswer { Text = text, ModelId = "house-1" });
                },
                Extension = added =>
                {
                    extensions.Add(added);
                    return Brain(added);
                },
            };

        var notices = new List<string>();
        var outcome = await Explorer.ExploreAsync(
            Options(
                TempRoot(),
                null,
                notices,
                goal: "Explore the home page and find bugs",
                maxSteps: 2,
                agent: new AgentOptions { Executor = Brain(null) }
            )
        );

        Assert.Empty(notices);
        Assert.Equal(["Look at the counter"], steps);
        var extension = Assert.Single(extensions);
        Assert.Contains("Exploration mode", extension.System, StringComparison.Ordinal);
        Assert.Equal([global::E2E.ExploreExecutor.FindingToolName], extension.Tools!.Keys);

        // The planner's grammar travels in the question, since no provider enforces it.
        Assert.Equal(3, questions.Count);
        Assert.Contains("Response schema (JSON Schema):", questions[0], StringComparison.Ordinal);
        Assert.DoesNotContain("\"found\"", questions[0], StringComparison.Ordinal);
        Assert.Contains(
            "previous response: {\"found\":false,\"value\":null,\"missing\":null}",
            questions[1],
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("say why in \"missing\"", questions[1], StringComparison.Ordinal);
        Assert.Equal(ReportExploreEnded.Finished, outcome.Explore.Ended);
        var finding = Assert.Single(outcome.Explore.Findings);
        Assert.Equal("Counter starts at 0 with no label of what it counts", finding.Title);
        Assert.Equal(1, finding.Step);
        Assert.Equal(["Counter"], outcome.Explore.Steps.Select(step => step.Title));
    }

    [Fact]
    public async Task Asks_for_a_plan_before_the_outcome_is_visible_and_repairs_an_invalid_closing_assessment()
    {
        var model = Model(
            instruction =>
            {
                if (!instruction.Contains("The run must end now", StringComparison.Ordinal))
                {
                    return ExploreModel.Step("Counter", "Check the counter");
                }

                return ExploreModel.Finish(
                    instruction.Contains("<previous-attempt-rejected>", StringComparison.Ordinal)
                        ? "The counter is visible."
                        : ""
                );
            },
            _ => ExploreModel.Done("passed", "Checked the counter")
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, [], maxSteps: 1));

        // The run ends at the step limit, with the step and the repaired closing assessment as its summary.
        var record = outcome.Explore;
        Assert.Equal(ReportExploreEnded.StepLimit, record.Ended);
        Assert.Equal(["Counter"], record.Steps.Select(step => step.Title));
        Assert.Equal("The counter is visible.", record.Summary);

        // Three planner model calls: the step plan, the invalid closing, and its repair.
        var plannerCalls = model.PlannerCalls.ToList();
        Assert.Equal(3, plannerCalls.Count);
        foreach (var request in plannerCalls)
        {
            Assert.Equal("explore-plan-1", request.SchemaName);
            AssertPlanSchemaShape(request.Schema);
            Assert.DoesNotContain("extract structured data", request.System, StringComparison.Ordinal);
            Assert.DoesNotContain("\"found\"", request.Messages[0].Content ?? "", StringComparison.Ordinal);
        }

        // The third planner call is the repair of the invalid closing.
        var prompt = plannerCalls[2].Messages[0].Content ?? "";
        Assert.Contains("finishing needs an overall assessment", prompt, StringComparison.Ordinal);
        Assert.Matches("previous response: .*\"decision\":\"finish\"", prompt);
    }

    [Fact]
    public async Task Rejects_a_custom_executor_that_takes_an_extension_but_answers_no_question_when_no_model_plans_for_it()
    {
        TestExecutor? custom = null;
        custom = new TestExecutor("mute-brain", (_, _) => Task.FromResult(Passed("never runs")))
        {
            Extension = _ => custom!,
        };

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            Explorer.ExploreAsync(Options(TempRoot(), null, [], agent: new AgentOptions { Executor = custom }))
        );

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.Contains(
            "explore plans each step with a model, which the executor \"mute-brain\" does not answer for, and agents.default has none",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Lets_the_explorer_sign_in_with_a_configured_credential_through_type_secret_never_seeing_the_password()
    {
        var planPrompts = new List<string>();
        string? fillResult = null;
        string? typed = null;
        var model = Model(
            instruction =>
            {
                planPrompts.Add(instruction);
                return planPrompts.Count == 1
                    ? ExploreModel.Step("Sign in", "Fill the password for the ada account")
                    : ExploreModel.Finish("The password field takes the credential.");
            },
            call =>
            {
                if (call.Turn == 1)
                {
                    return ModelResponses.Call(
                        "type_secret",
                        new
                        {
                            target = E2E.Tests.AgentActVerbs.GesturesSession.RefFor(
                                call.Request,
                                "textbox \"Password\""
                            ),
                            name = "ada.password",
                        }
                    );
                }

                fillResult = call.LastToolResult;
                return ExploreModel.Done("passed", "Filled the password");
            }
        );
        var root = TempRoot();
        var outcome = await Explorer.ExploreAsync(
            Options(
                root,
                model.Model,
                [],
                goal: "Sign in and look around",
                maxSteps: 1,
                engine: ExploreHarness.Engine(WorldWithAPassword(value => typed = value)).Engine,
                config: ExploreHarness.Config(
                    root,
                    "\"actionTimeout\": 10000, \"credentials\": { \"ada\": { \"username\": \"ada@example.test\", \"password\": \"bookworm\" } }"
                )
            )
        );

        Assert.Null(outcome.Error);
        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Contains("- ada (username: ada@example.test)", planPrompts[0], StringComparison.Ordinal);
        Assert.Contains("type_secret", model.LoopCalls.First().Tools.Select(tool => tool.Name));
        Assert.Contains(
            "\"password\":\"<secret:ada.password> (password)\"",
            model.LoopCalls.First().Messages[0].Content,
            StringComparison.Ordinal
        );
        Assert.Contains("ada.password", fillResult, StringComparison.Ordinal);
        Assert.Equal("bookworm", typed);

        // The plaintext reaches neither the planner nor the explorer.
        Assert.DoesNotContain("bookworm", Everything(model.Model.Requests), StringComparison.Ordinal);
    }

    // Upstream's engine is the web engine, which records video. A scripted engine that declares the video capability stands in for it.
    [Fact]
    public async Task Says_to_pass_video_on_when_a_retry_mode_would_record_nothing_explore_running_once()
    {
        var model = Model(_ => ExploreModel.Finish("Nothing here."), _ => ExploreModel.Done("passed", "unused"));
        using var capture = new NoticeCapture();
        await Explorer.ExploreAsync(
            Options(
                TempRoot(),
                model.Model,
                [],
                engine: new RecordingEngine(ExploreHarness.Engine().Engine).Engine,
                video: RecordingMode.OnFirstRetry
            )
        );

        Assert.Equal(
            [
                "video: 'on-first-retry' records retries only, and explore runs its goal once, so no videos will be recorded; pass --video on",
            ],
            capture.Notices.Where(notice => notice.Target == "run").Select(notice => notice.Message)
        );
    }

    [Fact]
    public async Task Rejects_a_goal_past_the_ceiling_a_budget_out_of_range_and_a_credential_inventory_that_would_not_fit_a_step_before_anything_starts()
    {
        var root = TempRoot();
        var model = Model(_ => ExploreModel.Finish(""), _ => ExploreModel.Done("passed", "unused"));

        // A config that resolves, so only the option can be what rejects.
        var goal = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], goal: new string('x', 2_001)))
        );
        Assert.Equal("INVALID_CONFIG", goal.Code);
        var steps = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], maxSteps: 101))
        );
        Assert.Equal("INVALID_CONFIG", steps.Code);
        Assert.Equal("maxSteps must be an integer from 1 through 100, got 101", steps.Message);
        var timeout = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], timeout: TimeSpan.FromMilliseconds(7_200_001)))
        );
        Assert.Equal("INVALID_CONFIG", timeout.Code);

        // The largest budgets get past the options, to the missing model.
        var largest = await Assert.ThrowsAsync<AgentException>(() =>
            Explorer.ExploreAsync(Options(root, null, [], maxSteps: 100, timeout: TimeSpan.FromMilliseconds(7_200_000)))
        );
        Assert.Equal("MODEL_UNAVAILABLE", largest.Code);

        var credentials = Enumerable
            .Range(0, 400)
            .ToDictionary(
                index => "account-" + index,
                index => new UserCredential(
                    new string('u', 200) + "@example.test",
                    Secret.Create("password", "password")
                )
            );
        var inventory = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, [], credentials: credentials))
        );
        Assert.Equal("INVALID_CONFIG", inventory.Code);
        Assert.Contains("400 account(s) serialize to", inventory.Message, StringComparison.Ordinal);
        Assert.Equal(0, model.Model.CallCount);
    }

    [Fact]
    public async Task Launches_a_device_targets_pinned_app_before_the_planners_first_look()
    {
        var model = Model(_ => ExploreModel.Finish("Looked around."), _ => ExploreModel.Done("passed", "unused"));
        var device = new DeviceEngine(new DocumentWorld().Map("/", page => page.Button("Greet")));
        var root = TempRoot();
        var config = E2EConfig.Parse(
            """{ "targets": [{ "name": "device", "platform": "ios", "app": { "bundleId": "com.example.greeter" } }], "actionTimeout": 10000 }""",
            root,
            _ => null
        );
        await Explorer.ExploreAsync(
            Options(root, model.Model, [], goal: "Look around", maxSteps: 1, config: config, engine: device.Engine)
        );

        using var report = JsonDocument.Parse(
            await File.ReadAllTextAsync(Assert.Single(Files(root), file => Path.GetFileName(file) == "report.json"))
        );
        var steps = report
            .RootElement.GetProperty("run")
            .GetProperty("results")[0]
            .GetProperty("attempts")[0]
            .GetProperty("steps");
        Assert.Equal(
            ["app.open", "agent.extract"],
            steps.EnumerateArray().Select(step => step.GetProperty("api").GetString())
        );
        Assert.Equal(["restart", "observe"], device.Operations.Take(2));
    }

    /// <summary>An engine that declares it can record video and runs the attempt as <c>inner</c> does: the attempt is the first, and a retry mode records no first attempt.</summary>
    private sealed class RecordingEngine
    {
        public RecordingEngine(Engine<object> inner) =>
            Engine = EngineDefinitionWrap.Wrap(inner, handle => handle with { Artifacts = new EngineArtifacts
                    {
                        Screenshot = handle.Artifacts?.Screenshot,
                        StartVideo = _ =>
                            Task.FromException(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "video recording is not supported by this engine."
                                )
                            ),
                        StopVideo = _ =>
                            Task.FromException<IReadOnlyList<VideoSegment>>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "video recording is not supported by this engine."
                                )
                            ),
                    } });

        /// <summary>The engine, over the inner engine's.</summary>
        public Engine<object> Engine { get; }
    }
}
