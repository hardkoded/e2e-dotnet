// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.AgentTraceCache;
using E2E.Tests.ReportJson;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.CacheModelProvenance;

/// <summary>
/// Upstream's <c>cache-model-provenance.test.ts</c>. The port names a model by <see cref="IAgentModel.Name"/>, which spells provider
/// and model id together, so an entry records one <c>recordedBy</c> string, and a malformed provider or model is a malformed string.
/// The tests run a session and read the step records and <c>report.json</c>, which they check against the report schema. The port
/// has no list reporter, so the "recorded with" line of the list is not checked, and no project run with <c>trace: 'on'</c>, so the
/// line of the trace page is not checked here: it is checked in <c>TheStepsOnATracePageTests</c>.
/// </summary>
public sealed class CacheModelProvenanceTests
{
    private const string Title = "model provenance";

    private const string Source = "fake-loop/model-A";

    private static Task<E2ESession> StartAsync(
        string directory,
        IAgentModel? model = null,
        IStepExecutor? executor = null,
        ReportDirectory? report = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                ResultsDirectory = report?.Results,
                Definition = E2E.Engine.DocumentEngine.Create(CounterPage.World()),
                Model = model,
                AgentExecutor = executor,
                BaseUrl = "https://counter.test",
                Cache = new FileStepCache(directory),
                CacheEnabled = true,
                CacheMode = CacheMode.ReadWrite,
                TestTitle = Title,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ReplayTimeout = TimeSpan.FromMilliseconds(300),
            }
        );

    /// <summary>The two-tap counter model, with the counter's check that records its replay (upstream's <c>counterModel</c>).</summary>
    private static ScriptedModel CounterModel() =>
        new(request =>
        {
            var replayed = TwoTapCounter.Replayed(request.Messages[0].Content!);
            var tapped = request.Messages.Count(message =>
                message.Role == "tool" && message.Content!.Contains("Tapped", StringComparison.Ordinal)
            );
            return replayed + tapped >= 2
                ? ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "The counter shows 2.",
                        verify = new[]
                        {
                            new
                            {
                                role = "status",
                                name = "Counter",
                                check = "exact",
                                expected = "2",
                            },
                        },
                    }
                )
                : ModelResponses.Tap("button", "Increment");
        });

    private static async Task<StepRecord> RunAsync(E2ESession session)
    {
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(TwoTapCounter.Instruction);
        await Expect.That(session.Screen.GetByRole("status", "Counter")).ToHaveTextAsync("2");
        session.Complete();
        return Assert.Single(session.StepRecords, step => step.Api == "agent.act");
    }

    private static IReadOnlyList<InMemoryTest> Suite() => [new InMemoryTest(Title, async session =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync(TwoTapCounter.Instruction);
                await Expect.That(session.Screen.GetByRole("status", "Counter")).ToHaveTextAsync("2");
            })];

    private static RunProjectOptions RunOptions(
        IAgentModel? model = null,
        string? cacheDir = null,
        bool noCache = false
    ) =>
        new()
        {
            Tests = Suite(),
            EngineDefinition = CounterPage.Engine(CounterPage.World()),
            CacheDir = cacheDir,
            NoCache = noCache,
            Agents = new Dictionary<string, AgentOptions>
            {
                ["default"] = model is null ? new AgentOptions() : new AgentOptions { Model = model },
            },
        };

    private static E2E.Reports.ReportStep ActStep(RunOutcome outcome) =>
        Assert.Single(RunProject.ResultByTitle(outcome, Title).Attempts[^1].Steps, step => step.Api == "agent.act");

    [Fact]
    public async Task Replays_a_recording_without_a_model_and_fails_before_replay_with_no_cache()
    {
        var project = RunProject.CreateProject();
        try
        {
            var recorded = await RunProject.RunExistingAsync(
                project,
                RunOptions(model: new NamedModel(CounterModel(), Source))
            );
            Assert.Equal(0, recorded.ExitCode);

            var replayed = await RunProject.RunExistingAsync(project, RunOptions());
            Assert.Equal(0, replayed.ExitCode);
            Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, ActStep(replayed).Cache?.Mode);

            var missed = await RunProject.RunExistingAsync(project, RunOptions(cacheDir: "empty-cache"));
            var missedError = Assert.Single(missed.Report.Run.Errors);
            Assert.Equal("MODEL_UNAVAILABLE", missedError.Code);
            Assert.Contains("agent.act", missedError.Message, StringComparison.Ordinal);

            var uncached = await RunProject.RunExistingAsync(project, RunOptions(noCache: true));
            Assert.Equal(["MODEL_UNAVAILABLE"], uncached.Report.Run.Errors.Select(error => error.Code));
            Assert.DoesNotContain(uncached.Report.Run.Results[0].Attempts[0].Steps, step => step.Api == "agent.act");
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>
    /// Partial: the port has no list reporter, so the "recorded with" line of the list is not checked; the trace page's line is checked in <c>TheStepsOnATracePageTests</c>.
    /// </summary>
    [Theory]
    [InlineData("same")]
    [InlineData("different")]
    [InlineData("legacy")]
    [InlineData("null")]
    [InlineData("invalid-model")]
    [InlineData("blank-model")]
    [InlineData("oversized-model")]
    public async Task Partial_Reports_recording_attribution_without_changing_replay(string mode)
    {
        var directory = TwoTapCounter.NewDirectory();
        await using (var recording = await StartAsync(directory, new NamedModel(CounterModel(), Source)))
        {
            await RunAsync(recording);
        }

        var file = Assert.Single(BillingSession.Entries(directory));
        Assert.Equal(Source, RecordingFiles.Entry(directory).RecordedBy);
        var known = mode is "same" or "different";
        if (!known)
        {
            RecordingFiles.SetLine(
                file,
                "  recordedBy",
                mode switch
                {
                    "legacy" => null,
                    "null" => "null",
                    "invalid-model" => "1",
                    "blank-model" => "\" \"",
                    _ => new string('x', 301),
                }
            );
        }

        var before = await File.ReadAllTextAsync(file);
        var replay = CounterModel();
        using var report = new ReportDirectory();
        StepRecord step;
        await using (
            var replaying = await StartAsync(
                directory,
                new NamedModel(replay, mode == "same" ? Source : "fake-loop/model-B"),
                report: report
            )
        )
        {
            step = await RunAsync(replaying);
        }

        Assert.Equal(0, replay.CallCount);
        Assert.Equal("self-finalized", step.Cache?.Mode);
        Assert.Equal(known ? Source : null, step.Cache?.RecordedBy);
        Assert.Null(step.Model);
        Assert.Equal(before, await File.ReadAllTextAsync(file));
        var wire = report.Step("agent.act");
        Assert.Equal("self-finalized", (string?)wire["cache"]!["mode"]);
        Assert.Equal(known ? "fake-loop" : null, (string?)wire["cache"]!["recordedBy"]?["provider"]);
        Assert.Equal(known ? "model-A" : null, (string?)wire["cache"]!["recordedBy"]?["model"]);
        Assert.Null(wire["model"]);
    }

    /// <summary>
    /// Partial: the port has no list reporter, so the lines the replay prints are not checked. A step whose executor reports no
    /// provider or model is attributed to the executor's name, as upstream's <c>StepAccounting.modelInfo</c> does.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Partial_Attributes_an_executor_to_its_configured_model_only(bool configured)
    {
        var directory = TwoTapCounter.NewDirectory();
        var calls = 0;
        var executor = new TestExecutor("mixed-model", async (context, token) =>
        {
            calls++;
            context.Budgets.RecordModelCall(
                configured ? new ExecutorModelCall { Provider = "fake-loop", ModelId = "text-model" } : null
            );
            var observation = await context.ObserveAsync();
            var target = TargetFor(observation.Text, "button \"Increment\"");
            await context.Actions.TapAsync(target, token);
            await context.Actions.TapAsync(target, token);
            context.Budgets.RecordModelCall(
                configured ? new ExecutorModelCall { Provider = "decision-provider", ModelId = "decision-model" } : null
            );
            return Passed("the counter shows 2", StatusExact("Counter", "2"));
        }) { Version = "1", Model = configured ? new NamedModel(CounterModel(), "fake-loop/text-model") : null };
        using var recordedReport = new ReportDirectory();
        await using (var recording = await StartAsync(directory, executor: executor, report: recordedReport))
        {
            await RunAsync(recording);
        }

        var file = Assert.Single(BillingSession.Entries(directory));
        var expected = configured ? "fake-loop/text-model" : null;
        Assert.Equal(expected, RecordingFiles.Entry(directory).RecordedBy);

        var recordedModel = recordedReport.Step("agent.act")["model"]!;
        Assert.Equal(2, (int)recordedModel["calls"]!);
        Assert.Equal(
            configured ? ("decision-provider", "decision-model") : ("mixed-model", "mixed-model"),
            ((string)recordedModel["provider"]!, (string)recordedModel["model"]!)
        );
        Assert.Equal("provider-default", (string?)recordedModel["endpoint"]);
        Assert.Equal("executor/mixed-model@1", (string?)recordedModel["adapterVersion"]);
        Assert.Equal("mixed-model/1", (string?)recordedModel["policyVersion"]);

        using var replayedReport = new ReportDirectory();
        StepRecord replayed;
        await using (var replaying = await StartAsync(directory, executor: executor, report: replayedReport))
        {
            replayed = await RunAsync(replaying);
        }

        Assert.Equal(1, calls);
        Assert.Equal(expected, replayed.Cache?.RecordedBy);
        var replayedCache = replayedReport.Step("agent.act")["cache"]!;
        Assert.Equal(configured ? "fake-loop" : null, (string?)replayedCache["recordedBy"]?["provider"]);
        Assert.Equal(configured ? "text-model" : null, (string?)replayedCache["recordedBy"]?["model"]);
    }
}
