// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Synchronous matchers over a plain value, from <see cref="Expect.That{T}(T, string?)"/>. A failure is an <c>ASSERTION_FAILED</c>
/// <see cref="TestException"/>. The optional message of the call opens every failure, and survives <see cref="Not"/>.
/// </summary>
/// <remarks>
/// .NET has no <c>undefined</c>: <see cref="Expect.Undefined"/> stands for it, and <c>null</c> is only <c>null</c>. Values compare by structure whatever
/// their class: see <see cref="ToEqual(object?)"/>. There is no Standard Schema in .NET: <see cref="ToMatchSchema{TOutput}"/> takes a
/// <see cref="StandardSchemaV1{TOutput}"/> instead, a delegate that any schema library can be adapted to.
/// </remarks>
public sealed class ValueExpectation<T>
{
    private readonly T _actual;
    private readonly bool _negated;
    private readonly string? _message;

    /// <summary>Set by <c>Resolves</c> and <c>Rejects</c>: what the task settled with, which <c>ToThrow</c> may check without a call.</summary>
    private readonly Settled? _settledBy;

    internal ValueExpectation(T actual, bool negated, string? message, Settled? settledBy = null)
    {
        _actual = actual;
        _negated = negated;
        _message = message;
        _settledBy = settledBy;
    }

    internal T Actual => _actual;

    internal bool Negated => _negated;

    internal string? Message => _message;

    /// <summary>Inverts the matcher.</summary>
    public ValueExpectation<T> Not => new(_actual, !_negated, _message, _settledBy);

    /// <summary>
    /// Runs every value matcher on what the <see cref="Task"/> passed to <c>Expect.That</c> resolves with. A task that rejects fails the
    /// assertion. A non-generic <see cref="Task"/> resolves with <see cref="Expect.Undefined"/>.
    /// </summary>
    public PromisedValueExpectation Resolves => new(_actual, Settled.Resolves, _negated, _message, failures: null);

    /// <summary>
    /// Runs every value matcher on the exception the <see cref="Task"/> passed to <c>Expect.That</c> rejects with. A task that resolves fails
    /// the assertion.
    /// </summary>
    public PromisedValueExpectation Rejects => new(_actual, Settled.Rejects, _negated, _message, failures: null);

    /// <summary>
    /// Retries the block passed to <c>Expect.That</c> (an <see cref="Action"/>, a <c>Func&lt;Task&gt;</c>, or a
    /// <c>Func&lt;CancellationToken, Task&gt;</c>) until it runs without throwing or the deadline passes. Negated, it passes on the first try that
    /// throws and fails when the block keeps passing. Anything else is <c>INVALID_ARGUMENT</c>. The timeout and the pauses default to the
    /// <c>toPass</c> config key. A try that is still running when it fails or is cut at the deadline gets its token cancelled.
    /// </summary>
    public async Task ToPassAsync(PassOptions? options = null, CancellationToken cancellationToken = default)
    {
        var label = "expect(...)." + (_negated ? "not." : "") + "toPass()";
        Func<CancellationToken, Task> block = _actual switch
        {
            Func<CancellationToken, Task> withToken => withToken,
            Func<Task> plain => _ => plain(),
            Action sync => _ =>
            {
                sync();
                return Task.CompletedTask;
            },
            _ => throw new TestException("INVALID_ARGUMENT", label + " requires a function"),
        };

        options ??= new PassOptions();
        ExpectRetry.CheckOptions(label, options.Timeout);
        ExpectRetry.CheckIntervals(label + " intervals", options.Intervals);
        var defaults = Attempts.CurrentAttempt() is { } attempt
            ? attempt.ToPass
            : TestTimeout.CurrentSuiteHook()?.ToPass;
        await ExpectRetry
            .RetryAsync(
                async token =>
                {
                    await block(token).ConfigureAwait(false);
                    return null;
                },
                sample =>
                {
                    if (sample.Error is { } error)
                    {
                        return _negated ? ExpectRetry.Outcome.Pass() : ExpectRetry.Outcome.Fail(error.Message, error);
                    }

                    return _negated ? ExpectRetry.Outcome.Fail("the block passed") : ExpectRetry.Outcome.Pass();
                },
                new RetryOptions
                {
                    Api = label,
                    Label = label,
                    Timeout = options.Timeout ?? defaults?.Timeout ?? TimeSpan.Zero,
                    Intervals = options.Intervals ?? defaults?.Intervals ?? ExpectRetry.DefaultIntervals,
                    Message = _message,
                    NoSample = "no try completed",
                    Clock = options.Clock,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>Compares with JavaScript's <c>Object.is</c>: a number equals itself (<c>NaN</c> included), <c>0</c> is not <c>-0</c>, and an object must be the same instance.</summary>
    public void ToBe(T expected) =>
        Check(
            ValueEquality.ObjectIs(_actual, expected),
            () => $"expected {ValueFormat.Of(_actual)} to be {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(_actual)} not to be {ValueFormat.Of(expected)}"
        );

    /// <summary>
    /// Performs recursive structural equality. A class is not compared: a record equals a dictionary of its property names, and a map
    /// (<see cref="IDictionary"/>), a set (<c>ISet&lt;T&gt;</c>), and an array each match by its own rule. Takes <see cref="Expect.Any(Type)"/> and the
    /// other asymmetric matchers anywhere in <paramref name="expected"/>.
    /// </summary>
    public void ToEqual(object? expected) =>
        Check(
            ValueEquality.Equal(_actual, expected),
            () => $"expected {ValueFormat.Of(_actual)} to equal {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(_actual)} not to equal {ValueFormat.Of(expected)}"
        );

    /// <summary>
    /// Jest's <c>toStrictEqual</c>: <see cref="ToEqual(object?)"/> that also compares the class of every object (an anonymous type and a dictionary are the plain object),
    /// and counts a member that holds <see cref="Expect.Undefined"/> as different from a missing one.
    /// </summary>
    public void ToStrictEqual(object? expected) =>
        Check(
            ValueEquality.StrictEqual(_actual, expected),
            () => $"expected {ValueFormat.Strict(_actual)} to strictly equal {ValueFormat.Strict(expected)}",
            () => $"expected {ValueFormat.Strict(_actual)} not to strictly equal {ValueFormat.Strict(expected)}"
        );

    /// <summary>Requires every property of <paramref name="expected"/> to match recursively; extra properties on the value are fine, arrays must match element-wise with equal length.</summary>
    public void ToMatchObject(object expected)
    {
        object? actual = _actual;
        if (actual is null || !ValueEquality.IsObject(actual))
        {
            throw Failure($"toMatchObject requires an object, got {ValueFormat.Of(actual)}");
        }

        if (expected is null || !ValueEquality.IsObject(expected) && expected is not AsymmetricMatcher)
        {
            throw Failure($"toMatchObject takes an object to match against, got {ValueFormat.Of(expected)}");
        }

        Check(
            ValueEquality.Subset(actual, expected),
            () => $"expected {ValueFormat.Of(actual)} to match object {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(actual)} not to match object {ValueFormat.Of(expected)}"
        );
    }

    /// <summary>Requires a truthy value: not <c>null</c>, <see cref="Expect.Undefined"/>, <c>false</c>, <c>0</c>, <c>NaN</c>, or an empty string.</summary>
    public void ToBeTruthy() =>
        Check(
            IsTruthy(_actual),
            () => $"expected {ValueFormat.Of(_actual)} to be truthy",
            () => $"expected {ValueFormat.Of(_actual)} not to be truthy"
        );

    /// <summary>Requires a falsy value.</summary>
    public void ToBeFalsy() =>
        Check(
            !IsTruthy(_actual),
            () => $"expected {ValueFormat.Of(_actual)} to be falsy",
            () => $"expected {ValueFormat.Of(_actual)} not to be falsy"
        );

    /// <summary>Requires <c>null</c>.</summary>
    public void ToBeNull() =>
        Check(
            _actual is null,
            () => $"expected {ValueFormat.Of(_actual)} to be null",
            () => "expected value not to be null"
        );

    /// <summary>Requires <see cref="Expect.Undefined"/>: <c>null</c> is not <c>undefined</c>.</summary>
    public void ToBeUndefined() =>
        Check(
            _actual is UndefinedValue,
            () => $"expected {ValueFormat.Of(_actual)} to be undefined",
            () => "expected value not to be undefined"
        );

    /// <summary>Requires any value but <see cref="Expect.Undefined"/>: <c>null</c> is defined.</summary>
    public void ToBeDefined() =>
        Check(
            _actual is not UndefinedValue,
            () => $"expected {ValueFormat.Of(_actual)} to be defined",
            () => $"expected {ValueFormat.Of(_actual)} not to be defined"
        );

    /// <summary>Requires a <c>length</c> equal to <paramref name="expected"/>: a string, an array, a collection, or anything with a numeric <c>Length</c> or <c>Count</c>.</summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <paramref name="expected"/> is negative, negated too.</exception>
    public void ToHaveLength(int expected)
    {
        if (expected < 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"toHaveLength expected must be a non-negative integer, got {expected.ToString(CultureInfo.InvariantCulture)}"
            );
        }

        object? actual = _actual;
        var length = LengthOf(actual)
            ?? throw Failure($"toHaveLength requires a value with a numeric length, got {ValueFormat.Of(actual)}");
        Check(
            length == expected,
            () => $"expected {ValueFormat.Of(actual)} to have length {expected}, got {length}",
            () => $"expected {ValueFormat.Of(actual)} not to have length {expected}"
        );
    }

    /// <summary>Requires the property at the dotted <paramref name="path"/> to exist. A key that holds a dot needs the list form; the list form also accepts an empty key.</summary>
    public void ToHaveProperty(string path) => HaveProperty(KeysOf(path), path, expected: null);

    /// <summary>Requires the property at the dotted <paramref name="path"/> to equal <paramref name="expected"/> by <see cref="ToEqual(object?)"/> rules.</summary>
    public void ToHaveProperty(string path, object? expected) => HaveProperty(KeysOf(path), path, [expected]);

    /// <summary>Requires the property at <paramref name="path"/>, one key per element, to exist. An element may be an empty key.</summary>
    public void ToHaveProperty(IReadOnlyList<object> path) => HaveProperty(KeysOf(path), path, expected: null);

    /// <summary>Requires the property at <paramref name="path"/>, one key per element, to equal <paramref name="expected"/> by <see cref="ToEqual(object?)"/> rules.</summary>
    public void ToHaveProperty(IReadOnlyList<object> path, object? expected) =>
        HaveProperty(KeysOf(path), path, [expected]);

    /// <summary>Requires string or collection containment. A collection is searched with <see cref="ToEqual(object?)"/> rules.</summary>
    public void ToContain(object? expected)
    {
        object? actual = _actual;
        bool contains;
        if (actual is string text)
        {
            if (expected is not string part)
            {
                throw Failure($"toContain on a string requires a string, got {ValueFormat.Of(expected)}");
            }

            contains = text.Contains(part, StringComparison.Ordinal);
        }
        else if (actual is IEnumerable items)
        {
            contains = items.Cast<object?>().Any(item => ValueEquality.Equal(item, expected));
        }
        else
        {
            throw Failure($"toContain requires a string or collection, got {ValueFormat.Of(actual)}");
        }

        Check(
            contains,
            () => $"expected {ValueFormat.Of(actual)} to contain {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(actual)} not to contain {ValueFormat.Of(expected)}"
        );
    }

    /// <summary>Requires a collection with an item equal to <paramref name="expected"/> by <see cref="ToEqual(object?)"/> rules. It stops at the first match.</summary>
    public void ToContainEqual(object? expected)
    {
        object? actual = _actual;
        if (actual is string or not IEnumerable)
        {
            throw Failure($"toContainEqual requires a collection, got {ValueFormat.Of(actual)}");
        }

        Check(
            ((IEnumerable)actual).Cast<object?>().Any(item => ValueEquality.Equal(item, expected)),
            () => $"expected {ValueFormat.Of(actual)} to contain an item equal to {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(actual)} not to contain an item equal to {ValueFormat.Of(expected)}"
        );
    }

    /// <summary>Requires the value to be an instance of <paramref name="expected"/>, subclasses and implementations included.</summary>
    public void ToBeInstanceOf(Type expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        object? actual = _actual;
        Check(
            expected.IsInstanceOfType(actual),
            () => $"expected {ValueFormat.Strict(actual)} to be an instance of {expected.Name}",
            () => $"expected {ValueFormat.Strict(actual)} not to be an instance of {expected.Name}"
        );
    }

    /// <inheritdoc cref="ToBeInstanceOf(Type)"/>
    public void ToBeInstanceOf<TClass>() => ToBeInstanceOf(typeof(TClass));

    /// <summary>Calls the function (an <see cref="Action"/> or a <c>Func&lt;T&gt;</c>) and requires it to throw anything. </summary>
    public void ToThrow() => Throw(null);

    /// <summary>Calls the function and requires it to throw an exception whose message contains <paramref name="expected"/>.</summary>
    public void ToThrow(string expected) => Throw(expected ?? throw new ArgumentNullException(nameof(expected)));

    /// <summary>Calls the function and requires it to throw an exception whose message matches <paramref name="expected"/>.</summary>
    public void ToThrow(Regex expected) => Throw(expected ?? throw new ArgumentNullException(nameof(expected)));

    /// <summary>Calls the function and requires it to throw an instance of <paramref name="expected"/>.</summary>
    public void ToThrow(Type expected) => Throw(expected ?? throw new ArgumentNullException(nameof(expected)));

    /// <inheritdoc cref="ToThrow(Type)"/>
    public void ToThrow<TException>()
        where TException : Exception => Throw(typeof(TException));

    /// <summary>Calls the function and requires it to throw an exception with the message of <paramref name="expected"/> and the same <see cref="Exception.InnerException"/> chain, whatever its class.</summary>
    public void ToThrow(Exception expected) => Throw(expected ?? throw new ArgumentNullException(nameof(expected)));

    /// <summary>Calls the function and requires the thrown value to satisfy the asymmetric matcher <paramref name="expected"/>.</summary>
    public void ToThrow(AsymmetricMatcher expected) =>
        Throw(expected ?? throw new ArgumentNullException(nameof(expected)));

    /// <summary>
    /// Calls the function and checks what it threw. A rejection is checked as it is, without a call. So is what a task resolved with, unless that
    /// is a function: an exception counts as thrown and any other value as nothing thrown, as in Jest. The thrown <see cref="Task"/> a function
    /// returns is observed, so an async function fails with a hint to use <c>Rejects</c>.
    /// </summary>
    private void Throw(object? expected)
    {
        var wanted = Thrown.DescribeExpected(expected);
        object? actual = _actual;
        var settledBy = actual is Delegate && _settledBy is Settled.Resolves ? null : _settledBy;
        object? thrown = null;
        object? returned = null;
        var didThrow = false;
        if (settledBy is Settled.Rejects || settledBy is Settled.Resolves && actual is Exception)
        {
            (didThrow, thrown) = (true, actual);
        }
        else if (settledBy is Settled.Resolves)
        {
            returned = actual;
        }
        else
        {
            if (actual is not Delegate function || function.GetType().GetMethod("Invoke")!.GetParameters().Length != 0)
            {
                throw Failure($"toThrow requires a function, got {ValueFormat.Of(actual)}");
            }

            try
            {
                returned = function.DynamicInvoke();
            }
            catch (System.Reflection.TargetInvocationException call) when (call.InnerException is not null)
            {
                // A skip of the test inside the function skips the test; it is not an error the function threw.
                if (Skip.IsRuntimeSkip(call.InnerException))
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(call.InnerException).Throw();
                }

                (didThrow, thrown) = (true, call.InnerException);
            }
        }

        // The assertion consumed the call, so a task it returned has no other reader: its failure must not surface as an unobserved exception, whether the check passes or fails.
        if (returned is Task task)
        {
            _ = task.ContinueWith(
                static t => _ = t.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        var not = _negated ? "not " : "";
        var claim = settledBy switch
        {
            Settled.Rejects => $"expected the task {not}to reject{(wanted == "" ? "" : " with")}{wanted}",
            Settled.Resolves => $"expected the task {not}to resolve with{(wanted == "" ? " an error" : wanted)}",
            _ => $"expected the function {not}to throw{wanted}",
        };
        var got = () =>
            settledBy switch
            {
                Settled.Rejects => $"it rejected with {ValueFormat.Of(actual)}",
                Settled.Resolves => $"it resolved with {ValueFormat.Of(actual)}",
                _ when didThrow => $"it threw {ValueFormat.Of(thrown)}",
                _ when returned is Task =>
                    "it returned a task; for an async function use `await Expect.That(task).Rejects.ToThrowAsync()`",
                _ => "it did not throw",
            };
        string Describe() => $"{claim}, but {got()}";
        Check(didThrow && Thrown.MatchesThrown(thrown, expected), Describe, Describe);
    }

    /// <summary>Requires the string to contain <paramref name="expected"/>.</summary>
    public void ToMatch(string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var actual = TextOf("toMatch");
        Check(
            actual.Contains(expected, StringComparison.Ordinal),
            () => $"expected {ValueFormat.Of(actual)} to match {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(actual)} not to match {ValueFormat.Of(expected)}"
        );
    }

    /// <summary>Requires the string to match <paramref name="expected"/>.</summary>
    public void ToMatch(Regex expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var actual = TextOf("toMatch");
        Check(
            expected.IsMatch(actual),
            () => $"expected {ValueFormat.Of(actual)} to match {ValueFormat.Of(expected)}",
            () => $"expected {ValueFormat.Of(actual)} not to match {ValueFormat.Of(expected)}"
        );
    }

    /// <summary>Requires a numeric lower bound.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeGreaterThan(double expected) =>
        Compare("toBeGreaterThan", expected, order => order > 0, "greater than");

    /// <summary>Requires a numeric lower bound, as a <see cref="BigInteger"/> compared exactly.</summary>
    public void ToBeGreaterThan(BigInteger expected) =>
        Compare("toBeGreaterThan", expected, order => order > 0, "greater than");

    /// <summary>Requires a numeric lower bound, inclusive.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeGreaterThanOrEqual(double expected) =>
        Compare("toBeGreaterThanOrEqual", expected, order => order >= 0, "greater than or equal to");

    /// <summary>Requires a numeric lower bound, inclusive, as a <see cref="BigInteger"/> compared exactly.</summary>
    public void ToBeGreaterThanOrEqual(BigInteger expected) =>
        Compare("toBeGreaterThanOrEqual", expected, order => order >= 0, "greater than or equal to");

    /// <summary>Requires a numeric upper bound.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeLessThan(double expected) => Compare("toBeLessThan", expected, order => order < 0, "less than");

    /// <summary>Requires a numeric upper bound, as a <see cref="BigInteger"/> compared exactly.</summary>
    public void ToBeLessThan(BigInteger expected) => Compare("toBeLessThan", expected, order => order < 0, "less than");

    /// <summary>Requires a numeric upper bound, inclusive.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeLessThanOrEqual(double expected) =>
        Compare("toBeLessThanOrEqual", expected, order => order <= 0, "less than or equal to");

    /// <summary>Requires a numeric upper bound, inclusive, as a <see cref="BigInteger"/> compared exactly.</summary>
    public void ToBeLessThanOrEqual(BigInteger expected) =>
        Compare("toBeLessThanOrEqual", expected, order => order <= 0, "less than or equal to");

    /// <summary>
    /// Jest's rule: the difference must be under half a unit of the last kept digit, <c>10 ** -digits / 2</c>, so <c>ToBeCloseTo(60)</c>
    /// accepts 59.996 and rejects 59.99. Infinite values pass only when they are the same infinity.
    /// </summary>
    public void ToBeCloseTo(double expected, int digits = 2)
    {
        var actual = NumberOf("toBeCloseTo");
        if (!CloseTo.ValidDigits(digits))
        {
            throw Failure(
                $"toBeCloseTo digits must be a non-negative integer, got {digits.ToString(CultureInfo.InvariantCulture)}"
            );
        }

        Check(
            CloseTo.IsCloseTo(actual, expected, digits),
            () =>
                $"expected {ValueFormat.Number(actual)} to be close to {ValueFormat.Number(expected)} ({digits} digits)",
            () =>
                $"expected {ValueFormat.Number(actual)} not to be close to {ValueFormat.Number(expected)} ({digits} digits)"
        );
    }

    /// <summary>
    /// Requires a response whose status is 2xx (200 to 299): the <see cref="Response"/> <c>request</c> returns, or the <see cref="WebResponse"/>
    /// <c>WaitForResponseAsync</c> and a route's <c>FetchAsync</c> return. The failure names the status and the URL's origin and path; the body
    /// is never read. A value that is neither fails with <c>toBeOK requires a response</c>, negated too, and its text is never printed.
    /// </summary>
    public void ToBeOK()
    {
        var (status, url) = _actual switch
        {
            Response fetched => (fetched.Status, fetched.Url),
            WebResponse web => (web.Status, web.Url),
            _ => throw Failure("toBeOK requires a response, got " + KindOf(_actual)),
        };

        Check(
            HttpStatus.IsOkStatus(status),
            () => $"expected a 2xx status, got {status.ToString(CultureInfo.InvariantCulture)}{ResponseSource(url)}",
            () =>
                $"expected a status outside 2xx, got {status.ToString(CultureInfo.InvariantCulture)}{ResponseSource(url)}"
        );
    }

    /// <summary>
    /// Validates the value with <paramref name="schema"/>, synchronously. Returns the schema's output (defaults applied, transforms run). A
    /// failure lists every issue, one line each, by its path. A negated check returns <c>null</c> (the default) instead of an output.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <paramref name="schema"/> is <c>null</c>.</exception>
    public TOutput? ToMatchSchema<TOutput>(StandardSchemaV1<TOutput> schema)
    {
        if (schema is null)
        {
            throw new TestException("INVALID_ARGUMENT", "toMatchSchema schema must be a StandardSchemaV1 delegate");
        }

        var result = schema(_actual);
        var issues = result.Issues ?? [];
        Check(
            result.Issues is null,
            () =>
                $"expected {ValueFormat.Of(_actual)} to match the schema:\n"
                + string.Join('\n', issues.Select(issue => "- " + StandardSchema.DescribeIssue(issue))),
            () => $"expected {ValueFormat.Of(_actual)} not to match the schema"
        );
        return _negated || result.Issues is not null ? default : result.Value;
    }

    private void HaveProperty(IReadOnlyList<string> keys, object path, object?[]? expected)
    {
        if (keys.Count == 0 || (path is string && keys.Any(key => key.Length == 0)))
        {
            throw Failure($"toHaveProperty takes a dotted path or an array of keys, got {ValueFormat.Of(path)}");
        }

        var label = string.Join('.', keys);
        object? actual = _actual;
        var present = true;
        var privateCause = false;
        var found = actual;
        foreach (var key in keys)
        {
            var holder = found;
            if (!ValueEquality.TryGetMember(found, key, out found))
            {
                present = false;
                break;
            }

            if (
                holder is Exception error
                && string.Equals(key, nameof(Exception.InnerException), StringComparison.OrdinalIgnoreCase)
                && ErrorSerializer.HasCallerCause(error)
            )
            {
                privateCause = true;
            }
        }

        if (expected is null)
        {
            Check(
                present,
                () => $"expected {ValueFormat.Of(actual)} to have property \"{label}\"",
                () => $"expected {ValueFormat.Of(actual)} not to have property \"{label}\""
            );
            return;
        }

        var value = expected[0];
        var matches = present && ValueEquality.Equal(found, value);
        if (privateCause)
        {
            Check(
                matches,
                () => $"expected private property \"{label}\" to match",
                () => $"expected private property \"{label}\" not to match"
            );
            return;
        }

        Check(
            matches,
            () =>
                present
                    ? $"expected property \"{label}\" of {ValueFormat.Of(actual)} to equal {ValueFormat.Of(value)}, got {ValueFormat.Of(found)}"
                    : $"expected {ValueFormat.Of(actual)} to have property \"{label}\" equal to {ValueFormat.Of(value)}",
            () => $"expected property \"{label}\" of {ValueFormat.Of(actual)} not to equal {ValueFormat.Of(value)}"
        );
    }

    /// <summary>The one body of the four ordering matchers: a number on the left, a phrase for the message.</summary>
    private void Compare(string name, double expected, Func<int, bool> holds, string phrase)
    {
        var actual = NumberOf(name, allowBigInt: true);
        // A BigInteger value is compared without rounding it, as JavaScript compares a bigint with a number.
        var order =
            _actual is BigInteger big ? -OrderOf(expected, big)
            : double.IsNaN(actual) || double.IsNaN(expected) ? null
            : (int?)actual.CompareTo(expected);
        Ordered(order, holds, phrase, ValueFormat.Number(expected));
    }

    private void Compare(string name, BigInteger expected, Func<int, bool> holds, string phrase)
    {
        _ = NumberOf(name, allowBigInt: true);
        Ordered(OrderOf(_actual!, expected), holds, phrase, expected.ToString(CultureInfo.InvariantCulture));
    }

    private void Ordered(int? order, Func<int, bool> holds, string phrase, string bound)
    {
        // A float prints as a number does; an integer or a decimal prints every digit.
        var shown = _actual is float or double
            ? ValueFormat.Number(Convert.ToDouble(_actual, CultureInfo.InvariantCulture))
            : Convert.ToString(_actual, CultureInfo.InvariantCulture);
        Check(
            order is { } sign && holds(sign),
            () => $"expected {shown} to be {phrase} {bound}",
            () => $"expected {shown} not to be {phrase} {bound}"
        );
    }

    // JavaScript compares a number with a bigint mathematically, without rounding either; NaN is on no side of one.
    private static int? OrderOf(object actual, BigInteger bound)
    {
        switch (actual)
        {
            case BigInteger big:
                return big.CompareTo(bound);
            case float or double:
                var number = Convert.ToDouble(actual, CultureInfo.InvariantCulture);
                if (double.IsNaN(number))
                {
                    return null;
                }

                if (double.IsInfinity(number))
                {
                    return Math.Sign(number);
                }

                var floor = Math.Floor(number);
                var whole = new BigInteger(floor).CompareTo(bound);
                return whole != 0 ? whole
                    : number > floor ? 1
                    : 0;
            case decimal exact:
                var below = decimal.Floor(exact);
                var order = new BigInteger(below).CompareTo(bound);
                return order != 0 ? order
                    : exact > below ? 1
                    : 0;
            default:
                return BigInteger
                    .Parse(Convert.ToString(actual, CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture)
                    .CompareTo(bound);
        }
    }

    private double NumberOf(string name, bool allowBigInt = false)
    {
        object? actual = _actual;
        if (ValueEquality.IsNumber(actual))
        {
            return Convert.ToDouble(actual, CultureInfo.InvariantCulture);
        }

        if (allowBigInt && actual is BigInteger big)
        {
            // Upstream's ordering matchers compare a bigint value as a number, as JavaScript does.
            return (double)big;
        }

        throw Failure($"{name} requires a number, got {ValueFormat.Of(actual)}");
    }

    private string TextOf(string name)
    {
        object? actual = _actual;
        return actual as string ?? throw Failure($"{name} requires a string, got {ValueFormat.Of(actual)}");
    }

    /// <summary>Messages are thunks: formatting large values is paid only on failure.</summary>
    private void Check(bool condition, Func<string> positive, Func<string> negative)
    {
        if (_negated)
        {
            if (condition)
            {
                throw Failure(negative());
            }

            return;
        }

        if (!condition)
        {
            throw Failure(positive());
        }
    }

    /// <summary>A value's kind for a message that must not print the value itself (upstream's <c>kindOf</c>).</summary>
    private static string KindOf(object? value) =>
        value switch
        {
            null => "null",
            UndefinedValue => "undefined",
            string => "a string",
            bool => "a boolean",
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal =>
                "a number",
            _ => "an object without a numeric status and a string url",
        };

    /// <summary><c> from &lt;origin&gt;&lt;path&gt;</c> of an http(s) URL, never its credentials, query, or fragment; nothing for any other URL (upstream's <c>responseSource</c>).</summary>
    private static string ResponseSource(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) && (parsed.Scheme == "http" || parsed.Scheme == "https")
            ? " from " + Urls.PrintableUrl(url)
            : "";

    private TestException Failure(string detail) =>
        new("ASSERTION_FAILED", _message is null ? detail : _message + ": " + detail);

    private static bool IsTruthy(object? value) =>
        value switch
        {
            null or UndefinedValue => false,
            bool flag => flag,
            string text => text.Length > 0,
            char character => character != '\0',
            _ when ValueEquality.IsNumber(value) => Convert.ToDouble(value, CultureInfo.InvariantCulture) is var number
                && number != 0
                && !double.IsNaN(number),
            _ => true,
        };

    private static int? LengthOf(object? value)
    {
        switch (value)
        {
            case null:
                return null;
            case string text:
                return text.Length;
            case Array array:
                return array.Length;
            case IDictionary when ValueEquality.TryGetMember(value, "length", out var named) && named is int declared:
                return declared;
            case ICollection collection:
                return collection.Count;
        }

        foreach (var name in new[] { "length", "count" })
        {
            if (ValueEquality.TryGetMember(value, name, out var found) && found is int number)
            {
                return number;
            }
        }

        return null;
    }

    private static string[] KeysOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Split('.');
    }

    private static string[] KeysOf(IReadOnlyList<object> path) =>
        [.. path.Select(key => Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty)];
}

/// <summary>
/// Upstream's <c>StandardSchemaV1.Issue</c>: one problem with a value, and the path to it. .NET has no Standard Schema, so a schema is any
/// <see cref="StandardSchemaV1{TOutput}"/>.
/// </summary>
/// <param name="Message">What is wrong, as the schema says it.</param>
/// <param name="Path">The keys and indexes from the root to the value, or <c>null</c> for an issue at the root.</param>
public sealed record StandardSchemaV1Issue(string Message, IReadOnlyList<object>? Path = null);

/// <summary>
/// Upstream's <c>StandardSchemaV1.Result</c>: the output when the value matches, or the issues when it does not. <see cref="Issues"/> is
/// <c>null</c> on a match.
/// </summary>
public sealed record StandardSchemaV1Result<TOutput>(TOutput? Value, IReadOnlyList<StandardSchemaV1Issue>? Issues)
{
    /// <summary>A match, with the output to return.</summary>
    public static StandardSchemaV1Result<TOutput> Success(TOutput value) => new(value, null);

    /// <summary>A mismatch, with every issue found.</summary>
    public static StandardSchemaV1Result<TOutput> Failure(IReadOnlyList<StandardSchemaV1Issue> issues) =>
        new(default, issues);
}

/// <summary>
/// .NET-only stand-in for a Standard Schema v1 (Zod, Valibot, ArkType, ...): validates a value synchronously and returns the output or the
/// issues. Adapt a schema library with a lambda. A schema that validates asynchronously cannot be passed, because the return type is
/// synchronous.
/// </summary>
/// <param name="value">The value under test, as <see cref="ValueExpectation{T}"/> holds it.</param>
public delegate StandardSchemaV1Result<TOutput> StandardSchemaV1<TOutput>(object? value);

/// <summary>Which outcome of a task <c>Resolves</c> or <c>Rejects</c> hands to the matcher.</summary>
internal enum Settled
{
    Resolves,
    Rejects,
}

/// <summary>.NET-only: the value of <see cref="Expect.Undefined"/>, JavaScript's <c>undefined</c>, which C# has no counterpart for.</summary>
internal sealed class UndefinedValue
{
    public static UndefinedValue Instance { get; } = new();

    private UndefinedValue() { }

    public override string ToString() => "undefined";
}

/// <summary>.NET-only: <c>format</c> of upstream's <c>values.ts</c>, which reads a value the way <c>JSON.stringify</c> does.</summary>
internal static class ValueFormat
{
    private const int MaxDepth = 32;

    // The values one print walks into, over all its branches: depth alone lets two such getters print two to the power of the depth.
    private const int MaxWalked = 10_000;

    private sealed class Walk : List<object>
    {
        public int Left { get; set; } = MaxWalked;
    }

    /// <summary><c>format</c> of upstream's <c>format.ts</c>. It never throws: a value whose members or items do prints as its own text.</summary>
    public static string Of(object? value)
    {
        try
        {
            return Of(value, []);
        }
#pragma warning disable CA1031 // A diagnostic: what a getter or an enumerator throws must not replace the failure it describes.
        catch (Exception)
#pragma warning restore CA1031
        {
            return Text(value);
        }
    }

    // Upstream's String(value), and its '[object Object]' when that throws too.
    private static string Text(object? value)
    {
        try
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "[object Object]";
        }
#pragma warning disable CA1031 // As above.
        catch (Exception)
#pragma warning restore CA1031
        {
            return "[object Object]";
        }
    }

    public static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>formatStrict</c> of upstream's <c>format.ts</c>: what <c>ToStrictEqual</c> and <c>ToBeInstanceOf</c> print, the way equality sees the value.
    /// A member that holds <see cref="Expect.Undefined"/> is kept, and a class that is not anonymous opens with its name.
    /// </summary>
    public static string Strict(object? value) => Of(value, [], strict: true);

    private static string Of(object? value, Walk seen, bool strict = false)
    {
        switch (value)
        {
            case null:
                return "null";
            // JSON.stringify gives {} for an ArrayBuffer and a DataView; the strict print shows the bytes.
            case Memory<byte> or ReadOnlyMemory<byte> or ArraySegment<byte> when !strict:
                return "{}";
            case Memory<byte> memory:
                return "Memory<Byte> " + Bytes(memory.Span);
            case ReadOnlyMemory<byte> memory:
                return "ReadOnlyMemory<Byte> " + Bytes(memory.Span);
            case ArraySegment<byte> segment:
                return "ArraySegment<Byte> " + Bytes(segment.AsSpan());
            case UndefinedValue:
                // JSON.stringify gives undefined at the top, and String(undefined) is the text.
                return "undefined";
            case string text:
                return JsonQuote.Of(text);
            case char character:
                return JsonQuote.Of(character.ToString());
            case bool flag:
                return flag ? "true" : "false";
            case Regex pattern:
                return "/" + pattern + "/";
            case AsymmetricMatcher matcher:
                return matcher.Describe();
            case Guid or TimeSpan or Uri or DateOnly or TimeOnly:
                return JsonQuote.Of(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
            case DateTime moment:
                return JsonQuote.Of(moment.ToString("o", CultureInfo.InvariantCulture));
            case DateTimeOffset moment:
                return JsonQuote.Of(moment.ToString("o", CultureInfo.InvariantCulture));
            case Exception error:
                return JsonQuote.Of(error.GetType().Name + ": " + error.Message);
            case Delegate callback:
                return "[Function " + callback.Method.Name + "]";
            case Type type:
                return type.Name;
            // A file or directory links back to its parents through a new instance each time, which the cycle check never meets.
            case FileSystemInfo entry:
                return JsonQuote.Of(entry.ToString());
            case BigInteger or Int128 or UInt128 or Half:
                return ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture);
            case IFormattable formattable when value.GetType().IsPrimitive || value is decimal:
                return formattable.ToString(value is double or float ? "R" : null, CultureInfo.InvariantCulture);
        }

        if (value.GetType().IsEnum)
        {
            return JsonQuote.Of(value.ToString() ?? string.Empty);
        }

        if (seen.Any(item => ReferenceEquals(item, value)))
        {
            return "[Circular]";
        }

        // Any other type whose getters make a new instance each time ends here, not in a stack overflow.
        if (seen.Count >= MaxDepth || seen.Left-- <= 0)
        {
            return "[...]";
        }

        seen.Add(value);
        try
        {
            if (value is IDictionary dictionary)
            {
                var entries = ValueEquality
                    .Pairs(dictionary)
                    .Select(entry =>
                        JsonQuote.Of(Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? string.Empty)
                        + ":"
                        + NestedOf(entry.Value, seen, strict)
                    );
                return Named(value, strict) + "{" + string.Join(',', entries) + "}";
            }

            if (value is IEnumerable items)
            {
                // A lazy source may never end: print at most 100 of its items, as a preview.
                var lazy = items is not ICollection;
                var shown = items
                    .Cast<object?>()
                    .Take(lazy ? 101 : int.MaxValue)
                    .Select(item => NestedOf(item, seen, strict))
                    .ToList();
                var more = lazy && shown.Count > 100;
                return "[" + string.Join(',', more ? shown.Take(100) : shown) + (more ? ",..." : "") + "]";
            }

            var members = ValueEquality
                .Members(value)
                .Select(member => JsonQuote.Of(member.Key) + ":" + NestedOf(member.Value, seen, strict));
            return Named(value, strict) + "{" + string.Join(',', members) + "}";
        }
        finally
        {
            seen.RemoveAt(seen.Count - 1);
        }
    }

    // The text of a value nested in an object or an array: as JSON.stringify's replacer, an undefined is the string
    // "[undefined]", and a non-finite number is the string "[NaN]" and friends.
    private static string NestedOf(object? value, Walk seen, bool strict)
    {
        if (!strict)
        {
            if (value is UndefinedValue)
            {
                return JsonQuote.Of("[undefined]");
            }

            if (value is double number && !double.IsFinite(number))
            {
                return JsonQuote.Of("[" + number + "]");
            }
        }

        return Of(value, seen, strict);
    }

    private static string Bytes(ReadOnlySpan<byte> bytes) => "[" + string.Join(',', bytes.ToArray()) + "]";

    /// <summary>A strict print opens an object with its class name, as <c>Order { id: 1 }</c>; an anonymous type, a dictionary and a list print bare.</summary>
    private static string Named(object value, bool strict)
    {
        var type = value.GetType();
        if (!strict || type.Name.StartsWith('<') || value is IDictionary && !ValueEquality.IsDictionarySubclass(type))
        {
            return "";
        }

        // A closed generic keeps its arguments: A<Int32> and B<Int32> must not print alike.
        var name = type.IsGenericType
            ? type.Name[..type.Name.IndexOf('`')]
                + "<"
                + string.Join(",", type.GetGenericArguments().Select(a => a.Name))
                + ">"
            : type.Name;
        return name + " ";
    }
}
