// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TraceReplay;

namespace E2E.Tests.ExpectStaleRead;

/// <summary>
/// Upstream's <c>expect-stale-read.test.ts</c>, <c>describe('a read superseded by a concurrent lookup')</c>: a lookup another one superseded
/// still answers the node it matched, so a matcher or <c>waitFor</c> that accepts absence never passes on a node that is still there. The
/// fake screen mints a revision per lookup, as the session adapter does for upstream's <c>screenOver</c>.
/// </summary>
public sealed class ReadSupersededByAConcurrentLookupTests
{
    private const string BannerRef = "banner";

    /// <summary>
    /// A screen that always shows the banner, with lookups answered together in pairs: the second supersedes the first one's ref before it
    /// is read. Only the first <paramref name="racedPairs"/> pairs race.
    /// </summary>
    private static Locator RacedScreen(int racedPairs = 1)
    {
        // Upstream's useFakeTime(): the poll intervals and the 300 ms budget elapse at once, so a slow runner cannot change how many
        // reads a poll gets.
        var clock = new AutoAdvanceClock();
        var lookups = 0;
        TaskCompletionSource? together = null;
        var gate = new object();
        var banner = new SemanticNode(new NodeRef(BannerRef, ""), Role: "alert", Name: "Saved", TestId: "banner");
        var engine = new E2E.LocatorEngine(
            new LocatorEngineOptions
            {
                Observe = _ => Task.FromResult(new Observation { Route = "/", Roots = [banner] }),
                Locate = async (expression, _, _) =>
                {
                    TaskCompletionSource? waiting = null;
                    int mine;
                    lock (gate)
                    {
                        var lookup = ++lookups;
                        if (lookup <= racedPairs * 2)
                        {
                            if (lookup % 2 == 1)
                            {
                                together = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                            }
                            else
                            {
                                together?.TrySetResult();
                            }

                            waiting = together;
                        }

                        // A later lookup supersedes an earlier one's ref, whichever of a pair resumes first.
                        mine = lookup;
                    }

                    if (waiting is not null)
                    {
                        // A lookup whose partner never comes (its poll ended) is not held for ever.
                        await Task.WhenAny(waiting.Task, Task.Delay(100)).ConfigureAwait(false);
                    }

                    return ExpressionResolution
                        .ResolveExpression(expression, [banner])
                        .Select(node => new SemanticNode(
                            new NodeRef($"{BannerRef}@{mine}", ""),
                            Role: node.Role,
                            Name: node.Name,
                            TestId: node.TestId
                        ))
                        .ToList();
                },
                Perform = (_, _, _, _) => Task.CompletedTask,
                Cancellation = () => CancellationToken.None,
                Clock = clock,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                AssertionTimeout = TimeSpan.FromMilliseconds(300),
            }
        );
        return new Screen(engine, () => { }).GetByTestId("banner");
    }

    private static async Task<string> OutcomeAsync(Func<Task> run)
    {
        try
        {
            await run().ConfigureAwait(false);
            return "passed";
        }
        catch (E2EException error)
        {
            return error.Code ?? "";
        }
    }

    private static async Task<string> MessageAsync(Func<Task> run)
    {
        try
        {
            await run().ConfigureAwait(false);
            return "passed";
        }
        catch (E2EException error)
        {
            return error.Message;
        }
    }

    public static TheoryData<string> Assertions => ["not.toBeVisible", "not.toBeAttached", "toBeHidden"];

    private static Task Assert_(string name, Locator locator) =>
        name switch
        {
            "not.toBeVisible" => Expect.That(locator).Not.ToBeVisibleAsync(),
            "not.toBeAttached" => Expect.That(locator).Not.ToBeAttachedAsync(),
            _ => Expect.That(locator).ToBeHiddenAsync(),
        };

    [Theory]
    [MemberData(nameof(Assertions))]
    public async Task Does_not_pass_a_matcher_on_a_node_that_is_still_there(string name)
    {
        var locator = RacedScreen();

        var outcomes = await Task.WhenAll(
            OutcomeAsync(() => Assert_(name, locator)),
            OutcomeAsync(() => Assert_(name, locator))
        );

        Assert.Equal(["ASSERTION_FAILED", "ASSERTION_FAILED"], outcomes);
    }

    [Fact]
    public async Task Reports_the_node_its_own_lookup_answered_whatever_a_concurrent_lookup_minted_since()
    {
        var locator = RacedScreen(int.MaxValue / 4);

        var messages = await Task.WhenAll(
            MessageAsync(() => Expect.That(locator).ToBeHiddenAsync()),
            MessageAsync(() => Expect.That(locator).ToBeHiddenAsync())
        );

        Assert.Contains("observed: visible (match count 1)", messages[0]);
        Assert.Contains("observed: visible (match count 1)", messages[1]);
    }

    [Theory]
    [InlineData(WaitForState.Hidden)]
    [InlineData(WaitForState.Detached)]
    public async Task Does_not_end_waitFor_hidden_or_detached_on_a_node_that_is_still_there(WaitForState state)
    {
        var locator = RacedScreen();
        Task<string> Wait() => OutcomeAsync(() => locator.WaitForAsync(new LocatorWaitForOptions { State = state }));

        Assert.Equal(["LOCATOR_NOT_FOUND", "LOCATOR_NOT_FOUND"], await Task.WhenAll(Wait(), Wait()));
    }
}
