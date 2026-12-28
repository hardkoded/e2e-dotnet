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

    [Fact]
    public async Task Re_finds_a_repeated_control_by_its_container_when_a_layout_shift_makes_the_first_tap_stale()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string offer) =>
            ContainerNode(
                $"row-{offer}-{gen}",
                "listitem",
                TextNode($"label-{offer}-{gen}", $"Offer {offer}"),
                ButtonNode($"btn-{offer}-{gen}", "Reserve now")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        var shifted = counts.Performs > 0;
                        SemanticNode[] rows = shifted
                            ? [Row(gen, "C"), Row(gen, "B"), Row(gen, "A")]
                            : [Row(gen, "A"), Row(gen, "B"), Row(gen, "C")];
                        SemanticNode[] extra = shifted ? [TextNode($"chat-{gen}", "Chat with us")] : [];
                        return Task.FromResult(Snapshot([.. extra, .. rows]));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "shifted under pointer",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "reserve offer B", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"btn-B-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("reserved");
        });
        Assert.Null(failure);
        Assert.Equal(2, counts.Performs);
        Assert.Equal([tappedId, $"btn-B-{counts.ObservesAtPerform[1]}"], performedIds);
        Assert.NotEqual(performedIds[0], performedIds[1]);
    }

    [Fact]
    public async Task Fails_closed_when_a_targeted_row_vanishes_and_another_row_shares_the_same_container_label()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string key, string label) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Delete")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows =
                            counts.Performs > 0
                                ? [Row(gen, "p2", "Pending"), Row(gen, "d1", "Done")]
                                : [Row(gen, "p1", "Pending"), Row(gen, "p2", "Pending"), Row(gen, "d1", "Done")];
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "row vanished", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "delete first pending row", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"btn-p1-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("deleted");
        });
        AssertNotFound(failure);
        Assert.Equal(1, counts.Performs);
        Assert.Equal([tappedId], performedIds);
    }

    [Fact]
    public async Task Follows_a_globally_unique_testId_across_reordered_positional_row_labels_and_fails_closed_if_that_testId_disappears()
    {
        async Task<(Exception? Failure, Counts Counter, List<string> PerformedIds, string TappedId)> Run(
            string secondScreen
        )
        {
            var counts = new Counts();
            var performedIds = counts.PerformedIds;
            SemanticNode Row(int gen, string rank, string item) =>
                ContainerNode(
                    $"row-{rank}-{gen}",
                    "listitem",
                    TextNode($"rank-{rank}-{gen}", rank),
                    ButtonNode($"btn-{item}-{gen}", "Open", $"item-{item}")
                );
            var engine = TestEngines.Of(
                "fake",
                () =>
                    new EngineSessionHandle
                    {
                        Observe = (_, _) =>
                        {
                            var gen = counts.Observe();
                            if (counts.Performs == 0)
                            {
                                return Task.FromResult(Snapshot([Row(gen, "1", "alpha"), Row(gen, "2", "beta")]));
                            }

                            SemanticNode[] rows =
                                secondScreen == "reordered"
                                    ? [Row(gen, "1", "beta"), Row(gen, "2", "alpha")]
                                    : [Row(gen, "1", "beta")];
                            return Task.FromResult(Snapshot(rows));
                        },
                        Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                        Perform = (nodeRef, _, _) =>
                        {
                            if (counts.Record(nodeRef.Id) == 1)
                            {
                                throw new EngineException(
                                    EngineErrorCodes.NodeStale,
                                    "rows reordered",
                                    retryable: true
                                );
                            }

                            return Task.CompletedTask;
                        },
                    },
                platform: "custom"
            );
            Exception? failure = null;
            var tappedId = "";
            await ActAsync(engine, "open alpha", async (context, token) =>
            {
                await context.ObserveAsync(cancellationToken: token);
                tappedId = $"btn-alpha-{counts.Observes}";
                try
                {
                    await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    failure = cause;
                }

                return Passed("opened");
            });
            return (failure, counts, performedIds, tappedId);
        }

        var reordered = await Run("reordered");
        Assert.Null(reordered.Failure);
        Assert.Equal(2, reordered.Counter.Performs);
        Assert.Equal(
            [reordered.TappedId, $"btn-alpha-{reordered.Counter.ObservesAtPerform[1]}"],
            reordered.PerformedIds
        );

        var replaced = await Run("replaced");
        AssertNotFound(replaced.Failure);
        Assert.Equal(1, replaced.Counter.Performs);
        Assert.Equal([replaced.TappedId], replaced.PerformedIds);
    }

    [Fact]
    public async Task Fails_closed_when_two_rows_share_a_testId_and_the_targeted_row_disappears()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string offer) =>
            ContainerNode(
                $"row-{offer}-{gen}",
                "listitem",
                TextNode($"label-{offer}-{gen}", $"Offer {offer}"),
                ButtonNode($"btn-{offer}-{gen}", "Reserve now", "reserve-btn")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs > 0 ? [Row(gen, "A")] : [Row(gen, "A"), Row(gen, "B")];
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "offer B disappeared",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "reserve offer B", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"btn-B-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("reserved");
        });
        AssertNotFound(failure);
        Assert.Equal(1, counts.Performs);
        Assert.Equal([tappedId], performedIds);
    }

    [Theory]
    [InlineData("scroll")]
    [InlineData("scrollTo")]
    public async Task Re_finds_a_list_and_retries_a_rerendered_scroll_action_when_the_engine_says_the_action_may_be_retried(
        string action
    )
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode List(int gen) => new(new NodeRef($"feed-{gen}", ""), Role: "list", Name: "Feed", TestId: "feed");
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) => Task.FromResult(Snapshot(List(counts.Observe()))),
                    Actions = new EngineActions { Kinds = ["swipe", "scrollIntoView"] },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "the list remounted",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var scrolledId = "";
        await ActAsync(engine, "scroll feed", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            scrolledId = $"feed-{counts.Observes}";
            try
            {
                if (action == "scroll")
                {
                    await context
                        .Actions.ScrollAsync(
                            new ExecutorTarget(scrolledId),
                            ScrollDirection.Down,
                            cancellationToken: token
                        )
                        .ConfigureAwait(false);
                }
                else
                {
                    await context.Actions.ScrollToAsync(new ExecutorTarget(scrolledId), token).ConfigureAwait(false);
                }
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("scrolled");
        });
        Assert.Null(failure);
        Assert.Equal(2, counts.Performs);
        Assert.Equal([scrolledId, $"feed-{counts.ObservesAtPerform[1]}"], performedIds);
        Assert.NotEqual(performedIds[0], performedIds[1]);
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
                    EngineDefinition = fake.Engine,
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

    [Fact]
    public async Task Preserves_original_twin_evidence_across_two_stale_retries()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string item) =>
            ContainerNode(
                $"row-{item}-{gen}",
                "listitem",
                TextNode($"label-{item}-{gen}", label),
                ButtonNode($"btn-{item}-{gen}", "Open", $"item-{item}")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha"), Row(gen, "Archive", "beta")],
                            1 => [Row(gen, "Inbox", "alpha")],
                            _ => [Row(gen, "Inbox", "beta"), Row(gen, "Archive", "gamma")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Records_twin_evidence_seen_on_an_intermediate_retry_so_a_later_retry_does_not_fall_back_to_that_twin()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string item) =>
            ContainerNode(
                $"row-{item}-{gen}",
                "listitem",
                TextNode($"label-{item}-{gen}", label),
                ButtonNode($"btn-{item}-{gen}", "Open", $"item-{item}")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha")],
                            1 => [Row(gen, "Inbox", "alpha"), Row(gen, "Archive", "beta")],
                            _ => [Row(gen, "Inbox", "beta")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejects_semantic_fallback_when_newly_appeared_twins_exist_on_the_fresh_observation()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key, string testId) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open", testId)
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha", "item-alpha")],
                            1 => [Row(gen, "Archive", "alpha", "item-alpha")],
                            _ =>
                            [
                                Row(gen, "Inbox", "beta", "item-beta"),
                                Row(gen, "Archive", "alpha", "item-alpha-v2"),
                            ],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preserves_a_unique_testId_acquired_during_an_earlier_stale_retry_when_the_control_moves_containers()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key, string? testId = null) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open", testId)
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha")],
                            1 => [Row(gen, "Inbox", "alpha", "item-alpha")],
                            _ => [Row(gen, "Inbox", "beta", "item-beta"), Row(gen, "Archive", "alpha", "item-alpha")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        Assert.Null(failure);
        Assert.Equal(3, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Remembers_that_a_testId_was_shared_across_containers_even_after_an_intermediate_retry_shows_only_one_row()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open", "open-btn")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha"), Row(gen, "Archive", "beta")],
                            1 => [Row(gen, "Inbox", "alpha")],
                            _ => [Row(gen, "Archive", "beta")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Does_not_let_a_newly_acquired_testId_cross_containers_when_another_control_previously_held_that_testId()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key, string? testId = null) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open", testId)
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 =>
                            [
                                Row(gen, "Inbox", "alpha"),
                                Row(gen, "Archive", "beta", "open-btn"),
                                Row(gen, "Spam", "charlie", "open-btn"),
                                Row(gen, "Drafts", "delta", "other"),
                            ],
                            1 => [Row(gen, "Inbox", "alpha", "open-btn"), Row(gen, "Drafts", "delta", "other")],
                            _ => [Row(gen, "Archive", "beta", "open-btn"), Row(gen, "Drafts", "delta", "other")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Still_relocates_uncontained_buttons_with_distinct_names_that_share_a_testId()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        return Task.FromResult(
                            Snapshot(
                                ButtonNode($"save-{gen}", "Save", "action"),
                                ButtonNode($"cancel-{gen}", "Cancel", "action")
                            )
                        );
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "buttons remounted", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "tap save", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"save-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("saved");
        });
        Assert.Null(failure);
        Assert.Equal(2, counts.Performs);
        Assert.Equal([tappedId, $"save-{counts.ObservesAtPerform[1]}"], performedIds);
        Assert.NotEqual(performedIds[0], performedIds[1]);
    }

    [Fact]
    public async Task Still_relocates_a_globally_unique_control_without_a_testId_when_its_container_label_changes_during_re_render()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        return Task.FromResult(
                            Snapshot(
                                ContainerNode(
                                    $"dialog-{gen}",
                                    "dialog",
                                    TextNode($"title-{gen}", counts.Performs > 0 ? "Results" : "Loading..."),
                                    ButtonNode($"save-{gen}", "Save")
                                )
                            )
                        );
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "dialog re-rendered",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "tap save", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"save-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("saved");
        });
        Assert.Null(failure);
        Assert.Equal(2, counts.Performs);
        Assert.Equal([tappedId, $"save-{counts.ObservesAtPerform[1]}"], performedIds);
        Assert.NotEqual(performedIds[0], performedIds[1]);
    }

    [Fact]
    public async Task Does_not_fall_back_globally_when_a_control_without_a_testId_had_twins_on_an_earlier_observation()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows = counts.Performs switch
                        {
                            0 => [Row(gen, "Inbox", "alpha"), Row(gen, "Archive", "beta")],
                            1 => [Row(gen, "Inbox", "alpha")],
                            _ => [Row(gen, "Archive", "beta")],
                        };
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) <= 2)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "screen changed", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget($"btn-alpha-{counts.Observes}"), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(2, counts.Performs);
        Assert.All(performedIds, id => Assert.StartsWith("btn-alpha-", id, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Rejects_global_strict_ambiguity_even_when_another_differently_named_control_previously_shared_the_raw_testId()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string label, string key, string name) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", name, "action")
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows =
                            counts.Performs > 0
                                ? [Row(gen, "Inbox", "gamma", "Open"), Row(gen, "Archive", "alpha", "Open")]
                                : [Row(gen, "Inbox", "alpha", "Open"), Row(gen, "Archive", "beta", "Cancel")];
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "duplicate appeared",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"btn-alpha-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(1, counts.Performs);
        Assert.Equal([tappedId], performedIds);
    }

    [Fact]
    public async Task Rejects_positional_row_labels_numbers_ordinals_Rank_N_when_controls_have_no_unique_testId()
    {
        foreach (
            var (first, second, withMenu) in new[]
            {
                ("1", "2", false),
                ("1st", "2nd", false),
                ("Rank 1", "Rank 2", false),
                ("Rank 1", "Rank 2", true),
            }
        )
        {
            var counts = new Counts();
            var performedIds = counts.PerformedIds;
            SemanticNode Row(int gen, string rank, string item)
            {
                var row = ContainerNode(
                    $"row-{rank}-{gen}",
                    "listitem",
                    TextNode($"rank-{rank}-{gen}", rank),
                    ButtonNode($"btn-{item}-{gen}", "Open")
                );
                return withMenu
                    ? row with
                    {
                        Children = [.. row.Children!, ButtonNode($"more-{row.Ref.Id}", "More")],
                    }
                    : row;
            }
            var engine = TestEngines.Of(
                "fake",
                () =>
                    new EngineSessionHandle
                    {
                        Observe = (_, _) =>
                        {
                            var gen = counts.Observe();
                            SemanticNode[] rows =
                                counts.Performs > 0
                                    ? [Row(gen, first, "beta"), Row(gen, second, "alpha")]
                                    : [Row(gen, first, "alpha"), Row(gen, second, "beta")];
                            return Task.FromResult(Snapshot(rows));
                        },
                        Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                        Perform = (nodeRef, _, _) =>
                        {
                            if (counts.Record(nodeRef.Id) == 1)
                            {
                                throw new EngineException(EngineErrorCodes.NodeStale, "rows swapped", retryable: true);
                            }

                            return Task.CompletedTask;
                        },
                    },
                platform: "custom"
            );
            Exception? failure = null;
            var tappedId = "";
            await ActAsync(engine, $"open {first} row", async (context, token) =>
            {
                await context.ObserveAsync(cancellationToken: token);
                tappedId = $"btn-alpha-{counts.Observes}";
                try
                {
                    await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    failure = cause;
                }

                return Passed("opened");
            });
            Assert.True(failure is E2EException { Code: "LOCATOR_NOT_FOUND" }, first);
            Assert.True(counts.Performs == 1, first);
            Assert.True(performedIds.SequenceEqual([tappedId]), first);
        }
    }

    [Fact]
    public async Task Stops_when_a_previously_unique_testId_becomes_globally_ambiguous_instead_of_falling_back_to_another_control_in_the_old_container()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        SemanticNode Row(int gen, string key, string label, string testId) =>
            ContainerNode(
                $"row-{key}-{gen}",
                "listitem",
                TextNode($"label-{key}-{gen}", label),
                ButtonNode($"btn-{key}-{gen}", "Open", testId)
            );
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        SemanticNode[] rows =
                            counts.Performs > 0
                                ?
                                [
                                    Row(gen, "other", "Offer A", "item-other"),
                                    Row(gen, "dup1", "Offer B", "item-alpha"),
                                    Row(gen, "dup2", "Offer C", "item-alpha"),
                                ]
                                : [Row(gen, "alpha", "Offer A", "item-alpha")];
                        return Task.FromResult(Snapshot(rows));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "duplicated testId", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "open alpha", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"btn-alpha-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("opened");
        });
        AssertNotFound(failure);
        Assert.Equal(1, counts.Performs);
        Assert.Equal([tappedId], performedIds);
    }

    [Fact]
    public async Task Still_relocates_an_exact_testId_match_on_unnamed_buttons_that_share_a_minted_ID_shape()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        return Task.FromResult(
                            Snapshot(
                                ButtonNode($"del-1-{gen}", testId: "delete-a1b2c3d4"),
                                ButtonNode($"del-2-{gen}", testId: "delete-d4c3b2a1")
                            )
                        );
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(EngineErrorCodes.NodeStale, "button remounted", retryable: true);
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "delete first item", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"del-1-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("deleted");
        });
        Assert.Null(failure);
        Assert.Equal(2, counts.Performs);
        Assert.Equal([tappedId, $"del-1-{counts.ObservesAtPerform[1]}"], performedIds);
        Assert.NotEqual(performedIds[0], performedIds[1]);
    }

    [Fact]
    public async Task Fails_closed_instead_of_guessing_by_position_when_uncontained_identical_twins_go_stale()
    {
        var counts = new Counts();
        var performedIds = counts.PerformedIds;
        var engine = TestEngines.Of(
            "fake",
            () =>
                new EngineSessionHandle
                {
                    Observe = (_, _) =>
                    {
                        var gen = counts.Observe();
                        var nodes = Enumerable
                            .Range(0, 3)
                            .Select(index => ButtonNode($"add-{index}-{gen}", "Add"))
                            .ToArray();
                        return Task.FromResult(Snapshot(nodes));
                    },
                    Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
                    Perform = (nodeRef, _, _) =>
                    {
                        if (counts.Record(nodeRef.Id) == 1)
                        {
                            throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "shifted under pointer",
                                retryable: true
                            );
                        }

                        return Task.CompletedTask;
                    },
                },
            platform: "custom"
        );
        Exception? failure = null;
        var tappedId = "";
        await ActAsync(engine, "tap second add", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            tappedId = $"add-1-{counts.Observes}";
            try
            {
                await context.Actions.TapAsync(new ExecutorTarget(tappedId), token);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                failure = cause;
            }

            return Passed("added");
        });
        AssertNotFound(failure);
        Assert.Equal(1, counts.Performs);
        Assert.Equal([tappedId], performedIds);
    }

    /// <summary>Runs an agent step through <paramref name="run"/> with a fake engine, as upstream's <c>attemptFixtures</c> does.</summary>
    private static async Task ActAsync(
        Engine<object> handle,
        string instruction,
        Func<StepExecutorContext, CancellationToken, Task<StepVerdict>> run
    )
    {
        var project = RunProject.CreateProject();
        try
        {
            var executor = new TestExecutor("test", run);
            await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest(Title, session => session.Agent.ActAsync(instruction))],
                    EngineDefinition = handle,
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
    }

    private static void AssertNotFound(Exception? failure) =>
        Assert.Equal("LOCATOR_NOT_FOUND", Assert.IsAssignableFrom<E2EException>(failure).Code);

    /// <summary>
    /// Upstream's <c>snapshot</c> helper: the nodes under the screen root. The port's session treats the engine's root as the screen
    /// wrapper and indexes its children, so the nodes always sit under a stable <c>root</c>.
    /// </summary>
    private static EngineSnapshot Snapshot(params SemanticNode[] nodes) =>
        new(new SemanticNode(new NodeRef("root", ""), Role: "root", Children: nodes), SnapshotViewport);

    private static ViewportSize SnapshotViewport => new() { Width = 1280, Height = 720 };

    private static SemanticNode TextNode(string id, string text) => new(new NodeRef(id, ""), Role: "text", Text: text);

    private static SemanticNode ButtonNode(string id, string? name = null, string? testId = null) =>
        new(new NodeRef(id, ""), Role: "button", Name: name, TestId: testId);

    private static SemanticNode ContainerNode(string id, string role, params SemanticNode[] children) =>
        new(new NodeRef(id, ""), Role: role, Children: children);

    /// <summary>The <c>counts</c> object and performed ids upstream's stale relocation tests share.</summary>
    private sealed class Counts
    {
        private int _observes;
        private int _performs;

        public int Observes => Volatile.Read(ref _observes);

        public int Performs => Volatile.Read(ref _performs);

        public List<string> PerformedIds { get; } = [];

        public List<int> ObservesAtPerform { get; } = [];

        public int Observe() => Interlocked.Increment(ref _observes);

        public int Record(string id)
        {
            lock (PerformedIds)
            {
                PerformedIds.Add(id);
                ObservesAtPerform.Add(Observes);
            }

            return Interlocked.Increment(ref _performs);
        }
    }

    /// <summary>An engine whose first tap is <c>NODE_STALE</c> with <c>retryable</c>, and whose second observation mounts a fresh node id.</summary>
    private sealed class StaleOnce
    {
        private int _observes;
        private int _performs;

        public StaleOnce(bool retryable)
        {
            Engine = TestEngines.Of(
                "fake",
                () =>
                    new EngineSessionHandle
                    {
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
                        Actions = new EngineActions { Kinds = EngineActionKinds.Locator },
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
                    },
                platform: "custom"
            );
        }

        public Engine<object> Engine { get; }

        public List<string> PerformedIds { get; } = [];

        /// <summary>How many observations had been taken when each perform ran.</summary>
        public List<int> ObservesAtPerform { get; } = [];

        public int Observes => Volatile.Read(ref _observes);

        public int Performs => Volatile.Read(ref _performs);
    }
}
