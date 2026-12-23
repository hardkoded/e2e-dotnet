// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.AgentScrollSettle;

/// <summary>
/// A small scripted engine whose screen holds one row, "Final row", and whose perform hook is the test's own: upstream's
/// <c>createFakeEngine</c> in <c>agent-scroll-settle.test.ts</c>.
/// </summary>
internal sealed class ScrollSettleEngine
{
    private EngineHandle? _handle;

    public BoundingBox RowRect { get; set; } = new(0, 900, 100, 40);

    public bool RowHidden { get; set; }

    public Func<string, LocatorAction, OperationContext, Task>? PerformAction { get; set; }

    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "web",
                Observe = (context, options) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
                Locate = (expression, context) =>
                    Task.FromResult(LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden)),
                Perform = (nodeRef, action, context) =>
                    PerformAction is { } perform ? perform(nodeRef.Id, action, context) : Task.CompletedTask,
                Actions = ["swipe", "scrollIntoView"],
                Session = new EngineSessionSpec
                {
                    Open = (url, context) => Task.CompletedTask,
                    Back = context => Task.CompletedTask,
                    Restart = context => Task.CompletedTask,
                    Reset = context => Task.CompletedTask,
                },
            }
        );

    private Observation Observe() =>
        new()
        {
            Route = "/",
            Roots =
            [
                new SemanticNode(
                    new NodeRef("root", ""),
                    Role: "root",
                    Children:
                    [
                        new SemanticNode(
                            new NodeRef("row", ""),
                            Role: "button",
                            Name: "Final row",
                            Rect: RowRect,
                            States: RowHidden ? new SemanticNodeStates(Hidden: true) : null
                        ),
                    ]
                ),
            ],
            Viewport = new TraceViewport(390, 844),
        };
}

/// <summary>
/// Upstream's <c>agent-scroll-settle.test.ts</c> additions from e2e-inc/e2e#2178: the agent's scroll to text with an engine
/// that supports <c>scrollIntoView</c>, covering stale relocation, the 10-second cap, step timeout, hidden and moving
/// rows, interruption, and paging once more when a row is left past the edge.
/// </summary>
public sealed class ScrollIntoViewDuringAgentScrollTests
{
    private static async Task<(string? Thrown, string? Reported)> ScrollToFinalRow(
        ScrollSettleEngine engine,
        TimeSpan? actionTimeout = null,
        TimeSpan? stepTimeout = null,
        CancellationToken interrupt = default
    )
    {
        string? thrown = null;
        var executor = new TestExecutor("scroll-to-row", async (context, _) =>
        {
            await context.ObserveAsync();
            try
            {
                await context.Actions.ScrollUntilAsync("Final row", ScrollDirection.Down);
            }
            catch (E2EException exception)
            {
                thrown = exception.Code;
                throw;
            }

            return Passed("scrolled");
        });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine.Handle,
                AgentExecutor = executor,
                BaseUrl = "https://ledger.test",
                CacheEnabled = false,
                TestTitle = "reaches and taps the row",
                ActionTimeout = actionTimeout ?? E2EDefaults.ActionTimeout,
                AssertionTimeout = E2EDefaults.AssertionTimeout,
                StepTimeout = stepTimeout ?? TimeSpan.FromSeconds(60),
                TestTimeout = TimeSpan.FromSeconds(120),
            }
        );
        Exception? error = null;
        try
        {
            await session.Screen.NavigateAsync("/");
            await session.Agent.ActAsync("reach the final row", cancellationToken: interrupt);
        }
        catch (Exception exception)
        {
            error = exception;
        }

        session.Complete(error);
        var reported = session
            .Steps()
            .Where(step => step.Api == "agent.act")
            .Select(step => step.Error?.Code)
            .LastOrDefault();
        return (thrown ?? (error as E2EException)?.Code, reported);
    }

    [Fact]
    public async Task Reads_the_row_again_when_a_windowed_list_remounted_it_between_the_look_and_the_scroll_into_view()
    {
        var intoView = 0;
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is not LocatorAction.ScrollIntoView)
            {
                return Task.CompletedTask;
            }

            intoView += 1;
            if (intoView == 1)
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the row was remounted", retryable: true);
            }

            return Task.CompletedTask;
        };

        Assert.Equal((null, null), await ScrollToFinalRow(engine));
        Assert.Equal(2, intoView);
    }

    [Fact]
    public async Task Gives_the_scroll_into_view_at_most_10_seconds_and_finds_a_row_in_view_whose_scroll_runs_out_of_time()
    {
        var timeouts = new List<double>();
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = (_, action, context) =>
        {
            if (action is not LocatorAction.ScrollIntoView)
            {
                return Task.CompletedTask;
            }

            timeouts.Add((context.Timeout ?? TimeSpan.Zero).TotalMilliseconds);
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                "the element was still moving when the time ran out",
                retryable: false
            );
        };

        Assert.Equal((null, null), await ScrollToFinalRow(engine, actionTimeout: TimeSpan.FromSeconds(30)));
        Assert.Single(timeouts);
        Assert.True(timeouts[0] <= 10_000);
    }

    [Fact]
    public async Task Fails_with_the_step_timeout_when_the_step_runs_out_of_time_during_the_scroll_into_view()
    {
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = async (_, action, context) =>
        {
            if (action is not LocatorAction.ScrollIntoView)
            {
                return;
            }

            await Task.Delay(context.Timeout ?? TimeSpan.FromSeconds(1));
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                "the element was still moving when the time ran out",
                retryable: false
            );
        };

        var (thrown, reported) = await ScrollToFinalRow(engine, stepTimeout: TimeSpan.FromMilliseconds(1_500));
        Assert.Equal("STEP_TIMEOUT", thrown);
        Assert.Equal("STEP_TIMEOUT", reported);
    }

    [Fact]
    public async Task Does_not_accept_a_row_hidden_while_the_engine_fails_to_scroll_it_into_view()
    {
        var swipes = 0;
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is LocatorAction.Swipe)
            {
                swipes += 1;
                return Task.CompletedTask;
            }

            engine.RowHidden = true;
            throw new EngineException(
                EngineErrorCodes.NotActionable,
                "the element cannot be scrolled into view: it is still moving",
                retryable: false
            );
        };

        Assert.Equal(("LOCATOR_NOT_FOUND", "LOCATOR_NOT_FOUND"), await ScrollToFinalRow(engine));
        Assert.True(swipes > 0);
    }

    [Fact]
    public async Task Fails_as_cancelled_when_the_run_is_interrupted_while_the_engine_scrolls_a_row_into_view()
    {
        using var interrupt = new CancellationTokenSource();
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is LocatorAction.ScrollIntoView)
            {
                interrupt.Cancel();
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the scroll was cut short",
                    retryable: false
                );
            }

            return Task.CompletedTask;
        };

        var (thrown, _) = await ScrollToFinalRow(engine, interrupt: interrupt.Token);
        Assert.Equal("CANCELLED", thrown);
    }

    [Fact]
    public async Task Scrolls_a_moving_row_into_view_only_once_while_paging_toward_it_from_below_the_viewport()
    {
        var intoView = 0;
        var swipes = 0;
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 1_200, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is LocatorAction.ScrollIntoView)
            {
                intoView += 1;
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "the element cannot be scrolled into view: it is still moving",
                    retryable: false
                );
            }

            if (action is LocatorAction.Swipe)
            {
                swipes += 1;
                engine.RowRect = new BoundingBox(0, swipes >= 2 ? 20 : 900, 100, 40);
            }

            return Task.CompletedTask;
        };

        Assert.Equal((null, null), await ScrollToFinalRow(engine));
        Assert.Equal(1, intoView);
        Assert.Equal(2, swipes);
    }

    [Fact]
    public async Task Finds_a_row_in_view_that_keeps_moving_when_the_engine_refuses_to_scroll_it_into_view()
    {
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 20, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is LocatorAction.ScrollIntoView)
            {
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "the element cannot be scrolled into view: it is still moving",
                    retryable: false
                );
            }

            return Task.CompletedTask;
        };

        Assert.Equal((null, null), await ScrollToFinalRow(engine));
    }

    [Fact]
    public async Task Pages_once_more_when_the_scroll_into_view_leaves_a_row_past_the_edge_as_a_device_does_for_a_row_outside_any_scroll_container()
    {
        var swipes = 0;
        var engine = new ScrollSettleEngine { RowRect = new BoundingBox(0, 900, 100, 40) };
        engine.PerformAction = (_, action, _) =>
        {
            if (action is not LocatorAction.Swipe)
            {
                return Task.CompletedTask;
            }

            swipes += 1;
            if (swipes == 2)
            {
                engine.RowRect = new BoundingBox(0, 20, 100, 40);
            }

            return Task.CompletedTask;
        };

        Assert.Equal((null, null), await ScrollToFinalRow(engine));
        Assert.Equal(2, swipes);
    }
}
