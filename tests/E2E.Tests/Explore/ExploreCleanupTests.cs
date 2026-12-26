// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Agent;
using E2E.Tests.AgentAct;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>
/// .NET-only: what <c>e2e explore</c> reports when the engine's <c>finish</c> hook fails, or a service fails to stop, including while a
/// caller's cancel runs the teardown. Upstream runs the exploration as a run, which records a cleanup failure as a run error and folds it
/// into the exit code (<c>run/runner.ts</c>, <c>currentExitCode</c>); the port's exploration has no runner, so these read the outcome
/// <see cref="Explorer.ExploreAsync"/> returns or the report its cancelled call left. No upstream <c>it</c> covers it.
/// </summary>
[Collection(ExploreCollection.Name)]
public sealed class ExploreCleanupTests
{
    private static Engine<object> FinishFailing(Exception failure) =>
        ExploreHarness.Engine().Engine with
        {
            Prepare = _ =>
                Task.FromResult(new EnginePrepareResult<object> { Dispose = _ => Task.FromException(failure) }),
        };

    private static ExploreModel Finishing() =>
        new(_ => ExploreModel.Finish("Looked."), _ => ExploreModel.Done("passed", "unused"));

    private static ExploreModel BlockingAfterAStep() =>
        new(_ => ExploreModel.Step("Counter", "Look at the counter"), _ => ModelResponses.Call("observe", new { }));

    private static string ReportFileOf(string root) => Path.Combine(root, ".e2e", "report.json");

    private static async Task<JsonNode> ReadReportAsync(string root) =>
        JsonNode.Parse(await File.ReadAllTextAsync(ReportFileOf(root)))!;

    private static async IAsyncEnumerable<object> StopThrows(string message)
    {
        await Task.Yield();
        yield return new object();
        throw new InvalidOperationException(message);
    }

    [Fact]
    public async Task Returns_the_outcome_with_a_failed_finish_as_an_infrastructure_error()
    {
        var outcome = await Explorer.ExploreAsync(
            Options(
                TempRoot(),
                Finishing().Model,
                [],
                engine: FinishFailing(new InvalidOperationException("lease release refused"))
            )
        );

        Assert.Equal(3, outcome.ExitCode);
        Assert.Equal(RunStatus.Failed, outcome.Status);
        var error = Assert.IsType<EngineException>(outcome.Error);
        Assert.Equal(EngineErrorCodes.EngineFailure, error.Code);
        Assert.Contains("lease release refused", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, outcome.Report!.Run.ExitCode);
        Assert.Contains(outcome.Report.Run.Errors, recorded =>
            recorded.Phase == ErrorPhase.Cleanup
            && recorded.Message.Contains("lease release refused", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Keeps_the_findings_verdict_in_the_outcome_when_finish_fails_too()
    {
        var plans = 0;
        var model = new ExploreModel(
            _ =>
                ++plans == 1 ? ExploreModel.Step("Counter", "Look at the counter") : ExploreModel.Finish("One defect."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding())
                    : ExploreModel.Done("passed", "Looked")
        );
        var outcome = await Explorer.ExploreAsync(
            Options(
                TempRoot(),
                model.Model,
                [],
                engine: FinishFailing(new InvalidOperationException("lease release refused"))
            )
        );

        Assert.Single(outcome.Explore.Findings);
        Assert.NotNull(outcome.Error);
        Assert.Equal(3, outcome.ExitCode);
    }

    [Fact]
    public async Task Redacts_the_secrets_in_an_e2e_error_a_failed_finish_throws()
    {
        var credentials = new Dictionary<string, UserCredential>
        {
            ["ada"] = new("ada@example.test", Secret.Create("password", "bookworm")),
        };
        var failure = new EngineException("CLEANUP_TIMEOUT", "release refused for bookworm");
        var outcome = await Explorer.ExploreAsync(
            Options(TempRoot(), Finishing().Model, [], engine: FinishFailing(failure), credentials: credentials)
        );

        var error = Assert.IsType<EngineException>(outcome.Error);
        Assert.Equal("CLEANUP_TIMEOUT", error.Code);
        Assert.DoesNotContain("bookworm", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_a_failed_finish_as_a_cleanup_error_when_the_caller_cancels_the_exploration()
    {
        const string message = "lease release refused while the exploration was interrupted";
        var facts = new ConcurrentQueue<RunEventFact>();
        var root = TempRoot();
        using var controller = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Explorer.ExploreAsync(
                Options(
                    root,
                    BlockingAfterAStep().Model,
                    [],
                    engine: FinishFailing(new InvalidOperationException(message)),
                    onEvent: runEvent =>
                    {
                        facts.Enqueue(runEvent.Fact);
                        if (runEvent.Fact is ExploreEvent { Progress: ExploreProgress.StepStarted })
                        {
                            controller.Cancel();
                        }
                    }
                ),
                controller.Token
            )
        );

        var report = ReportSerializer.Read((await ReadReportAsync(root)).AsObject());
        Assert.Equal(130, report.Run.ExitCode);
        Assert.Equal(ReportRunStatus.Interrupted, report.Run.Status);
        Assert.Contains(report.Run.Errors, recorded =>
            recorded.Phase == ErrorPhase.Cleanup
            && recorded.Code == "ENGINE_FAILURE"
            && recorded.Message.Contains(message, StringComparison.Ordinal)
        );
        Assert.Contains(facts.OfType<RunErrorEvent>(), runError =>
            runError.Error.Message.Contains(message, StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Records_a_service_stop_failure_as_a_cleanup_error_when_the_caller_cancels_the_exploration()
    {
        const string message = "could not flush the inbox while the exploration was interrupted";
        var facts = new ConcurrentQueue<RunEventFact>();
        var root = TempRoot();
        var config = ExploreHarness.Config(root).WithService("inbox", Define.DefineService(_ => StopThrows(message)));
        using var controller = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Explorer.ExploreAsync(Options(root, BlockingAfterAStep().Model, [], config: config, onEvent: runEvent =>
                {
                    facts.Enqueue(runEvent.Fact);
                    if (runEvent.Fact is ExploreEvent { Progress: ExploreProgress.StepStarted })
                    {
                        controller.Cancel();
                    }
                }), controller.Token)
        );

        var report = ReportSerializer.Read((await ReadReportAsync(root)).AsObject());
        Assert.Equal(130, report.Run.ExitCode);
        Assert.Equal(ReportRunStatus.Interrupted, report.Run.Status);
        Assert.Contains(report.Run.Errors, recorded =>
            recorded.Phase == ErrorPhase.Cleanup
            && recorded.Code == "SERVICE_STOP_FAILED"
            && recorded.Message.Contains(message, StringComparison.Ordinal)
        );
        Assert.Contains(facts.OfType<RunErrorEvent>(), runError =>
            runError.Error.Message.Contains(message, StringComparison.Ordinal)
        );
    }
}
