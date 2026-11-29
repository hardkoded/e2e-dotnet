// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using InternalTime = E2E.Internal.Time;

namespace E2E.Tests.Time;

/// <summary>
/// Upstream tests <c>pollCondition</c> on fake timers. The port polls inside the
/// locator matchers, so these run a matcher over a screen whose every read is
/// scripted, on a fake clock that moves to each timer the poll starts.
/// </summary>
public sealed class PollConditionTests
{
    private static readonly SemanticNode Shown = new()
    {
        Ref = "s",
        Role = "status",
        Name = "Saving",
    };

    private static readonly SemanticNode Unchecked = new()
    {
        Ref = "c",
        Role = "checkbox",
        Name = "Terms",
    };

    private readonly SteppingTime _time = new();

    [Fact]
    public async Task Sees_a_state_that_arrives_between_poll_ticks_no_later_than_a_poll_every_tick_would()
    {
        var readsAt = new List<double>();
        var screen = Over(_ =>
        {
            readsAt.Add(_time.Elapsed.TotalMilliseconds);
            return Task.FromResult<SemanticNode[]>(_time.Elapsed >= TimeSpan.FromMilliseconds(290) ? [Shown] : []);
        });
        await Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(1)));
        Assert.Equal([0, 20, 50, 100, 200, 300], readsAt);
    }

    [Fact]
    public async Task Reads_a_poll_tick_apart_when_every_read_outlasts_the_early_reads()
    {
        var readsAt = new List<double>();
        var screen = Over(async token =>
        {
            readsAt.Add(_time.Elapsed.TotalMilliseconds);
            await Task.Delay(TimeSpan.FromMilliseconds(300), _time, token);
            return readsAt.Count == 3 ? [Shown] : [];
        });
        await Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(2)));
        Assert.Equal([0, 400, 800], readsAt);
    }

    [Fact]
    public async Task Throws_the_caller_error_at_the_deadline()
    {
        var screen = Scripted(_ => []);
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: TimeSpan.FromMilliseconds(350)))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.InRange(_time.Elapsed, TimeSpan.FromMilliseconds(350), TimeSpan.FromMilliseconds(1000));
    }

    [Fact]
    public async Task Takes_its_last_read_at_the_deadline_not_a_poll_tick_past_it()
    {
        var budget = TimeSpan.FromMilliseconds(350);
        var readsAt = new List<double>();
        var screen = Over(_ =>
        {
            readsAt.Add(_time.Elapsed.TotalMilliseconds);
            return Task.FromResult<SemanticNode[]>(_time.Elapsed > budget ? [Shown] : []);
        });
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: budget))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        // Early reads at 20 and 50 ms, then every poll tick from the start.
        Assert.Equal([0, 20, 50, 100, 200, 300, 350], readsAt);
    }

    [Fact]
    public async Task Negated_passes_on_the_first_read_that_sees_the_negation()
    {
        var calls = 0;
        var screen = Scripted(call =>
        {
            calls = call;
            return [];
        });
        await Drive(Expect.That(screen.GetByRole("status")).Not.ToBeVisibleAsync());
        Assert.Equal(1, calls);
        Assert.Equal(TimeSpan.Zero, _time.Elapsed);
    }

    [Fact]
    public async Task Negated_reads_while_the_condition_holds_and_passes_on_the_read_that_sees_it_gone()
    {
        var readsAt = new List<double>();
        var screen = Over(_ =>
        {
            readsAt.Add(_time.Elapsed.TotalMilliseconds);
            return Task.FromResult<SemanticNode[]>(_time.Elapsed < TimeSpan.FromMilliseconds(290) ? [Shown] : []);
        });
        await Drive(Expect.That(screen.GetByRole("status")).Not.ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(1)));
        Assert.Equal([0, 20, 50, 100, 200, 300], readsAt);
        Assert.Equal(TimeSpan.FromMilliseconds(300), _time.Elapsed);
    }

    [Fact]
    public async Task Negated_an_evaluation_that_cannot_answer_keeps_the_poll_waiting()
    {
        var calls = 0;

        // No node to judge on the first two reads: not.toBeChecked on no node is not a pass.
        var screen = Scripted(call =>
        {
            calls = call;
            return call < 3 ? [] : [Unchecked];
        });
        await Drive(Expect.That(screen.GetByRole("checkbox")).Not.ToBeCheckedAsync());
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Negated_fails_at_the_deadline_while_the_condition_holds_its_last_read_at_the_deadline()
    {
        var readsAt = new List<double>();
        var screen = Over(_ =>
        {
            readsAt.Add(_time.Elapsed.TotalMilliseconds);
            return Task.FromResult<SemanticNode[]>([Shown]);
        });
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).Not.ToBeVisibleAsync(timeout: TimeSpan.FromMilliseconds(350)))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.Equal([0, 20, 50, 100, 200, 300, 350], readsAt);
    }

    [Fact]
    public async Task Returns_once_the_positive_condition_holds()
    {
        var calls = 0;
        var screen = Scripted(call =>
        {
            calls = call;
            return call >= 3 ? [Shown] : [];
        });
        await Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(5)));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task Stops_polling_when_the_signal_aborts_between_evaluations()
    {
        var screen = Scripted(_ => []);
        using var abort = new CancellationTokenSource();
        var poll = Expect
            .That(screen.GetByRole("status"))
            .ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(60), cancellationToken: abort.Token);
        while (!_time.HasTimer && !poll.IsCompleted)
        {
            await Task.Delay(1);
        }

        await abort.CancelAsync();
        var error = await Assert.ThrowsAsync<TestException>(() => poll);
        Assert.Equal("CANCELLED", error.Code);
    }

    [Fact]
    public async Task Ends_on_the_last_sample_when_the_deadline_cuts_a_read_off_and_fails_on_a_read_the_deadline_did_not_cut()
    {
        var cut = new EngineException("OPERATION_TIMEOUT", "locate timed out");
        var budget = TimeSpan.FromMilliseconds(350);
        var calls = 0;
        var screen = Over(_ =>
        {
            calls++;
            return _time.Elapsed < budget ? Task.FromResult<SemanticNode[]>([]) : throw cut;
        });
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).ToBeVisibleAsync(timeout: budget))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);
        Assert.True(calls > 1);

        var early = Over(_ => throw cut);
        var timedOut = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(early.GetByRole("status")).ToBeVisibleAsync(timeout: TimeSpan.FromSeconds(5)))
        );
        Assert.Equal("ACTION_FAILED", timedOut.Code);
        Assert.Same(cut, timedOut.InnerException);
    }

    [Fact]
    public async Task Negated_keeps_a_read_that_hung_most_of_the_wait_a_failure()
    {
        var cut = new EngineException("OPERATION_TIMEOUT", "locate timed out");
        var budget = TimeSpan.FromMilliseconds(2_000);
        var calls = 0;
        var screen = Over(async token =>
        {
            calls++;
            if (calls == 1)
            {
                return [Shown];
            }

            // The page froze: this read takes the rest of the wait and is cut at its deadline.
            var rest = budget - _time.Elapsed;
            await Task.Delay(rest > TimeSpan.Zero ? rest : TimeSpan.Zero, _time, token);
            throw cut;
        });
        var timedOut = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).Not.ToBeVisibleAsync(timeout: budget))
        );
        Assert.Equal("ACTION_FAILED", timedOut.Code);
        Assert.Same(cut, timedOut.InnerException);
    }

    [Fact]
    public async Task Negated_a_read_the_deadline_cut_off_ends_the_poll_as_a_timeout_the_read_its_cause()
    {
        var cut = new EngineException("OPERATION_TIMEOUT", "locate timed out");
        var budget = TimeSpan.FromMilliseconds(1_950);
        var from = _time.Elapsed;

        // Still there on every read; the read that starts with under a 100 ms tick left is cut.
        var screen = Over(_ =>
        {
            if (budget - (_time.Elapsed - from) < TimeSpan.FromMilliseconds(100))
            {
                throw cut;
            }

            return Task.FromResult<SemanticNode[]>([Shown]);
        });
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Drive(Expect.That(screen.GetByRole("status")).Not.ToBeVisibleAsync(timeout: budget))
        );
        Assert.Equal("ASSERTION_FAILED", error.Code);

        // The locator reports the cut-off read as ACTION_FAILED over the engine's OPERATION_TIMEOUT.
        Assert.Equal("ACTION_FAILED", Assert.IsType<TestException>(error.InnerException).Code);
        Assert.Same(cut, error.InnerException.InnerException);
    }

    [Fact]
    public async Task Lets_the_last_read_run_past_the_deadline_by_the_longest_read_the_poll_finished_up_to_the_window_cap()
    {
        var deadline = new Deadline(TimeSpan.FromMilliseconds(350), _time);
        var timeouts = new List<TimeSpan>();
        var calls = 0;
        var poll = InternalTime.PollReadsAsync(
            new PollReadsOptions
            {
                Deadline = deadline,
                Reads = new ReadWindow(deadline, _time, new Deadline(TimeSpan.FromMilliseconds(400), _time)),
                Clock = _time,
                Token = CancellationToken.None,
                Negated = false,
                Evaluate = reads =>
                    reads.ReadAsync<bool?>(async timeout =>
                    {
                        timeouts.Add(timeout);
                        calls++;
                        await Bounded(TimeSpan.FromMilliseconds(calls == 1 ? 200 : 50), timeout);
                        return calls == 2;
                    }),
                OnTimeout = _ => new InvalidOperationException("poll timed out"),
            }
        );
        await Drive(poll);
        Assert.Equal([TimeSpan.FromMilliseconds(350), TimeSpan.FromMilliseconds(100)], timeouts);
    }

    [Fact]
    public async Task Shares_the_extra_time_past_the_deadline_across_the_reads_that_run_in_it()
    {
        var deadline = new Deadline(TimeSpan.FromMilliseconds(100), _time);
        var reads = new ReadWindow(deadline, _time, new Deadline(TimeSpan.FromSeconds(10), _time));
        await Drive(
            reads.ReadAsync(async _ =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(300), _time);
                return 0;
            })
        );
        Assert.Equal(TimeSpan.FromMilliseconds(100), reads.Timeout());
        _time.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(TimeSpan.FromMilliseconds(50), reads.Timeout());
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(TimeSpan.FromMilliseconds(1), reads.Timeout());
    }

    [Fact]
    public async Task Judges_a_cut_off_read_by_when_that_read_started_not_when_its_sample_did()
    {
        var deadline = new Deadline(TimeSpan.FromMilliseconds(1_000), _time);
        var samples = 0;
        var poll = InternalTime.PollReadsAsync(
            new PollReadsOptions
            {
                Deadline = deadline,
                Reads = new ReadWindow(deadline, _time, new Deadline(TimeSpan.FromSeconds(10), _time)),
                Clock = _time,
                Token = CancellationToken.None,
                Negated = false,
                Evaluate = async reads =>
                {
                    samples++;
                    if (samples == 1)
                    {
                        await reads.ReadAsync(async _ => await Slept(300));
                        return false;
                    }

                    // The sample starts with 600 ms left; its second read starts with 100.
                    await reads.ReadAsync(async _ => await Slept(500));
                    await reads.ReadAsync<int>(timeout => Hung(timeout));
                    return true;
                },
                OnTimeout = _ => new InvalidOperationException("poll timed out"),
            }
        );
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Drive(poll));
        Assert.Equal("poll timed out", error.Message);
    }

    [Fact]
    public async Task Negated_passes_on_a_last_read_the_window_let_run_past_the_deadline()
    {
        var deadline = new Deadline(TimeSpan.FromMilliseconds(3_000), _time);
        var samples = 0;
        var poll = InternalTime.PollReadsAsync(
            new PollReadsOptions
            {
                Deadline = deadline,
                Reads = new ReadWindow(deadline, _time, new Deadline(TimeSpan.FromSeconds(10), _time)),
                Clock = _time,
                Token = CancellationToken.None,
                Negated = true,
                Evaluate = async reads =>
                {
                    samples++;

                    // The first read sees the condition; the second starts 400 ms before the deadline and ends 1.1 s past it.
                    await reads.ReadAsync(async _ => await Slept(samples == 1 ? 2_500 : 1_500));
                    return samples == 1;
                },
                OnTimeout = _ => new InvalidOperationException("negation timed out"),
            }
        );
        await Drive(poll);
        Assert.Equal(2, samples);
    }

    [Fact]
    public async Task Ends_on_a_read_cut_off_within_the_longest_read_time_of_the_deadline_and_fails_on_one_that_hung_with_more_left()
    {
        var cut = new EngineException("OPERATION_TIMEOUT", "locate timed out");
        Task Poll(int timeoutMs)
        {
            var deadline = new Deadline(TimeSpan.FromMilliseconds(timeoutMs), _time);
            var calls = 0;
            return InternalTime.PollReadsAsync(
                new PollReadsOptions
                {
                    Deadline = deadline,
                    Reads = new ReadWindow(deadline, _time),
                    Clock = _time,
                    Token = CancellationToken.None,
                    Negated = false,
                    Evaluate = reads =>
                        reads.ReadAsync<bool?>(async _ =>
                        {
                            calls++;
                            await Slept(300);
                            return calls == 1 ? false : throw cut;
                        }),
                    OnTimeout = _ => new InvalidOperationException("poll timed out"),
                }
            );
        }

        // The second read starts with 200 ms left: under the 300 ms the first took, so the deadline cut it.
        var within = Assert.ThrowsAsync<InvalidOperationException>(() => Poll(600));

        // With 600 ms left, more than any read took, the read hung.
        var hung = Assert.ThrowsAsync<EngineException>(() => Poll(1_000));
        await Drive(Task.WhenAll(within, hung));
        Assert.Equal("poll timed out", (await within).Message);
        Assert.Same(cut, await hung);
    }

    private Task Drive(Task pending) => _time.RunAsync(pending);

    private async Task<int> Drive(Task<int> pending)
    {
        await _time.RunAsync(pending);
        return await pending;
    }

    private async Task<int> Slept(int milliseconds)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(milliseconds), _time);
        return 0;
    }

    /// <summary>A read that takes <paramref name="duration"/> but is ended at <paramref name="budget"/> by the engine's <c>OPERATION_TIMEOUT</c>, as upstream's <c>withTimeout(sleep(...), timeoutMs, ...)</c>.</summary>
    private async Task Bounded(TimeSpan duration, TimeSpan budget)
    {
        try
        {
            await Task.Delay(duration, _time).WaitAsync(budget, _time);
        }
        catch (TimeoutException)
        {
            throw new EngineException("OPERATION_TIMEOUT", "locate timed out");
        }
    }

    /// <summary>A read that never answers on its own: the engine ends it at <paramref name="budget"/> with <c>OPERATION_TIMEOUT</c>.</summary>
    private async Task<int> Hung(TimeSpan budget)
    {
        await Bounded(TimeSpan.FromSeconds(10), budget);
        return 0;
    }

    /// <summary>A screen whose nth read (from 1) shows the nodes <paramref name="read"/> returns for it.</summary>
    private Screen Scripted(Func<int, SemanticNode[]> read)
    {
        var calls = 0;
        return Over(_ => Task.FromResult(read(Interlocked.Increment(ref calls))));
    }

    /// <summary>A screen showing nothing, whose first read takes <paramref name="first"/> ms and the rest <paramref name="rest"/> ms.</summary>
    private Screen Slow(List<TimeSpan> issued, int first, int rest)
    {
        return Over(async token =>
        {
            issued.Add(_time.Elapsed);
            await Task.Delay(TimeSpan.FromMilliseconds(issued.Count == 1 ? first : rest), _time, token);
            return [];
        });
    }

    private Screen Over(Func<CancellationToken, Task<SemanticNode[]>> read)
    {
        return new Screen(
            async token => new Observation { Route = "/", Roots = await read(token) },
            (_, _, _) => Task.CompletedTask,
            () => CancellationToken.None,
            () => { },
            ScreenFixture.Timeout,
            ScreenFixture.Timeout,
            clock: _time
        );
    }
}
