// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TraceReplay;

namespace E2E.Tests.ExpectStaleRead;

/// <summary>
/// Upstream's <c>expect-stale-read.test.ts</c>, <c>describe('a read superseded by a concurrent lookup')</c>: a read whose ref another
/// lookup superseded says nothing about the node, so a matcher or <c>waitFor</c> that accepts absence samples again instead of passing on
/// it. The fake screen mints a revision per lookup and its <c>Read</c> fails with <c>NODE_STALE</c> for a node a later lookup superseded,
/// as the session adapter does for upstream's <c>screenOver</c>.
/// </summary>
public sealed class ReadSupersededByAConcurrentLookupTests
{
    private const string BannerRef = "banner";

    /// <summary>Which of the two concurrent polls a call belongs to (.NET-only: upstream's fake time fixes which poll loses the race; the scheduler does not).</summary>
    private static readonly AsyncLocal<int> s_pollId = new();

    /// <summary>
    /// A screen that always shows the banner, with lookups answered together in pairs: the second supersedes the first one's ref before it
    /// is read. Only the first <paramref name="racedPairs"/> pairs race.
    /// </summary>
    private static Locator RacedScreen(int racedPairs = 1, bool firstPollAlwaysLoses = false)
    {
        // Upstream's useFakeTime(): the poll intervals and the 300 ms budget elapse at once, so a slow runner cannot change how many
        // reads a poll gets.
        var clock = new AutoAdvanceClock();
        var lookups = 0;
        var revision = 0;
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

                    lock (gate)
                    {
                        revision = Math.Max(revision, mine);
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
                Read = (node, _, _) =>
                {
                    if (firstPollAlwaysLoses)
                    {
                        // Every read of the first poll finds its ref superseded by the second's lookup; the second's never is.
                        return s_pollId.Value == 1
                            ? Task.FromResult(node)
                            : Task.FromException<SemanticNode>(
                                new EngineException(EngineErrorCodes.NodeStale, "superseded", retryable: false)
                            );
                    }

                    var minted = int.Parse(
                        node.Ref.Id[(node.Ref.Id.IndexOf('@') + 1)..],
                        System.Globalization.CultureInfo.InvariantCulture
                    );
                    bool superseded;
                    lock (gate)
                    {
                        superseded = minted < revision;
                    }

                    return superseded
                        ? Task.FromException<SemanticNode>(
                            new EngineException(EngineErrorCodes.NodeStale, "superseded", retryable: false)
                        )
                        : Task.FromResult(node);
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
    public async Task Reports_a_last_read_that_went_stale_as_stale_not_as_a_hidden_or_missing_node()
    {
        var locator = RacedScreen(int.MaxValue / 4, firstPollAlwaysLoses: true);

        Task<string> Poll(int id)
        {
            s_pollId.Value = id;
            return MessageAsync(() => Expect.That(locator).ToBeHiddenAsync());
        }

        var first = Poll(0);
        var second = Poll(1);
        var messages = await Task.WhenAll(first, second);

        Assert.Contains("observed: a node that went stale before it was read (match count 1)", messages[0]);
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
