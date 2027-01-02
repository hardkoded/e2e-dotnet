// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace E2E;

/// <summary>
/// The locator matchers of <see cref="LocatorExpect"/>, but an
/// <c>ASSERTION_FAILED</c> or <c>LOCATOR_AMBIGUOUS</c> is kept on the session instead of thrown, and the
/// test body runs on. Any other error, such as <c>INVALID_ARGUMENT</c>, still throws.
/// </summary>
public sealed class SoftLocatorExpect
{
    private readonly LocatorExpect _expect;
    private readonly SoftFailures _failures;

    internal SoftLocatorExpect(LocatorExpect expect, SoftFailures failures)
    {
        _expect = expect;
        _failures = failures;
    }

    /// <summary>Inverts the matcher, as <see cref="LocatorExpect.Not"/>. A failure is still kept, not thrown.</summary>
    public SoftLocatorExpect Not => new(_expect.Not, _failures);

    public Task ToBeVisibleAsync(
        bool visible = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeVisibleAsync(visible, timeout, cancellationToken));

    public Task ToBeHiddenAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeHiddenAsync(timeout, cancellationToken));

    /// <inheritdoc cref="LocatorExpect.ToBeInViewportAsync"/>
    public Task ToBeInViewportAsync(
        double? ratio = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeInViewportAsync(ratio, timeout, cancellationToken));

    public Task ToBeAttachedAsync(
        bool attached = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeAttachedAsync(attached, timeout, cancellationToken));

    public Task ToBeEnabledAsync(
        bool enabled = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeEnabledAsync(enabled, timeout, cancellationToken));

    /// <inheritdoc cref="LocatorExpect.ToBeEditableAsync"/>
    public Task ToBeEditableAsync(
        bool editable = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeEditableAsync(editable, timeout, cancellationToken));

    /// <inheritdoc cref="LocatorExpect.ToBeDisabledAsync"/>
    public Task ToBeDisabledAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeDisabledAsync(timeout, cancellationToken));

    public Task ToBeCheckedAsync(
        bool isChecked = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToBeCheckedAsync(isChecked, timeout, cancellationToken));

    public Task ToBeSelectedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeSelectedAsync(timeout, cancellationToken));

    public Task ToBeExpandedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeExpandedAsync(timeout, cancellationToken));

    public Task ToBeFocusedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeFocusedAsync(timeout, cancellationToken));

    /// <inheritdoc cref="LocatorExpect.ToBeEmptyAsync"/>
    public Task ToBeEmptyAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToBeEmptyAsync(timeout, cancellationToken));

    public Task ToHaveTextAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveTextAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToHaveTextAsync(
        IReadOnlyList<TextMatch> expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveTextAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToContainTextAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToContainTextAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToContainTextAsync(
        IReadOnlyList<TextMatch> expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToContainTextAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToHaveValueAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveValueAsync(expected, timeout, cancellationToken));

    public Task ToHaveAccessibleNameAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveAccessibleNameAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToHaveRoleAsync(string role, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToHaveRoleAsync(role, timeout, cancellationToken));

    public Task ToHaveAttributeAsync(
        string name,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveAttributeAsync(name, timeout, cancellationToken));

    public Task ToHaveAttributeAsync(
        string name,
        TextMatch value,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveAttributeAsync(name, value, ignoreCase, timeout, cancellationToken));

    /// <inheritdoc cref="LocatorExpect.ToHaveClassAsync"/>
    public Task ToHaveClassAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => KeepAsync(_expect.ToHaveClassAsync(expected, timeout, cancellationToken));

    public Task ToHaveScreenshotAsync(
        string? name = null,
        ScreenshotOptions? options = null,
        [CallerFilePath] string? callerFile = null
    ) => KeepAsync(_expect.ToHaveScreenshotAsync(name, options, callerFile));

    public Task ToHaveScreenshotAsync(ScreenshotOptions options, [CallerFilePath] string? callerFile = null) =>
        KeepAsync(_expect.ToHaveScreenshotAsync(options, callerFile));

    public Task ToHaveCountAsync(int count, TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        KeepAsync(_expect.ToHaveCountAsync(count, timeout, cancellationToken));

    private Task KeepAsync(Task matcher) => _failures.KeepAsync(matcher);
}

/// <summary>
/// The screen matchers of <see cref="ScreenExpect"/>, but an
/// <c>ASSERTION_FAILED</c> or <c>LOCATOR_AMBIGUOUS</c> is kept on the session instead of thrown, as <see cref="SoftLocatorExpect"/> does.
/// </summary>
public sealed class SoftScreenExpect
{
    private readonly ScreenExpect _expect;
    private readonly SoftFailures _failures;

    internal SoftScreenExpect(ScreenExpect expect, SoftFailures failures)
    {
        _expect = expect;
        _failures = failures;
    }

    /// <summary>Inverts the matcher, as <see cref="ScreenExpect.Not"/>. A failure is still kept, not thrown.</summary>
    public SoftScreenExpect Not => new(_expect.Not, _failures);

    /// <inheritdoc cref="ScreenExpect.ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/>
    public Task ToHaveURLAsync(
        string expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveURLAsync(expected, ignoreCase, timeout, cancellationToken));

    /// <inheritdoc cref="ScreenExpect.ToHaveURLAsync(Regex, bool?, TimeSpan?, CancellationToken)"/>
    public Task ToHaveURLAsync(
        Regex expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveURLAsync(expected, ignoreCase, timeout, cancellationToken));

    /// <inheritdoc cref="ScreenExpect.ToHaveTitleAsync(TextMatch, TimeSpan?, CancellationToken)"/>
    public Task ToHaveTitleAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveTitleAsync(expected, timeout, cancellationToken));

    public Task ToHaveScreenshotAsync(
        string? name = null,
        ScreenScreenshotOptions? options = null,
        [CallerFilePath] string? callerFile = null
    ) => _failures.KeepAsync(_expect.ToHaveScreenshotAsync(name, options, callerFile));

    public Task ToHaveScreenshotAsync(ScreenScreenshotOptions options, [CallerFilePath] string? callerFile = null) =>
        _failures.KeepAsync(_expect.ToHaveScreenshotAsync(options, callerFile));
}

/// <summary>
/// The browser matchers of <see cref="BrowserExpect"/>, but an
/// <c>ASSERTION_FAILED</c> or <c>LOCATOR_AMBIGUOUS</c> is kept on the session instead of thrown, as <see cref="SoftLocatorExpect"/> does.
/// </summary>
public sealed class SoftBrowserExpect
{
    private readonly BrowserExpect _expect;
    private readonly SoftFailures _failures;

    internal SoftBrowserExpect(BrowserExpect expect, SoftFailures failures)
    {
        _expect = expect;
        _failures = failures;
    }

    /// <summary>Inverts the matcher, as <see cref="BrowserExpect.Not"/>. A failure is still kept, not thrown.</summary>
    public SoftBrowserExpect Not => new(_expect.Not, _failures);

    public Task ToHaveURLAsync(
        string expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveURLAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToHaveURLAsync(
        Regex expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveURLAsync(expected, ignoreCase, timeout, cancellationToken));

    public Task ToHaveTitleAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveTitleAsync(expected, timeout, cancellationToken));

    public Task ToHaveClassAsync(
        Locator target,
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _failures.KeepAsync(_expect.ToHaveClassAsync(target, expected, timeout, cancellationToken));
}

/// <summary>
/// The soft failures of one session. Each kept failure goes to the handler
/// when there is one, otherwise it waits for <see cref="Close"/>. Once closed,
/// nothing is kept and a soft matcher throws as a hard one would. From code a
/// phase left running, a kept-code failure is dropped instead, so the test that runs then is not charged with it.
/// </summary>
internal sealed class SoftFailures
{
    // Upstream's KEPT_CODES.
    private static readonly HashSet<string> KeptCodes = new(StringComparer.Ordinal)
    {
        "ASSERTION_FAILED",
        "LOCATOR_AMBIGUOUS",
    };

    private readonly List<TestException> _failures = [];
    private readonly Action<TestException>? _handler;
    private readonly Lock _gate = new();
    private bool _open = true;
    private bool _kept;
    private readonly List<SurvivedFailure> _survived = [];

    public SoftFailures(Action<TestException>? handler = null)
    {
        _handler = handler;
    }

    /// <summary>Replaces the secrets the attempt knows when the failures are reported; the text as it is outside a session.</summary>
    internal Func<string, string> Redact { get; set; } = static text => text;

    /// <summary>The attempt's steps (upstream's constructor argument <c>steps</c>): a kept failure is settled against them. Null outside a session.</summary>
    internal StepRecorder? Steps { get; set; }

    /// <summary>The kept failures the attempt went on after, as its recordings settle by them (upstream's <c>survived</c>).</summary>
    internal IReadOnlyList<SurvivedFailure> Survived
    {
        get
        {
            lock (_gate)
            {
                return [.. _survived];
            }
        }
    }

    /// <summary>
    /// The test goes on past a kept failure: it settles the recordings it found unconfirmed, and later checks still confirm later steps.
    /// </summary>
    private void Survive()
    {
        lock (_gate)
        {
            if (Steps is { } steps)
            {
                steps.Survive();
                _survived.Add(new SurvivedFailure(steps.LastVerifiedStepIndex, steps.CompletedAgentSteps, -1, true));
            }
        }
    }

    /// <summary>Whether any failure was kept, whether it waits for <see cref="Close"/> or went to the handler.</summary>
    public bool Any
    {
        get
        {
            lock (_gate)
            {
                return _kept;
            }
        }
    }

    /// <summary>Awaits <paramref name="matcher"/> and keeps its <c>ASSERTION_FAILED</c> or <c>LOCATOR_AMBIGUOUS</c>. Any other error still throws.</summary>
    public async Task KeepAsync(Task matcher)
    {
        try
        {
            await matcher.ConfigureAwait(false);
        }
        catch (TestException ex)
        {
            if (!Keep(ex))
            {
                throw;
            }
        }
    }

    public bool Keep(TestException error)
    {
        // Upstream's LEFT_BEHIND: from code a phase left running, a kept-code failure is dropped instead of kept.
        if (PollScopes.LeftRunning() && KeptCodes.Contains(error.Code))
        {
            return true;
        }

        lock (_gate)
        {
            if (!_open || !KeptCodes.Contains(error.Code))
            {
                return false;
            }

            _kept = true;
            Survive();

            if (_handler is null)
            {
                _failures.Add(error);
                return true;
            }
        }

        _handler(error);
        return true;
    }

    /// <summary>
    /// Ends collection and returns one <c>ASSERTION_FAILED</c> for everything kept, or null. Each message passes <see cref="Redact"/> before its
    /// lines are indented under its number: a value that spans lines no longer matches once they are (upstream's <c>close(redact)</c>).
    /// </summary>
    public TestException? Close()
    {
        TestException[] failures;
        lock (_gate)
        {
            _open = false;
            failures = [.. _failures];
            _failures.Clear();
        }

        if (failures.Length == 0)
        {
            return null;
        }

        var lines = new List<string>
        {
            failures.Length.ToString(CultureInfo.InvariantCulture)
                + " soft assertion"
                + (failures.Length == 1 ? "" : "s")
                + " failed",
        };
        for (var i = 0; i < failures.Length; i++)
        {
            lines.Add(
                (i + 1).ToString(CultureInfo.InvariantCulture)
                    + ". "
                    + Redact(failures[i].Message).Replace("\n", "\n   ", StringComparison.Ordinal)
            );
        }

        return ErrorRedaction.Failure("ASSERTION_FAILED", string.Join('\n', lines), failures[0], Redact);
    }
}

/// <summary>
/// The value matchers of <see cref="ValueExpectation{T}"/>, but an <c>ASSERTION_FAILED</c> is kept on the session instead of thrown, and the
/// test body runs on. Any other error, such as <c>INVALID_ARGUMENT</c>, still throws.
/// </summary>
public sealed class SoftValueExpectation<T>
{
    private readonly ValueExpectation<T> _expect;
    private readonly SoftFailures _failures;

    internal SoftValueExpectation(ValueExpectation<T> expect, SoftFailures failures)
    {
        _expect = expect;
        _failures = failures;
    }

    /// <summary>Inverts the matcher, as <see cref="ValueExpectation{T}.Not"/>. A failure is still kept, not thrown.</summary>
    public SoftValueExpectation<T> Not => new(_expect.Not, _failures);

    /// <summary>Softens <see cref="ValueExpectation{T}.Resolves"/>: a failed matcher is kept and the task returned completes.</summary>
    public PromisedValueExpectation Resolves => _expect.Resolves.Softened(_failures);

    /// <summary>Softens <see cref="ValueExpectation{T}.Rejects"/>: a failed matcher is kept and the task returned completes.</summary>
    public PromisedValueExpectation Rejects => _expect.Rejects.Softened(_failures);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBe(T expected) => Keep(() => _expect.ToBe(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToEqual(object? expected) => Keep(() => _expect.ToEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToMatchObject(object expected) => Keep(() => _expect.ToMatchObject(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToStrictEqual(object? expected) => Keep(() => _expect.ToStrictEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToContainEqual(object? expected) => Keep(() => _expect.ToContainEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeInstanceOf(Type expected) => Keep(() => _expect.ToBeInstanceOf(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeInstanceOf<TClass>() => Keep(_expect.ToBeInstanceOf<TClass>);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow() => Keep(_expect.ToThrow);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow(string expected) => Keep(() => _expect.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow(Regex expected) => Keep(() => _expect.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow(Type expected) => Keep(() => _expect.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow<TException>()
        where TException : Exception => Keep(_expect.ToThrow<TException>);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow(Exception expected) => Keep(() => _expect.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToThrow(AsymmetricMatcher expected) => Keep(() => _expect.ToThrow(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeTruthy() => Keep(_expect.ToBeTruthy);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeFalsy() => Keep(_expect.ToBeFalsy);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeNull() => Keep(_expect.ToBeNull);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeUndefined() => Keep(_expect.ToBeUndefined);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeDefined() => Keep(_expect.ToBeDefined);

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToHaveLength(int expected) => Keep(() => _expect.ToHaveLength(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToHaveProperty(string path) => Keep(() => _expect.ToHaveProperty(path));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToHaveProperty(string path, object? expected) => Keep(() => _expect.ToHaveProperty(path, expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToHaveProperty(IReadOnlyList<object> path) => Keep(() => _expect.ToHaveProperty(path));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToHaveProperty(IReadOnlyList<object> path, object? expected) =>
        Keep(() => _expect.ToHaveProperty(path, expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToContain(object? expected) => Keep(() => _expect.ToContain(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToMatch(string expected) => Keep(() => _expect.ToMatch(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToMatch(Regex expected) => Keep(() => _expect.ToMatch(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeGreaterThan(double expected) => Keep(() => _expect.ToBeGreaterThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeGreaterThan(BigInteger expected) => Keep(() => _expect.ToBeGreaterThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeGreaterThanOrEqual(double expected) => Keep(() => _expect.ToBeGreaterThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeGreaterThanOrEqual(BigInteger expected) => Keep(() => _expect.ToBeGreaterThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeLessThan(double expected) => Keep(() => _expect.ToBeLessThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeLessThan(BigInteger expected) => Keep(() => _expect.ToBeLessThan(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    [OverloadResolutionPriority(1)]
    public void ToBeLessThanOrEqual(double expected) => Keep(() => _expect.ToBeLessThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeLessThanOrEqual(BigInteger expected) => Keep(() => _expect.ToBeLessThanOrEqual(expected));

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeOK() => Keep(() => _expect.ToBeOK());

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public void ToBeCloseTo(double expected, int digits = 2) => Keep(() => _expect.ToBeCloseTo(expected, digits));

    /// <summary>
    /// The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept. It returns the schema's output when the value
    /// matches, and <c>null</c> (the default) after a kept failure, as it does when negated.
    /// </summary>
    public TOutput? ToMatchSchema<TOutput>(StandardSchemaV1<TOutput> schema)
    {
        TOutput? output = default;
        Keep(() => output = _expect.ToMatchSchema(schema));
        return output;
    }

    /// <summary>Runs a matcher another package adds to <see cref="ValueExpectation{T}"/>, keeping its failure.</summary>
    internal async Task KeepAsync(Func<ValueExpectation<T>, Task> matcher)
    {
        try
        {
            await matcher(_expect).ConfigureAwait(false);
        }
        catch (TestException ex)
        {
            if (!_failures.Keep(ex))
            {
                throw;
            }
        }
    }

    /// <summary>The matcher of the same name on <see cref="ValueExpectation{T}"/>, with a failure kept.</summary>
    public async Task ToPassAsync(PassOptions? options = null, CancellationToken cancellationToken = default)
    {
        try
        {
            await _expect.ToPassAsync(options, cancellationToken).ConfigureAwait(false);
        }
        catch (TestException ex)
        {
            if (!_failures.Keep(ex))
            {
                throw;
            }
        }
    }

    private void Keep(Action matcher)
    {
        try
        {
            matcher();
        }
        catch (TestException ex)
        {
            if (!_failures.Keep(ex))
            {
                throw;
            }
        }
    }
}
