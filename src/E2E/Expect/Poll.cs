// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>How <see cref="Expect.Poll{T}(Func{CancellationToken, Task{T}}, PollOptions?)"/> re-reads a value.</summary>
public sealed class PollOptions
{
    /// <summary>
    /// Deadline for the matcher to hold. Inside a test the default is the config's expect timeout
    /// (<c>expect.timeout</c>, or its older spelling <c>assertionTimeout</c>), elsewhere 5 seconds,
    /// and the deadline of the session or test the poll runs in caps it. Zero sets no deadline of its own: the poll runs until that deadline or the cancellation token it is
    /// given ends, so it needs one that can end (<c>INVALID_CONFIG</c> otherwise). A negative value is <c>INVALID_CONFIG</c>.
    /// </summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Pause between reads. Zero or a negative value is <c>INVALID_CONFIG</c>, and so is passing it with <see cref="Intervals"/>.</summary>
    [Obsolete("Pass Intervals with one pause.")]
    public TimeSpan? Interval { get; init; }

    /// <summary>
    /// Pauses between reads. The default is the config's <c>expect.poll.intervals</c> in a test or suite hook, else 100, 250, 500 and 1000
    /// milliseconds, and the last pause repeats. Each is a positive whole number of milliseconds, and the list is not empty
    /// (<c>INVALID_CONFIG</c> otherwise).
    /// </summary>
    public IReadOnlyList<TimeSpan>? Intervals { get; init; }

    /// <summary>Extra line in the timeout error.</summary>
    public string? Message { get; init; }

    internal TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>
/// Re-reads a value until the chosen matcher holds or the timeout passes. A
/// read that throws is retried, and its error is reported if the poll times
/// out. A matcher that refuses the read value's type counts as not yet. With NUnit,
/// <c>ToMatchAsync</c> from <c>E2E.NUnit</c> takes any NUnit constraint.
/// </summary>
public sealed class PollExpectation<T>
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    private static int s_warnedInterval;

    /// <summary>Lets the next use of the deprecated <c>Interval</c> warn again (a test fixture; upstream's warning flag is a process symbol).</summary>
    internal static void ResetIntervalWarning() => Interlocked.Exchange(ref s_warnedInterval, 0);

    private readonly Func<CancellationToken, Task<T>> _read;
    private readonly PollOptions _options;
    private readonly bool _negated;

    internal PollExpectation(Func<CancellationToken, Task<T>> read, PollOptions options, bool negated)
    {
        _read = read;
        _options = options;
        _negated = negated;
    }

    /// <summary>The same matchers, negated.</summary>
    public PollExpectation<T> Not => new(_read, _options, !_negated);

    /// <summary>Passes when the read value equals <paramref name="expected"/> by <see cref="EqualityComparer{T}.Default"/>.</summary>
    public Task ToBeAsync(T expected, CancellationToken cancellationToken = default)
    {
        return PollAsync(
            "toBe",
            value => EqualityComparer<T>.Default.Equals(value, expected),
            value => $"expected {ValueFormat.Of(value)} {(_negated ? "not " : "")}to be {ValueFormat.Of(expected)}",
            cancellationToken
        );
    }

    /// <summary>Passes when <paramref name="predicate"/> returns true for the read value. <paramref name="description"/> names the condition in the error.</summary>
    public Task ToSatisfyAsync(
        Func<T, bool> predicate,
        string? description = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var condition = string.IsNullOrWhiteSpace(description) ? "the predicate" : description;
        return PollAsync(
            "toSatisfy",
            predicate,
            value => $"expected {ValueFormat.Of(value)} {(_negated ? "not " : "")}to satisfy {condition}",
            cancellationToken
        );
    }

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toStrictEqual</c>.</summary>
    public Task ToStrictEqualAsync(object? expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toStrictEqual", value => value.ToStrictEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toContainEqual</c>.</summary>
    public Task ToContainEqualAsync(object? expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toContainEqual", value => value.ToContainEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toEqual</c>.</summary>
    public Task ToEqualAsync(object? expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toEqual", value => value.ToEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toMatchObject</c>.</summary>
    public Task ToMatchObjectAsync(object expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toMatchObject", value => value.ToMatchObject(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeTruthy</c>.</summary>
    public Task ToBeTruthyAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeTruthy", value => value.ToBeTruthy(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeFalsy</c>.</summary>
    public Task ToBeFalsyAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeFalsy", value => value.ToBeFalsy(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeNull</c>.</summary>
    public Task ToBeNullAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeNull", value => value.ToBeNull(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeUndefined</c>.</summary>
    public Task ToBeUndefinedAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeUndefined", value => value.ToBeUndefined(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeDefined</c>.</summary>
    public Task ToBeDefinedAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeDefined", value => value.ToBeDefined(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toHaveLength</c>.</summary>
    public Task ToHaveLengthAsync(int expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toHaveLength", value => value.ToHaveLength(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toHaveProperty</c>.</summary>
    public Task ToHavePropertyAsync(string path, CancellationToken cancellationToken = default) =>
        PollValueAsync("toHaveProperty", value => value.ToHaveProperty(path), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toHaveProperty</c>.</summary>
    public Task ToHavePropertyAsync(string path, object? expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toHaveProperty", value => value.ToHaveProperty(path, expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toHaveProperty</c>.</summary>
    public Task ToHavePropertyAsync(IReadOnlyList<object> path, CancellationToken cancellationToken = default) =>
        PollValueAsync("toHaveProperty", value => value.ToHaveProperty(path), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toHaveProperty</c>.</summary>
    public Task ToHavePropertyAsync(
        IReadOnlyList<object> path,
        object? expected,
        CancellationToken cancellationToken = default
    ) => PollValueAsync("toHaveProperty", value => value.ToHaveProperty(path, expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toContain</c>.</summary>
    public Task ToContainAsync(object? expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toContain", value => value.ToContain(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toMatch</c>.</summary>
    public Task ToMatchAsync(string expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toMatch", value => value.ToMatch(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toMatch</c>.</summary>
    public Task ToMatchAsync(Regex expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toMatch", value => value.ToMatch(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeGreaterThan</c>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeGreaterThanAsync(double expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeGreaterThan", value => value.ToBeGreaterThan(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeGreaterThan</c>.</summary>
    public Task ToBeGreaterThanAsync(BigInteger expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeGreaterThan", value => value.ToBeGreaterThan(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeGreaterThanOrEqual</c>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeGreaterThanOrEqualAsync(double expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeGreaterThanOrEqual", value => value.ToBeGreaterThanOrEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeGreaterThanOrEqual</c>.</summary>
    public Task ToBeGreaterThanOrEqualAsync(BigInteger expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeGreaterThanOrEqual", value => value.ToBeGreaterThanOrEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeLessThan</c>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeLessThanAsync(double expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeLessThan", value => value.ToBeLessThan(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeLessThan</c>.</summary>
    public Task ToBeLessThanAsync(BigInteger expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeLessThan", value => value.ToBeLessThan(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeLessThanOrEqual</c>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeLessThanOrEqualAsync(double expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeLessThanOrEqual", value => value.ToBeLessThanOrEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeLessThanOrEqual</c>.</summary>
    public Task ToBeLessThanOrEqualAsync(BigInteger expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeLessThanOrEqual", value => value.ToBeLessThanOrEqual(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeOK</c>, on a read that returns a <see cref="Response"/> or a <see cref="WebResponse"/>.</summary>
    public Task ToBeOKAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeOK", value => value.ToBeOK(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeCloseTo</c>.</summary>
    public Task ToBeCloseToAsync(double expected, int digits = 2, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeCloseTo", value => value.ToBeCloseTo(expected, digits), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toMatchSchema</c>. Returns the schema's output of the read that held, or <c>null</c> when negated.</summary>
    public async Task<TOutput?> ToMatchSchemaAsync<TOutput>(
        StandardSchemaV1<TOutput> schema,
        CancellationToken cancellationToken = default
    )
    {
        TOutput? output = default;
        await PollValueAsync("toMatchSchema", value => output = value.ToMatchSchema(schema), cancellationToken)
            .ConfigureAwait(false);
        return output;
    }

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeInstanceOf</c>.</summary>
    public Task ToBeInstanceOfAsync(Type expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toBeInstanceOf", value => value.ToBeInstanceOf(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toBeInstanceOf</c>.</summary>
    public Task ToBeInstanceOfAsync<TClass>(CancellationToken cancellationToken = default) =>
        ToBeInstanceOfAsync(typeof(TClass), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c>, on a read that returns a delegate.</summary>
    public Task ToThrowAsync(CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with a message.</summary>
    public Task ToThrowAsync(string expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with a pattern.</summary>
    public Task ToThrowAsync(Regex expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with an exception type.</summary>
    public Task ToThrowAsync(Type expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with an exception type.</summary>
    public Task ToThrowAsync<TException>(CancellationToken cancellationToken = default)
        where TException : Exception => ToThrowAsync(typeof(TException), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with an exception.</summary>
    public Task ToThrowAsync(Exception expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(expected), cancellationToken);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: <c>toThrow</c> with an asymmetric matcher.</summary>
    public Task ToThrowAsync(AsymmetricMatcher expected, CancellationToken cancellationToken = default) =>
        PollValueAsync("toThrow", value => value.ToThrow(expected), cancellationToken);

    /// <summary>Runs the value matcher on each completed read; a failed assertion is a sample that does not hold yet (upstream's <c>pollMatcher</c>).</summary>
    private Task PollValueAsync(
        string matcher,
        Action<ValueExpectation<object?>> run,
        CancellationToken cancellationToken
    ) =>
        PollAsync(
            matcher,
            sample =>
            {
                try
                {
                    run(new ValueExpectation<object?>(sample, _negated, null));
                    return ExpectRetry.Outcome.Pass();
                }
                catch (TestException ex) when (ex.Code == "ASSERTION_FAILED")
                {
                    return ExpectRetry.Outcome.Fail(ex.Message);
                }
            },
            cancellationToken
        );

    private Task PollAsync(
        string matcher,
        Func<T, bool> check,
        Func<T, string> describe,
        CancellationToken cancellationToken
    ) =>
        PollAsync(
            matcher,
            value =>
            {
                bool holds;
                try
                {
                    holds = check(value);
                }
                catch (ArgumentException ex)
                {
                    // The matcher refused this value's type, as a sample that does not hold yet.
                    return ExpectRetry.Outcome.Fail(ex.Message);
                }

                return holds != _negated ? ExpectRetry.Outcome.Pass() : ExpectRetry.Outcome.Fail(describe(value));
            },
            cancellationToken
        );

    private async Task PollAsync(
        string matcher,
        Func<T, ExpectRetry.Outcome> evaluate,
        CancellationToken cancellationToken
    )
    {
        await ExpectRetry
            .RetryAsync(
                async token => await _read(token).ConfigureAwait(false),
                sample =>
                    sample.Error is { } error ? ExpectRetry.Outcome.Fail(error.Message) : evaluate((T)sample.Value!),
                new RetryOptions
                {
                    Api = "expect.poll",
                    Label = "expect.poll(...)." + (_negated ? "not." : "") + matcher + "(...)",
                    Timeout = _options.Timeout ?? AssertionTimeout() ?? DefaultTimeout,
                    Intervals = Intervals(_options),
                    Message = _options.Message,
                    NoSample = "no read completed",
                    Clock = _options.Clock,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>The config default of the attempt or suite hook the poll runs in (upstream's <c>context?.assertionTimeout</c>).</summary>
    private static TimeSpan? AssertionTimeout() =>
        Attempts.CurrentAttempt() is { } attempt
            ? attempt.AssertionTimeout
            : TestTimeout.CurrentSuiteHook()?.AssertionTimeout;

    /// <summary>The config default for the pauses of the attempt or suite hook the poll runs in (upstream's <c>context?.pollIntervals</c>).</summary>
    private static IReadOnlyList<TimeSpan>? PollIntervals() =>
        Attempts.CurrentAttempt() is { } attempt
            ? attempt.PollIntervals
            : TestTimeout.CurrentSuiteHook()?.PollIntervals;

    private static IReadOnlyList<TimeSpan> Intervals(PollOptions options)
    {
#pragma warning disable CS0618 // The deprecated alias of Intervals.
        return options.Intervals
            ?? (options.Interval is { } interval ? [interval] : PollIntervals() ?? ExpectRetry.DefaultIntervals);
#pragma warning restore CS0618
    }

    /// <summary>A malformed option would poll forever; it is refused before the first read (upstream's <c>checkOptions</c>).</summary>
    internal static void CheckOptions(PollOptions options)
    {
        ExpectRetry.CheckOptions("expect.poll", options.Timeout);
#pragma warning disable CS0618 // The deprecated alias of Intervals.
        if (options.Interval is { } interval)
        {
            if (options.Intervals is not null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "expect.poll cannot take both interval and intervals"
                );
            }

            if (interval <= TimeSpan.Zero)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "expect.poll interval must be a finite number of milliseconds above 0; got "
                        + interval.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)
                );
            }

            if (Interlocked.Exchange(ref s_warnedInterval, 1) == 0)
            {
                E2E.OutputCapture.Error.WriteLine(
                    "e2e: [warning] expect.poll interval is deprecated. Pass Intervals with one pause."
                );
            }
        }
#pragma warning restore CS0618

        ExpectRetry.CheckIntervals("expect.poll intervals", options.Intervals);
    }
}
