// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.LocatorEngine;

/// <summary>
/// Upstream's <c>describe('LocatorEngine read retry contract')</c> (<c>packages/e2e/tests/unit/locator-engine.test.ts</c>). The port polls over one
/// observation per try, so the count of resolves is the count of observations; the engine tests run on a <see cref="ScriptedLocatorEngine"/>.
/// </summary>
public sealed class LocatorEngineReadRetryContractTests
{
    private static Screen ScreenOver(Func<Observation> observe, Action onObserve, TimeSpan actionTimeout) =>
        new(
            _ =>
            {
                onObserve();
                return Task.FromResult(observe());
            },
            (_, _, _) => Task.CompletedTask,
            () => CancellationToken.None,
            () => { },
            actionTimeout,
            actionTimeout
        );

    [Fact]
    public async Task Shares_the_original_deadline_with_a_resolution_after_a_stale_read()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var scripted = ScriptedLocatorEngine.Make(
            read:
            [
                node =>
                {
                    clock.Advance(TimeSpan.FromMilliseconds(60));
                    return ScriptedLocatorEngine.ReadStaleRetryable(node);
                },
            ],
            actionTimeout: TimeSpan.FromMilliseconds(100),
            clock: clock
        );

        Assert.Equal(
            ScriptedLocatorEngine.Node,
            SemanticNode.Of(await scripted.Engine.ReadAsync(ScriptedLocatorEngine.Expression, CancellationToken.None))
        );
        Assert.Equal([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(40)], scripted.ResolveTimeouts);
    }

    [Fact]
    public async Task Re_resolves_a_read_whose_ref_a_concurrent_resolution_superseded()
    {
        var scripted = ScriptedLocatorEngine.Make(
            read: [ScriptedLocatorEngine.ReadStaleRetryable, ScriptedLocatorEngine.ReadNode]
        );

        Assert.Equal(
            ScriptedLocatorEngine.Node,
            SemanticNode.Of(await scripted.Engine.ReadAsync(ScriptedLocatorEngine.Expression, CancellationToken.None))
        );
        Assert.Equal(2, scripted.Resolves);
        Assert.Equal(2, scripted.Reads);
    }

    [Fact]
    public async Task Translates_a_non_retryable_stale_read_without_retrying()
    {
        var scripted = ScriptedLocatorEngine.Make(read: [ScriptedLocatorEngine.ReadStale]);

        var error = await Assert.ThrowsAsync<TestException>(() =>
            scripted.Engine.ReadAsync(ScriptedLocatorEngine.Expression, CancellationToken.None)
        );

        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
        Assert.Equal(1, scripted.Reads);
    }

    [Fact]
    public async Task Polls_zero_matches_until_the_node_appears_then_reads_it()
    {
        var observations = 0;
        var node = new SemanticNode
        {
            Ref = "node-1",
            Role = "status",
            Name = "Total",
            Text = "42",
        };
        var screen = ScreenOver(
            () => new Observation { Route = "/", Roots = observations >= 3 ? [EngineHandleAdapter.ToNode(node)] : [] },
            () => observations++,
            TimeSpan.FromSeconds(5)
        );

        Assert.Equal("42", await screen.GetByRole("status").TextContentAsync());
        Assert.Equal(3, observations);
    }

    [Fact]
    public async Task Reads_zero_matches_again_at_20_and_50_ms_then_every_poll_tick_from_the_start()
    {
        var clock = new SteppingTime();
        var budgets = new List<TimeSpan>();
        var node = new SemanticNode
        {
            Ref = "node-1",
            Role = "status",
            Name = "Total",
        };
        var screen = new Screen(
            _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
            (_, _, _) => Task.CompletedTask,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1),
            clock: clock,
            locate: (_, budget, _) =>
            {
                budgets.Add(budget);
                return Task.FromResult<IReadOnlyList<EngineNode>>(
                    budgets.Count == 5 ? [EngineHandleAdapter.ToNode(node)] : []
                );
            }
        );

        var resolving = screen
            .GetByRole("status")
            .ResolveExactlyOneAsync(new Deadline(TimeSpan.FromSeconds(1), clock), CancellationToken.None);
        await clock.RunAsync(resolving.ContinueWith(_ => { }, TaskScheduler.Default));
        await resolving;

        Assert.Equal(
            [
                TimeSpan.FromMilliseconds(1_000),
                TimeSpan.FromMilliseconds(980),
                TimeSpan.FromMilliseconds(950),
                TimeSpan.FromMilliseconds(900),
                TimeSpan.FromMilliseconds(800),
            ],
            budgets
        );
    }

    [Fact]
    public async Task Gives_zero_matches_the_action_timeout_then_LOCATOR_NOT_FOUND()
    {
        var screen = ScreenOver(
            () => new Observation { Route = "/", Roots = [] },
            () => { },
            TimeSpan.FromMilliseconds(350)
        );
        var watch = Stopwatch.StartNew();

        var error = await Assert.ThrowsAsync<TestException>(() => screen.GetByRole("status").TextContentAsync());

        Assert.Equal("LOCATOR_NOT_FOUND", error.Code);
        Assert.True(watch.Elapsed >= TimeSpan.FromMilliseconds(300), "failed after " + watch.Elapsed);
    }
}
