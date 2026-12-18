// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.AgentStaleRelocation;

/// <summary>
/// Upstream's <c>agent-stale-relocation.test.ts</c>, <c>describe('agent action on a stale node')</c>: an agent action on a node the engine reports
/// stale is re-found and retried only when the engine says the action may be retried (<c>retryable</c>), never when it says the action must not
/// repeat.
/// </summary>
public sealed class AgentActionOnAStaleNodeTests
{
    private const string Title = "taps save";

    [Fact]
    public async Task Re_finds_the_node_and_retries_when_the_engine_says_the_action_may_be_retried()
    {
        var fake = new StaleOnce(retryable: true);

        var (failure, tappedId) = await TapSaveAsync(fake);

        Assert.Null(failure);
        Assert.Equal(2, fake.Performs);
        // The retry lands on the node of the newest observation, the one the relocation captured.
        Assert.Equal([tappedId, $"save-{fake.ObservesAtPerform[1]}"], fake.PerformedIds);
        Assert.NotEqual(fake.PerformedIds[0], fake.PerformedIds[1]);
    }

    [Fact]
    public async Task Neither_re_finds_the_node_nor_retries_when_the_engine_says_the_action_must_not_repeat()
    {
        var fake = new StaleOnce(retryable: false);

        var (failure, tappedId) = await TapSaveAsync(fake);

        // Upstream's failure (`toMatchObject` there): a LOCATOR_NOT_FOUND with the NODE_STALE as its cause, from the
        // engine-error translation of its agent steps (`translateEngineError`).
        var translated = Assert.IsType<AgentException>(failure);
        Assert.Equal("LOCATOR_NOT_FOUND", translated.Code);
        Assert.Equal("node became stale", translated.Message);
        var cause = Assert.IsType<EngineException>(translated.InnerException);
        Assert.Equal(EngineErrorCodes.NodeStale, cause.Code);
        Assert.Equal("the row remounted", cause.Message);
        Assert.Equal(1, fake.Performs);
        Assert.Equal([tappedId], fake.PerformedIds);

        // No extra observation after the one that produced `tappedId`, before the tap.
        Assert.Equal(tappedId, $"save-{fake.ObservesAtPerform[0]}");
    }

    /// <summary>Runs one agent step that observes and taps the current <c>save</c> node, keeping what the tap threw.</summary>
    private static async Task<(Exception? Failure, string TappedId)> TapSaveAsync(StaleOnce fake)
    {
        Exception? failure = null;
        var tappedId = "";
        var project = RunProject.CreateProject();
        try
        {
            var executor = new TestExecutor("test", async (context, token) =>
            {
                await context.ObserveAsync(cancellationToken: token);
                tappedId = $"save-{fake.Observes}";
                try
                {
                    await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    failure = cause;
                }

                return Passed("tapped");
            });
            await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(Title, session => session.Agent.ActAsync("tap save"))],
                    EngineHandle = fake.Handle,
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );
        }
        finally
        {
            project.Cleanup();
        }

        return (failure, tappedId);
    }

    /// <summary>An engine whose first tap is <c>NODE_STALE</c> with <c>retryable</c>, and whose second observation mounts a fresh node id.</summary>
    private sealed class StaleOnce
    {
        private int _observes;
        private int _performs;

        public StaleOnce(bool retryable)
        {
            Handle = EngineManifest.DefineEngine(
                new EngineSpec
                {
                    Name = "fake",
                    Version = "1",
                    Platform = "custom",
                    Observe = (_, _) =>
                    {
                        var count = Interlocked.Increment(ref _observes);
                        return Task.FromResult(
                            new EngineSnapshot(
                                new SemanticNode(
                                    new NodeRef("root", ""),
                                    Role: "document",
                                    Children:
                                    [
                                        new SemanticNode(
                                            new NodeRef($"save-{count}", ""),
                                            Role: "button",
                                            Name: "Save"
                                        ),
                                    ]
                                ),
                                new ViewportSize { Width = 1280, Height = 720 }
                            )
                        );
                    },
                    Actions = EngineActionKinds.Locator,
                    Perform = (nodeRef, _, _) =>
                    {
                        lock (PerformedIds)
                        {
                            PerformedIds.Add(nodeRef.Id);
                            ObservesAtPerform.Add(Observes);
                        }

                        return Interlocked.Increment(ref _performs) == 1
                            ? throw new EngineException(EngineErrorCodes.NodeStale, "the row remounted", retryable)
                            : Task.CompletedTask;
                    },
                }
            );
        }

        public EngineHandle Handle { get; }

        public List<string> PerformedIds { get; } = [];

        /// <summary>How many observations had been taken when each perform ran.</summary>
        public List<int> ObservesAtPerform { get; } = [];

        public int Observes => Volatile.Read(ref _observes);

        public int Performs => Volatile.Read(ref _performs);
    }
}
