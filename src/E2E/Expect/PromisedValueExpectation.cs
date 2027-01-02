// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Every value matcher of <see cref="ValueExpectation{T}"/>, run on what a <see cref="Task"/> settles with: <see cref="ValueExpectation{T}.Resolves"/>
/// hands the matcher the result, <see cref="ValueExpectation{T}.Rejects"/> the exception. Upstream's <c>PromisedValueExpectation</c>, from
/// <c>.resolves</c> and <c>.rejects</c>. Each matcher returns a <see cref="Task"/> to await. Inside a test the call is tracked like a poll: a
/// phase that returns without awaiting it fails with <c>STEP_NOT_AWAITED</c>, and the matcher is cancelled with the phase.
/// </summary>
/// <remarks>
/// Negation inverts the matcher and never the settling: <c>Not.ToBeAsync(1)</c> on <see cref="ValueExpectation{T}.Resolves"/> still fails a task
/// that rejects. A value that is not a <see cref="Task"/> is <c>INVALID_ARGUMENT</c>. .NET has no thenable, so only a <see cref="Task"/> is taken.
/// </remarks>
public sealed class PromisedValueExpectation
{
    private readonly object? _actual;
    private readonly Settled _kind;
    private readonly bool _negated;
    private readonly string? _message;
    private readonly SoftFailures? _failures;

    internal PromisedValueExpectation(
        object? actual,
        Settled kind,
        bool negated,
        string? message,
        SoftFailures? failures
    )
    {
        _actual = actual;
        _kind = kind;
        _negated = negated;
        _message = message;
        _failures = failures;
    }

    /// <summary>Inverts the matcher, never the settling.</summary>
    public PromisedValueExpectation Not => new(_actual, _kind, !_negated, _message, _failures);

    internal PromisedValueExpectation Softened(SoftFailures failures) =>
        new(_actual, _kind, _negated, _message, failures);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeAsync(object? expected) => RunAsync("toBe", value => value.ToBe(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToEqualAsync(object? expected) => RunAsync("toEqual", value => value.ToEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToStrictEqualAsync(object? expected) =>
        RunAsync("toStrictEqual", value => value.ToStrictEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToMatchObjectAsync(object expected) =>
        RunAsync("toMatchObject", value => value.ToMatchObject(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeTruthyAsync() => RunAsync("toBeTruthy", value => value.ToBeTruthy());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeFalsyAsync() => RunAsync("toBeFalsy", value => value.ToBeFalsy());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeNullAsync() => RunAsync("toBeNull", value => value.ToBeNull());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeUndefinedAsync() => RunAsync("toBeUndefined", value => value.ToBeUndefined());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeDefinedAsync() => RunAsync("toBeDefined", value => value.ToBeDefined());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToHaveLengthAsync(int expected) => RunAsync("toHaveLength", value => value.ToHaveLength(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToHavePropertyAsync(string path) => RunAsync("toHaveProperty", value => value.ToHaveProperty(path));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToHavePropertyAsync(string path, object? expected) =>
        RunAsync("toHaveProperty", value => value.ToHaveProperty(path, expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToHavePropertyAsync(IReadOnlyList<object> path) =>
        RunAsync("toHaveProperty", value => value.ToHaveProperty(path));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToHavePropertyAsync(IReadOnlyList<object> path, object? expected) =>
        RunAsync("toHaveProperty", value => value.ToHaveProperty(path, expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToContainAsync(object? expected) => RunAsync("toContain", value => value.ToContain(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToContainEqualAsync(object? expected) =>
        RunAsync("toContainEqual", value => value.ToContainEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToMatchAsync(string expected) => RunAsync("toMatch", value => value.ToMatch(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToMatchAsync(Regex expected) => RunAsync("toMatch", value => value.ToMatch(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeGreaterThanAsync(double expected) =>
        RunAsync("toBeGreaterThan", value => value.ToBeGreaterThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeGreaterThanAsync(BigInteger expected) =>
        RunAsync("toBeGreaterThan", value => value.ToBeGreaterThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeGreaterThanOrEqualAsync(double expected) =>
        RunAsync("toBeGreaterThanOrEqual", value => value.ToBeGreaterThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeGreaterThanOrEqualAsync(BigInteger expected) =>
        RunAsync("toBeGreaterThanOrEqual", value => value.ToBeGreaterThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeLessThanAsync(double expected) => RunAsync("toBeLessThan", value => value.ToBeLessThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeLessThanAsync(BigInteger expected) =>
        RunAsync("toBeLessThan", value => value.ToBeLessThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    [OverloadResolutionPriority(1)]
    public Task ToBeLessThanOrEqualAsync(double expected) =>
        RunAsync("toBeLessThanOrEqual", value => value.ToBeLessThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeLessThanOrEqualAsync(BigInteger expected) =>
        RunAsync("toBeLessThanOrEqual", value => value.ToBeLessThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeCloseToAsync(double expected, int digits = 2) =>
        RunAsync("toBeCloseTo", value => value.ToBeCloseTo(expected, digits));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeOKAsync() => RunAsync("toBeOK", value => value.ToBeOK());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeInstanceOfAsync(Type expected) =>
        RunAsync("toBeInstanceOf", value => value.ToBeInstanceOf(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>.</summary>
    public Task ToBeInstanceOfAsync<TClass>() => ToBeInstanceOfAsync(typeof(TClass));

    /// <summary>
    /// <see cref="ValueExpectation{T}.ToThrow()"/> on the settled value. After <see cref="ValueExpectation{T}.Rejects"/> the exception is
    /// checked as it is, without a call. After <see cref="ValueExpectation{T}.Resolves"/> an exception counts as thrown, any other value as
    /// nothing thrown, and a function is called.
    /// </summary>
    public Task ToThrowAsync() => RunAsync("toThrow", value => value.ToThrow());

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync(string expected) => RunAsync("toThrow", value => value.ToThrow(expected));

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync(Regex expected) => RunAsync("toThrow", value => value.ToThrow(expected));

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync(Type expected) => RunAsync("toThrow", value => value.ToThrow(expected));

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync<TException>()
        where TException : Exception => ToThrowAsync(typeof(TException));

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync(Exception expected) => RunAsync("toThrow", value => value.ToThrow(expected));

    /// <inheritdoc cref="ToThrowAsync()"/>
    public Task ToThrowAsync(AsymmetricMatcher expected) => RunAsync("toThrow", value => value.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>: returns the schema's output, or <c>default(TOutput)</c> (<c>null</c> for a reference type, <c>0</c> for an int) after a kept failure or when negated.</summary>
    public Task<TOutput?> ToMatchSchemaAsync<TOutput>(StandardSchemaV1<TOutput> schema) =>
        RunAsync("toMatchSchema", value => value.ToMatchSchema(schema));

    private Task RunAsync(string name, Action<ValueExpectation<object?>> matcher) => RunAsync<object?>(name, value =>
        {
            matcher(value);
            return null;
        });

    private Task<TResult?> RunAsync<TResult>(string name, Func<ValueExpectation<object?>, TResult?> matcher)
    {
        var label =
            $"expect(...).{(_kind is Settled.Resolves ? "resolves" : "rejects")}.{(_negated ? "not." : "")}{name}(...)";
        return ExpectRetry.Track(label, new StackTrace(1, fNeedFileInfo: true), async token =>
        {
            try
            {
                var settledWith = await SettledAsync(token).ConfigureAwait(false);
                // Cut between the settling and here: the matcher may call the user's function, which must not run after its phase.
                token.ThrowIfCancellationRequested();
                return matcher(new ValueExpectation<object?>(settledWith, _negated, _message, _kind));
            }
            catch (TestException ex) when (_failures?.Keep(ex) == true)
            {
                return default;
            }
        });
    }

    /// <summary>The task's result for <c>Resolves</c> or its exception for <c>Rejects</c>; the other outcome fails the assertion.</summary>
    private async Task<object?> SettledAsync(CancellationToken token)
    {
        var kind = _kind is Settled.Resolves ? "resolves" : "rejects";
        if (token.IsCancellationRequested)
        {
            // A matcher started after its phase ended starts nothing, but the caller handed the task over: its failure is observed here too.
            if (_actual is Task late)
            {
                Observe(late);
            }

            throw new OperationCanceledException(token);
        }

        if (_actual is not Task task)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"expect(...).{kind} requires a task, got {ValueFormat.Of(_actual)}"
            );
        }

        object? value = null;
        Exception? error = null;
        try
        {
            await task.WaitAsync(token).ConfigureAwait(false);
            value = ResultOf(task);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Observe(task);
            throw;
        }
        catch (Exception rejection)
        {
            // A task that rejected with the skip of the test skips the test, as the call would.
            if (Skip.IsRuntimeSkip(rejection))
            {
                throw;
            }

            error = rejection;
        }

        if (_kind is Settled.Resolves)
        {
            return error is null
                ? value
                : throw Failure($"expected the task to resolve, but it rejected with {ValueFormat.Of(error)}");
        }

        return error ?? throw Failure($"expected the task to reject, but it resolved with {ValueFormat.Of(value)}");
    }

    private TestException Failure(string detail) =>
        new("ASSERTION_FAILED", _message is null ? detail : _message + ": " + detail);

    /// <summary>A non-generic <see cref="Task"/> resolves with <see cref="Expect.Undefined"/>, as a promise of nothing does with <c>undefined</c>.</summary>
    private static object? ResultOf(Task task)
    {
        var type = task.GetType();
        if (!type.IsGenericType || type.GetGenericArguments()[0].Name == "VoidTaskResult")
        {
            return UndefinedValue.Instance;
        }

        return type.GetProperty("Result")!.GetValue(task);
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
}
