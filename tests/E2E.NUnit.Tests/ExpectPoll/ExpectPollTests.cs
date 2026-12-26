// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.NUnit.Tests.ExpectPoll;

/// <summary>
/// .NET-only: <c>ToMatchAsync</c> takes an NUnit constraint, which upstream's <c>expect.poll</c> has no counterpart for (its
/// value matchers are ported in <c>E2E.Tests.ExpectPoll</c>).
/// </summary>
public sealed class ExpectPollTests
{
    private static PollOptions Every(int milliseconds) =>
        new() { Intervals = [TimeSpan.FromMilliseconds(milliseconds)] };

    private static PollOptions Within(int timeout, int interval) =>
        new() { Timeout = TimeSpan.FromMilliseconds(timeout), Intervals = [TimeSpan.FromMilliseconds(interval)] };

    [Test]
    public async Task Polls_an_NUnit_constraint_until_it_holds_and_reports_its_last_failure()
    {
        var reads = 0;
        await Expect.Poll(() => ++reads > 2 ? new[] { "a", "b" } : ["a"], Every(5)).ToMatchAsync(Has.Length.EqualTo(2));
        Assert.That(reads, Is.EqualTo(3));
        await Expect.Poll(() => "order #42", Every(5)).ToMatchAsync(Does.Match(@"#\d+"));

        var running = await Assert.ThrowsAsync<TestException>(() =>
            Expect.Poll(() => "running", Within(60, 10)).ToMatchAsync(Is.EqualTo("done"))
        );
        Assert.That(running!.Code, Is.EqualTo("ASSERTION_FAILED"));
        Assert.That(running.Message, Does.StartWith("expect.poll(...).toSatisfy(...) timed out after 60 ms"));
        Assert.That(running.Message, Does.Contain("last: expected \"running\" to satisfy"));
    }

    [Test]
    public async Task Keeps_polling_a_value_whose_items_throw_while_they_are_printed()
    {
        var reads = 0;
        IEnumerable<int> wanted = [1, 2];
        await Expect.Poll(() => ++reads > 1 ? wanted : Broken(), Every(5)).ToBeAsync(wanted);
        Assert.That(reads, Is.EqualTo(2));
    }

    private static IEnumerable<int> Broken()
    {
        yield return 1;
        throw new InvalidOperationException("the source broke");
    }
}
