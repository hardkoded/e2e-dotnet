// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Bidi.Tests.Actions.PointerSteps;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('tap on a moving element')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class TapOnAMovingElementTests
{
    private static NodeHome Home(E2E.Bidi.Tab tab) => new(tab, "top", "n1");

    private static Task Tap(E2E.Bidi.Tab tab, global::E2E.Bidi.Budget budget) =>
        budget.RunAsync(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(
                new ActionContext(".", _ => Home(tab)),
                Home(tab),
                new LocatorAction.Tap(),
                budget
            )
        );

    [Fact]
    public async Task Waits_for_the_element_to_stop_moving_and_clicks_where_it_settled()
    {
        var reads = 0;
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            Boxes(() =>
            {
                var read = Interlocked.Increment(ref reads);
                return read < 3 ? (read * 50, 10, true) : (200, 10, false);
            }),
            ActionsFixtures.NullValue
        );
        await Tap(page.Tab, ActionsFixtures.BudgetFor("tap"));
        Assert.Equal(3, Volatile.Read(ref reads));
        Assert.Equal(["move 210,20", "pointerDown", "pointerUp"], Pointer(page.Inputs));
    }

    // .NET-only figures: upstream drives this with vi.useFakeTimers; on the real clock the shared 1000 ms budget leaves only a
    // 100 ms margin between the wait's deadline and the operation's, which parallel test load can eat (the failure then reads
    // OPERATION_TIMEOUT). A 5000 ms budget raises the margin to its 250 ms cap; the assertions are upstream's unchanged.
    [Fact]
    public async Task Times_out_saying_the_element_is_still_moving_when_it_never_stops()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            Boxes(() => (10, 10, true)),
            ActionsFixtures.NullValue
        );
        using var budget = new global::E2E.Bidi.Budget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(5000) },
            "tap"
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(page.Tab, budget));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("still moving", failure.Message);
        Assert.Empty(page.Inputs);
    }

    // A read that answers after the wait's deadline would otherwise run into the operation's own, which reports a bare timeout.
    // .NET-only: upstream drives this with vi.useFakeTimers; the wait and its reads run on the real clock here, with the same figures.
    [Fact]
    public async Task Still_says_the_element_is_moving_when_slow_reads_run_past_the_timeout()
    {
        var answer = Boxes(() => (10, 10, true));
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            async (name, _) =>
            {
                if (name == "stableBox")
                {
                    await Task.Delay(250);
                }

                return answer(name);
            },
            ActionsFixtures.NullValue
        );

        // 1050 ms: the wait gives up at 945 ms, and its last read starts at 900 ms, on the poll's 100 ms beat, with 45 ms left.
        using var budget = new global::E2E.Bidi.Budget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(1050) },
            "tap"
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(page.Tab, budget));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("still moving", failure.Message);
        Assert.Empty(page.Inputs);
    }

    [Fact]
    public async Task Fails_as_disabled_not_moving_when_a_disabled_element_keeps_moving()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            Boxes(() => (10, 10, true), () => false),
            ActionsFixtures.NullValue
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(page.Tab, ActionsFixtures.BudgetFor("tap")));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("it is disabled", failure.Message);
        Assert.Empty(page.Inputs);
    }

    [Fact]
    public async Task Does_not_scroll_to_a_disabled_element()
    {
        var calls = new List<string>();
        var answers = Boxes(() => (10, 10, false), () => false);
        await using var page = await ActionsFixtures.ScriptedTabAsync(
            name =>
            {
                lock (calls)
                {
                    calls.Add(name);
                }

                return answers(name);
            },
            ActionsFixtures.NullValue
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => Tap(page.Tab, ActionsFixtures.BudgetFor("tap")));
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        lock (calls)
        {
            Assert.DoesNotContain(calls, name => name.StartsWith("scroll", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Waits_to_click_until_an_element_disabled_during_scroll_is_enabled_again()
    {
        var disabled = false;
        int? inputsWhenEnabled = null;
        ScriptedTab? page = null;
        var answers = Boxes(() => (10, 10, false), () => !Volatile.Read(ref disabled));
        page = await ActionsFixtures.ScriptedTabAsync(
            name =>
            {
                // The app disables the element as it scrolls in, and enables it again 150 ms later.
                if (name == "scrollIntoViewIfNeeded" && inputsWhenEnabled is null)
                {
                    Volatile.Write(ref disabled, true);
                    _ = Task.Delay(150)
                        .ContinueWith(
                            _ =>
                            {
                                Volatile.Write(ref disabled, false);
                                inputsWhenEnabled = page!.Inputs.Count;
                            },
                            TaskScheduler.Default
                        );
                }

                return answers(name);
            },
            ActionsFixtures.NullValue
        );
        await using var disposable = page;
        await Tap(page.Tab, ActionsFixtures.BudgetFor("tap"));
        Assert.Equal(0, inputsWhenEnabled);
        Assert.Equal(["move 20,20", "pointerDown", "pointerUp"], Pointer(page.Inputs));
    }
}
