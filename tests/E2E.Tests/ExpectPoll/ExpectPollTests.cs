// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;

namespace E2E.Tests.ExpectPoll;

/// <summary>
/// Upstream's <c>describe('expect.poll')</c>. The global-regexp tests are ported in part (<c>Partial_</c>): a .NET regular
/// expression has no global flag, so each uses the plain pattern, whose <c>IsMatch</c> starts at the beginning on every
/// read, as upstream's comparisons restarting at index zero do. "Refuses a bound that is not a number on the first read
/// instead of retrying it" is ported in part (<c>Partial_</c>): the ordering bounds are <c>double</c>, so an <c>undefined</c> bound cannot be
/// passed and the refusal runs on a negative length. The nested "inside an attempt" describe is in
/// <see cref="InsideAnAttemptTests"/>. The tests run on a stepping clock, so no test waits for a real pause.
/// </summary>
public sealed class ExpectPollTests
{
    private readonly SteppingTime _time = new();

    [Fact]
    public async Task Passes_once_the_value_settles_and_stops_reading()
    {
        var status = new Settling<string>("running", "done", 3);
        await _time.RunAsync(Expect.Poll(status.Read, Every(5)).ToBeAsync("done"));
        Assert.Equal(4, status.Reads);
    }

    [Fact]
    public async Task Accepts_an_asynchronous_read()
    {
        var count = new Settling<int>(0, 2, 2);
        // Upstream's async read has no await, so the task is complete when it returns. Do not add a hop (such as Task.Yield): its
        // continuation can wait on a busy thread pool, and the stepping clock would fire the read's timeout first.
        await _time.RunAsync(
            Expect
                .Poll(() => Task.FromResult(count.Read()), Every(5))
                .ToSatisfyAsync(value => value > 1, "greater than 1")
        );
        Assert.Equal(3, count.Reads);
    }

    [Fact]
    public async Task Times_out_with_the_last_value_in_the_message()
    {
        var message = await FailsWith(() => Expect.Poll(() => "running", Options(100, 10)).ToBeAsync("done"));
        Assert.StartsWith("expect.poll(...).toBe(...) timed out after 100 ms\n", message, StringComparison.Ordinal);
        Assert.EndsWith("last: received \"running\", expected \"done\"", message, StringComparison.Ordinal);
        Assert.Equal(2, message.Split('\n').Length);
    }

    [Fact]
    public async Task Partial_Refuses_a_bound_that_is_not_a_number_on_the_first_read_instead_of_retrying_it()
    {
        // Only a negative length can be passed as the wrong type: the ordering bounds are double, so an undefined bound cannot be passed.
        var reads = 0;
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            _time.RunAsync(
                Expect
                    .Poll(
                        () =>
                        {
                            reads++;
                            return new[] { 1, 2, 3 };
                        },
                        Options(100, 10)
                    )
                    .Not.ToHaveLengthAsync(-1)
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal("toHaveLength expected must be a non-negative integer, got -1", refused.Message);
        Assert.Equal(1, reads);

        reads = 0;
        var positive = await Assert.ThrowsAsync<TestException>(() =>
            _time.RunAsync(
                Expect
                    .Poll(
                        () =>
                        {
                            reads++;
                            return new[] { 1, 2, 3 };
                        },
                        Options(100, 10)
                    )
                    .ToHaveLengthAsync(-1)
            )
        );
        Assert.Equal("INVALID_ARGUMENT", positive.Code);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task Not_flips_the_check()
    {
        var status = new Settling<string>("running", "done", 2);
        await _time.RunAsync(Expect.Poll(status.Read, Every(5)).Not.ToBeAsync("running"));
        Assert.Equal(3, status.Reads);

        var message = await FailsWith(() => Expect.Poll(() => "running", Options(60, 10)).Not.ToBeAsync("running"));
        Assert.StartsWith("expect.poll(...).not.toBe(...) timed out after 60 ms", message, StringComparison.Ordinal);
        Assert.Contains("last: received \"running\", expected not \"running\"", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToBeOK_re_reads_the_response_until_its_status_is_2xx()
    {
        var pending = new Settling<WebResponse>(
            ExpectValues.ValueMatchersTests.Response(503, "https://api.test/jobs/1"),
            ExpectValues.ValueMatchersTests.Response(200, "https://api.test/jobs/1"),
            2
        );
        await _time.RunAsync(Expect.Poll(pending.Read, Every(5)).ToBeOKAsync());
        Assert.Equal(3, pending.Reads);

        var message = await FailsWith(() =>
            Expect
                .Poll(() => ExpectValues.ValueMatchersTests.Response(503, "https://api.test/jobs/1"), Options(60, 10))
                .ToBeOKAsync()
        );
        Assert.StartsWith("expect.poll(...).toBeOK(...) timed out after 60 ms", message, StringComparison.Ordinal);
        Assert.Contains(
            "last: expected a 2xx status, got 503 from https://api.test/jobs/1",
            message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Places_the_message_option_between_the_matcher_line_and_the_last_sample()
    {
        var options = new PollOptions
        {
            Timeout = TimeSpan.FromMilliseconds(60),
            Intervals = [TimeSpan.FromMilliseconds(10)],
            Clock = _time,
            Message = "the batch never finished",
        };
        var message = await FailsWith(() => Expect.Poll(() => "running", options).ToBeAsync("done"));
        Assert.Equal(
            [
                "expect.poll(...).toBe(...) timed out after 60 ms",
                "the batch never finished",
                "last: received \"running\", expected \"done\"",
            ],
            message.Split('\n')
        );
    }

    [Fact]
    public async Task Keeps_polling_through_a_throwing_read_and_reports_its_error_at_the_deadline()
    {
        var reads = 0;
        await _time.RunAsync(
            Expect
                .Poll(() => ++reads < 3 ? throw new InvalidOperationException("connection refused") : "done", Every(5))
                .ToBeAsync("done")
        );
        Assert.Equal(3, reads);

        var failures = 0;
        // Upstream's async read throws without awaiting, so the task is faulted when it returns. Do not add an await:
        // its continuation can wait on a busy thread pool, and the stepping clock would fire the read's timeout first.
        Func<Task<string>> refused = () =>
        {
            failures++;
            return Task.FromException<string>(new InvalidOperationException("connection refused"));
        };
        var message = await FailsWith(() => Expect.Poll(refused, Options(80, 10)).ToBeAsync("done"));
        Assert.EndsWith("last: connection refused", message, StringComparison.Ordinal);
        Assert.True(failures > 1);
    }

    [Fact]
    public async Task Bounds_a_hung_read_by_the_deadline()
    {
        var message = await FailsWith(() =>
            Expect
                .Poll(
                    _ => new TaskCompletionSource<string>().Task,
                    new PollOptions { Timeout = TimeSpan.FromMilliseconds(100), Clock = _time }
                )
                .ToBeAsync("done")
        );
        Assert.Contains("timed out after 100 ms", message, StringComparison.Ordinal);
        Assert.EndsWith("last: no read completed", message, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromMilliseconds(100), _time.Elapsed);
    }

    [Fact]
    public async Task Keeps_the_last_completed_sample_when_a_later_read_hangs()
    {
        var reads = 0;
        var message = await FailsWith(() =>
            Expect
                .Poll(
                    _ => ++reads == 1 ? Task.FromResult("running") : new TaskCompletionSource<string>().Task,
                    Options(100, 5)
                )
                .ToBeAsync("done")
        );
        Assert.EndsWith("last: received \"running\", expected \"done\"", message, StringComparison.Ordinal);
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task Honors_the_interval_between_samples()
    {
        var reads = 0;
        await FailsWith(() =>
            Expect
                .Poll(
                    () =>
                    {
                        reads++;
                        return "running";
                    },
                    Options(200, 50)
                )
                .ToBeAsync("done")
        );
        Assert.InRange(reads, 3, 6);
    }

    [Fact]
    public async Task Partial_A_negated_global_regexp_never_passes_on_an_unchanged_matching_value()
    {
        // Upstream's /done/g: a .NET Regex has no global flag, and IsMatch starts at the beginning on every read, so
        // a negated match on an unchanged value never passes.
        var message = await FailsWith(() =>
            Expect.Poll(() => "done", Options(60, 5)).Not.ToMatchAsync(new Regex("done"))
        );
        Assert.Contains("last: expected \"done\" not to match", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Waits_for_the_value_to_change_under_a_negated_expect_stringMatching()
    {
        var status = new Settling<string>("running", "done", 2);
        await _time.RunAsync(
            Expect.Poll(status.Read, Every(5)).Not.ToEqualAsync(Expect.StringMatching(new Regex("running")))
        );
        Assert.Equal(3, status.Reads);
    }

    [Fact]
    public void Refuses_a_timeout_that_could_never_expire_before_the_first_read()
    {
        Invalid(new PollOptions { Timeout = Timeout.InfiniteTimeSpan }, "timeout", "Infinity");
        Invalid(new PollOptions { Timeout = TimeSpan.FromMilliseconds(-2) }, "timeout", "-2");
        Expect.Poll(() => 1, new PollOptions { Timeout = TimeSpan.Zero, Intervals = [TimeSpan.FromMilliseconds(1)] });
    }

    // Partial: the port has no attempt, and a poll's phase is the caller's cancellation token, so a token that cannot end stands for outside a test.
    [Fact]
    public async Task Partial_Refuses_timeout_0_outside_an_attempt_where_no_test_deadline_bounds_it()
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Expect.Poll(() => "running", new PollOptions { Timeout = TimeSpan.Zero }).ToBeAsync("done")
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("needs a cancellation token that ends with the test", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uses_each_interval_in_order_and_repeats_the_last_interval()
    {
        var reads = new List<int>();
        await _time.RunAsync(
            Expect
                .Poll(() => Reads(reads), new PollOptions { Intervals = [Ms(10), Ms(20), Ms(40)], Clock = _time })
                .ToBeAsync(5)
        );
        Assert.Equal([0, 10, 30, 70, 110], reads);
    }

    [Fact]
    public async Task Uses_the_default_pauses_in_order_and_repeats_the_last_pause()
    {
        var reads = new List<int>();
        await _time.RunAsync(Expect.Poll(() => Reads(reads), new PollOptions { Clock = _time }).ToBeAsync(6));
        Assert.Equal([0, 100, 350, 850, 1850, 2850], reads);
    }

    [Fact]
    public async Task Ignores_a_synchronous_read_that_returns_after_the_deadline()
    {
        var message = await FailsWith(() =>
            Expect
                .Poll(
                    () =>
                    {
                        _time.Advance(Ms(60));
                        return true;
                    },
                    new PollOptions { Timeout = Ms(10), Clock = _time }
                )
                .ToBeAsync(true)
        );
        Assert.EndsWith("timed out after 10 ms\nlast: no read completed", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Runs_every_value_matcher()
    {
        var rows = new Settling<Dictionary<string, object?>[]>(
            [],
            [new() { ["title"] = "a" }, new() { ["title"] = "b" }],
            1
        );
        await _time.RunAsync(
            Expect
                .Poll(rows.Read, Every(5))
                .ToEqualAsync(
                    new[]
                    {
                        new Dictionary<string, object?> { ["title"] = "a" },
                        new() { ["title"] = "b" },
                    }
                )
        );
        await _time.RunAsync(
            Expect.Poll(rows.Read, Every(5)).ToContainAsync(new Dictionary<string, object?> { ["title"] = "b" })
        );
        await _time.RunAsync(Expect.Poll(() => rows.Read().Length, Every(5)).ToBeGreaterThanAsync(1));
        await _time.RunAsync(Expect.Poll(() => "order #42", Every(5)).ToMatchAsync(new Regex(@"#\d+")));
        await _time.RunAsync(Expect.Poll(() => (string?)null, Every(5)).ToBeNullAsync());
        await _time.RunAsync(Expect.Poll(() => Expect.Undefined, Every(5)).ToBeUndefinedAsync());
        await _time.RunAsync(Expect.Poll(() => 0, Every(5)).ToBeFalsyAsync());
        await _time.RunAsync(Expect.Poll(() => 1, Every(5)).ToBeTruthyAsync());
        await _time.RunAsync(Expect.Poll(() => "x", Every(5)).ToBeDefinedAsync());
        await _time.RunAsync(Expect.Poll(() => 1, Every(5)).ToBeLessThanAsync(2));
        await _time.RunAsync(
            Expect.Poll(rows.Read, Every(5)).ToMatchObjectAsync(new object[] { new { title = "a" }, new { } })
        );
        await _time.RunAsync(Expect.Poll(rows.Read, Every(5)).ToHaveLengthAsync(2));
        await _time.RunAsync(Expect.Poll(rows.Read, Every(5)).ToHavePropertyAsync("1.title", "b"));
        await _time.RunAsync(Expect.Poll(rows.Read, Every(5)).ToHavePropertyAsync(new object[] { 0, "title" }));
        await _time.RunAsync(
            Expect
                .Poll(rows.Read, Every(5))
                .ToEqualAsync(
                    Expect.ArrayContaining([new Dictionary<string, object?> { ["title"] = Expect.Any(typeof(string)) }])
                )
        );
    }

    [Fact]
    public async Task Polls_the_new_matchers_until_they_hold_and_reports_their_last_failure()
    {
        var rows = new Settling<string[]>(["a"], ["a", "b"], 2);
        await _time.RunAsync(Expect.Poll(rows.Read, Every(5)).ToHaveLengthAsync(2));
        Assert.Equal(3, rows.Reads);
        var running = await FailsWith(() =>
            Expect
                .Poll(() => new Dictionary<string, object?> { ["status"] = "running" }, Options(60, 10))
                .ToHavePropertyAsync("status", "done")
        );
        Assert.Matches(@"\Aexpect\.poll\(\.\.\.\)\.toHaveProperty\(\.\.\.\) timed out after 60 ms", running);
        Assert.Contains(
            "last: expected property \"status\" of {\"status\":\"running\"} to equal \"done\", got \"running\"",
            running,
            StringComparison.Ordinal
        );
        var held = await FailsWith(() =>
            Expect
                .Poll(() => new Dictionary<string, object?> { ["a"] = 1 }, Options(60, 10))
                .Not.ToMatchObjectAsync(new Dictionary<string, object?> { ["a"] = 1 })
        );
        Assert.Contains("last: expected {\"a\":1} not to match object {\"a\":1}", held, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Treats_a_matcher_type_complaint_as_not_yet_like_any_other_failing_sample()
    {
        var value = new Settling<object>(42, "hello world", 1);
        await _time.RunAsync(Expect.Poll(value.Read, Every(5)).ToContainAsync("world"));
        Assert.Equal(2, value.Reads);
    }

    [Fact]
    public async Task Resolves_to_the_schema_output_of_the_first_read_that_passes()
    {
        var read = new Settling<object?>("pending", 7, 2);
        StandardSchemaV1<int> number = value =>
            value is int n
                ? StandardSchemaV1Result<int>.Success(n)
                : StandardSchemaV1Result<int>.Failure([new StandardSchemaV1Issue("expected a number")]);
        var output = await _time.RunAsync(Expect.Poll(read.Read, Every(1)).ToMatchSchemaAsync(number));
        Assert.Equal(7, output);
    }

#pragma warning disable CS0618 // The deprecated Interval option is what these tests cover.
    [Fact]
    public async Task Uses_the_deprecated_interval_for_each_pause_and_warns_once_across_two_polls()
    {
        PollExpectation<int>.ResetIntervalWarning();
        var previous = Console.Error;
        using var stderr = new StringWriter();
        Console.SetError(stderr);
        try
        {
            for (var round = 0; round < 2; round++)
            {
                var reads = new List<int>();
                var start = (int)_time.Elapsed.TotalMilliseconds;
                await _time.RunAsync(
                    Expect.Poll(() => Reads(reads), new PollOptions { Interval = Ms(50), Clock = _time }).ToBeAsync(3)
                );
                Assert.Equal([start, start + 50, start + 100], reads);
            }
        }
        finally
        {
            Console.SetError(previous);
        }

        // Console.Error is process-wide and tests run in parallel: keep only this warning, and still require it exactly once.
        Assert.Equal(
            ["e2e: [warning] expect.poll interval is deprecated. Pass Intervals with one pause."],
            stderr
                .ToString()
                .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Where(line => line.Contains("expect.poll interval is deprecated", StringComparison.Ordinal))
        );
    }

    [Fact]
    public void Refuses_interval_and_intervals_together_before_reading()
    {
        var reads = 0;
        var options = new PollOptions
        {
            Timeout = Ms(100),
            Interval = Ms(10),
            Intervals = [Ms(20)],
        };
        var error = Assert.Throws<ConfigurationException>(() =>
            Expect.Poll(
                () =>
                {
                    reads++;
                    return 1;
                },
                options
            )
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("expect.poll cannot take both interval and intervals", error.Message);
        Assert.Equal(0, reads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Refuses_an_invalid_deprecated_interval(int milliseconds)
    {
        Invalid(
            new PollOptions { Interval = Ms(milliseconds) },
            "interval",
            milliseconds.ToString(CultureInfo.InvariantCulture)
        );
    }
#pragma warning restore CS0618

    [Theory]
    [InlineData]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10, -2)]
    public void Refuses_invalid_intervals_before_reading(params int[] milliseconds)
    {
        var options = new PollOptions { Intervals = [.. milliseconds.Select(Ms)] };
        var error = Assert.Throws<ConfigurationException>(() => Expect.Poll(() => 1, options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("expect.poll intervals", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_fractional_pause_in_intervals()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            Expect.Poll(() => true, new PollOptions { Intervals = [TimeSpan.FromMilliseconds(0.5)] })
        );
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal(
            "expect.poll intervals[0] must be a positive safe integer of milliseconds, got 0.5",
            error.Message
        );
    }

    private int Reads(List<int> reads)
    {
        reads.Add((int)_time.Elapsed.TotalMilliseconds);
        return reads.Count;
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private PollOptions Every(int milliseconds) =>
        new() { Intervals = [TimeSpan.FromMilliseconds(milliseconds)], Clock = _time };

    private PollOptions Options(int timeout, int interval) =>
        new()
        {
            Timeout = TimeSpan.FromMilliseconds(timeout),
            Intervals = [TimeSpan.FromMilliseconds(interval)],
            Clock = _time,
        };

    private async Task<string> FailsWith(Func<Task> run)
    {
        var error = await Assert.ThrowsAsync<TestException>(() => _time.RunAsync(run()));
        Assert.Equal("ASSERTION_FAILED", error.Code);
        return error.Message;
    }

    private static void Invalid(PollOptions options, string option, string got)
    {
        var error = Assert.Throws<ConfigurationException>(() => Expect.Poll(() => 1, options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Matches(@"expect\.poll " + option + @".*got " + got + @"\z", error.Message);
    }

    /// <summary>A read whose value settles after <c>settleAfter</c> samples.</summary>
    private sealed class Settling<T>(T before, T after, int settleAfter)
    {
        public int Reads { get; private set; }

        public T Read()
        {
            Reads++;
            return Reads > settleAfter ? after : before;
        }
    }
}
