// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Polling assertions for a <see cref="Locator"/>, <c>expect.soft</c>, and
/// <c>expect.poll</c>, and the value matchers of <c>expect(value)</c>
/// (<c>Expect.That(value)</c>). A passing locator assertion verifies the previous
/// <c>agent.act</c>.
/// </summary>
public static class Expect
{
    /// <summary>
    /// Synchronous matchers over a plain value, such as <c>Expect.That(links, "the playground lists its pages").ToBeGreaterThanOrEqual(2)</c>.
    /// <paramref name="message"/> opens every failure of the check.
    /// </summary>
    public static ValueExpectation<T> That<T>(T actual, string? message = null) => new(actual, negated: false, message);

    /// <summary>
    /// A block to retry with <see cref="ValueExpectation{T}.ToPassAsync(PassOptions?, CancellationToken)"/>: upstream's <c>expect(fn)</c>.
    /// <paramref name="message"/> opens every failure of the check.
    /// </summary>
    public static ValueExpectation<Func<Task>> That(Func<Task> block, string? message = null) =>
        new(block, negated: false, message);

    /// <inheritdoc cref="That(Func{Task}, string?)"/>
    public static ValueExpectation<Func<CancellationToken, Task>> That(
        Func<CancellationToken, Task> block,
        string? message = null
    ) => new(block, negated: false, message);

    /// <inheritdoc cref="That(Func{Task}, string?)"/>
    public static ValueExpectation<Action> That(Action block, string? message = null) =>
        new(block, negated: false, message);

    /// <summary>
    /// The value matchers, but a failure is kept on <paramref name="screen"/>'s session instead of thrown, as <see cref="Soft(Locator, string?)"/>
    /// keeps one. Upstream's <c>expect.soft(value)</c> finds the running attempt on its own; a .NET call has no ambient attempt, so it names the session
    /// through its screen.
    /// </summary>
    public static SoftValueExpectation<T> Soft<T>(Screen screen, T actual, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new SoftValueExpectation<T>(
            new ValueExpectation<T>(actual, negated: false, message),
            screen.SoftFailures
        );
    }

    /// <summary>
    /// A block to retry with <see cref="SoftValueExpectation{T}.ToPassAsync(PassOptions?, CancellationToken)"/>, which keeps a timeout on
    /// <paramref name="screen"/>'s session instead of throwing it: upstream's <c>expect.soft(fn)</c>.
    /// </summary>
    public static SoftValueExpectation<Func<Task>> Soft(Screen screen, Func<Task> block, string? message = null) =>
        Soft<Func<Task>>(screen, block, message);

    /// <inheritdoc cref="Soft(Screen, Func{Task}, string?)"/>
    public static SoftValueExpectation<Func<CancellationToken, Task>> Soft(
        Screen screen,
        Func<CancellationToken, Task> block,
        string? message = null
    ) => Soft<Func<CancellationToken, Task>>(screen, block, message);

    /// <inheritdoc cref="Soft(Screen, Func{Task}, string?)"/>
    public static SoftValueExpectation<Action> Soft(Screen screen, Action block, string? message = null) =>
        Soft<Action>(screen, block, message);

    /// <summary>Matches any instance of <paramref name="sample"/> (any number type for a number type), inside <c>ToEqual</c> and the other structural matchers. <c>typeof(object)</c> also matches <c>null</c>, as upstream's <c>expect.any(Object)</c> does.</summary>
    public static AsymmetricMatcher Any(Type sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new AnyMatcher(sample);
    }

    /// <summary>
    /// JavaScript's <c>undefined</c>, as a value a test passes (.NET-only: C# has no <c>undefined</c>). <c>null</c> is only <c>null</c>:
    /// <c>Expect.That(null).ToBeDefined()</c> passes, <c>Expect.That(Expect.Undefined).ToBeDefined()</c> fails, and <c>ToEqual</c> ignores a
    /// member that holds it, as upstream ignores an <c>undefined</c> property.
    /// </summary>
    public static object Undefined => UndefinedValue.Instance;

    /// <summary>
    /// Matches a number within <paramref name="digits"/> decimal digits of <paramref name="expected"/>, inside <c>ToEqual</c> and the other
    /// structural matchers, by the rule of <see cref="ValueExpectation{T}.ToBeCloseTo(double, int)"/>: the difference must be under half a unit
    /// of the last kept digit. Upstream's <c>expect.closeTo</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <paramref name="digits"/> is negative.</exception>
    public static AsymmetricMatcher CloseTo(double expected, int digits = 2) => new CloseTo(expected, digits);

    /// <summary>Matches everything but <c>null</c> and <see cref="Undefined"/>.</summary>
    public static AsymmetricMatcher Anything() => new AnythingMatcher();

    /// <summary>Matches an object that has every member of <paramref name="sample"/>, equal by <c>ToEqual</c> rules.</summary>
    public static AsymmetricMatcher ObjectContaining(object sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new ObjectContainingMatcher(sample);
    }

    /// <summary>Matches an array that holds every element of <paramref name="sample"/>, in any order.</summary>
    public static AsymmetricMatcher ArrayContaining(IReadOnlyList<object?> sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new ArrayContainingMatcher([.. sample]);
    }

    /// <summary>Matches a string that contains <paramref name="sample"/>.</summary>
    public static AsymmetricMatcher StringContaining(string sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new StringContainingMatcher(sample);
    }

    /// <summary>Matches a string that matches <paramref name="sample"/>, read as a regular expression.</summary>
    public static AsymmetricMatcher StringMatching(string sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new StringMatchingMatcher(sample);
    }

    /// <summary>Matches a string that matches <paramref name="sample"/>.</summary>
    public static AsymmetricMatcher StringMatching(Regex sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return new StringMatchingMatcher(sample);
    }

    /// <summary>
    /// Waits for <paramref name="locator"/> with <see cref="LocatorExpect"/>. <paramref name="message"/> opens every failure of the check,
    /// <c>Not</c> included, and the <c>LOCATOR_AMBIGUOUS</c> error.
    /// </summary>
    public static LocatorExpect That(Locator locator, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(locator);
        return new LocatorExpect(locator, negated: false, message);
    }

    /// <summary>
    /// The matchers an engine attached to <paramref name="member"/> with <see cref="EngineExtend.Expectable{T}"/>, as <typeparamref name="TSurface"/>:
    /// upstream's <c>expect(member)</c> reads that surface where a TypeScript type brands the member. .NET-only name: <c>That&lt;T&gt;(T)</c> already
    /// takes every object as a value, and a C# overload cannot tell an expectable one from another.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: <paramref name="member"/> has no expectation surface, or one of another type.</exception>
    public static TSurface Of<TSurface>(object member)
        where TSurface : class
    {
        ArgumentNullException.ThrowIfNull(member);
        return EngineExtend.ExpectationOf(member) switch
        {
            null => throw new TestException(
                "INVALID_ARGUMENT",
                $"Expect.Of: {member.GetType().Name} has no expectation surface; an engine attaches one with EngineExtend.Expectable"
            ),
            TSurface surface => surface,
            var other => throw new TestException(
                "INVALID_ARGUMENT",
                $"Expect.Of: the expectation surface of {member.GetType().Name} is {other.GetType().Name}, not {typeof(TSurface).Name}"
            ),
        };
    }

    /// <summary>Waits for the browser's URL or title with <see cref="BrowserExpect"/>. A passing matcher verifies the previous act.</summary>
    internal static BrowserExpect That(Browser browser)
    {
        ArgumentNullException.ThrowIfNull(browser);
        return new BrowserExpect(browser, negated: false);
    }

    /// <summary>Compares the whole screen against a stored screenshot with <see cref="ScreenExpect.ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)"/>.</summary>
    public static ScreenExpect That(Screen screen, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new ScreenExpect(screen, negated: false, message);
    }

    /// <inheritdoc cref="That(Screen, string?)"/>
    public static ScreenExpect That(WindowScreen screen, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new ScreenExpect(screen, negated: false, message);
    }

    /// <summary>
    /// The locator matchers, but a failure is kept on the session instead of
    /// thrown and the body runs on. The test fails at the end with every kept
    /// failure. <c>E2ETest</c> records each one as an NUnit assertion failure.
    /// <paramref name="message"/> opens every failure, as <see cref="That(Locator, string?)"/> does.
    /// </summary>
    public static SoftLocatorExpect Soft(Locator locator, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(locator);
        return new SoftLocatorExpect(new LocatorExpect(locator, negated: false, message), locator.Screen.SoftFailures);
    }

    /// <summary>The screen matcher, but a failure is kept as <see cref="Soft(Locator, string?)"/> keeps one.</summary>
    public static SoftScreenExpect Soft(Screen screen, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new SoftScreenExpect(new ScreenExpect(screen, negated: false, message), screen.SoftFailures);
    }

    /// <inheritdoc cref="Soft(Screen, string?)"/>
    public static SoftScreenExpect Soft(WindowScreen screen, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new SoftScreenExpect(new ScreenExpect(screen, negated: false, message), screen.SoftFailures);
    }

    /// <summary>Waits for the context's URL or title with <see cref="BrowserExpect"/>. Upstream's <c>expect(context)</c> on a web target.</summary>
    public static BrowserExpect That(WebContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new BrowserExpect(context.Browser, negated: false);
    }

    /// <summary>The context matchers of <see cref="That(WebContext)"/>, but a failure is kept as <see cref="Soft(Locator, string?)"/> keeps one.</summary>
    public static SoftBrowserExpect Soft(WebContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Soft(context.Browser);
    }

    /// <summary>The browser matchers, but a failure is kept as <see cref="Soft(Locator, string?)"/> keeps one.</summary>
    internal static SoftBrowserExpect Soft(Browser browser)
    {
        ArgumentNullException.ThrowIfNull(browser);
        return new SoftBrowserExpect(new BrowserExpect(browser, negated: false), browser.SoftFailures);
    }

    /// <summary>Re-reads <paramref name="read"/> until the chosen matcher holds or the timeout passes.</summary>
    public static PollExpectation<T> Poll<T>(Func<CancellationToken, Task<T>> read, PollOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        options ??= new PollOptions();
        PollExpectation<T>.CheckOptions(options);
        return new PollExpectation<T>(read, options, negated: false);
    }

    /// <inheritdoc cref="Poll{T}(Func{CancellationToken, Task{T}}, PollOptions?)"/>
    public static PollExpectation<T> Poll<T>(Func<Task<T>> read, PollOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Poll(_ => read(), options);
    }

    /// <inheritdoc cref="Poll{T}(Func{CancellationToken, Task{T}}, PollOptions?)"/>
    public static PollExpectation<T> Poll<T>(Func<T> read, PollOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Poll(_ => Task.FromResult(read()), options);
    }
}

/// <summary>
/// Matchers that retry until they pass or the assertion timeout elapses. Each takes an optional
/// <c>timeout</c> that replaces the assertion timeout for that call.
/// </summary>
public sealed class LocatorExpect
{
    private readonly Locator _locator;
    private readonly bool _negated;
    private readonly string? _message;

    internal LocatorExpect(Locator locator, bool negated, string? message)
    {
        _locator = locator;
        _negated = negated;
        _message = message;
    }

    /// <summary>Inverts the matcher. A negated matcher passes on the first read that satisfies the negation.</summary>
    public LocatorExpect Not => new(_locator, !_negated, _message);

    /// <summary>
    /// Waits for the one match to look like its stored screenshot, the box of the node cut from the screen. See <see cref="ScreenExpect.ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)"/>.
    /// </summary>
    public Task ToHaveScreenshotAsync(
        string? name = null,
        ScreenshotOptions? options = null,
        [CallerFilePath] string? callerFile = null
    ) =>
        ScreenshotAssertion.ExpectScreenshotAsync(
            _locator.Screen,
            _locator,
            _negated,
            _message,
            name,
            options,
            callerFile,
            default
        );

    /// <inheritdoc cref="ToHaveScreenshotAsync(string?, ScreenshotOptions?, string?)"/>
    public Task ToHaveScreenshotAsync(ScreenshotOptions options, [CallerFilePath] string? callerFile = null) =>
        ToHaveScreenshotAsync(null, options, callerFile);

    /// <summary>
    /// Waits for one visible match. <paramref name="visible"/> false waits for hidden or absent, as <see cref="ToBeHiddenAsync"/>.
    /// On a device, a node whose centre the soft keyboard covers is hidden, except for the keyboard's own keys, suggestion bar,
    /// and dock, the focused field, and a container with a child still showing.
    /// </summary>
    public Task ToBeVisibleAsync(
        bool visible = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return VisibilityAsync("toBeVisible", visible, timeout, cancellationToken);
    }

    /// <summary>Waits for hidden or absent state. On a device, a node the soft keyboard covers is hidden, as <see cref="ToBeVisibleAsync"/> describes.</summary>
    public Task ToBeHiddenAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return VisibilityAsync("toBeHidden", visible: false, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for the one match to have a box inside the viewport, once the viewport and every clipping ancestor (a scroll container, a frame)
    /// cut it: on the web, as Playwright's <c>toBeInViewport</c> measures it. No match is outside the viewport, since a device leaves
    /// offscreen nodes out of its tree. <paramref name="ratio"/>, from 0 to 1, is the share of the box that must be inside; 0 asks for any
    /// area, as the default does. An engine that reports only the part of a box that is visible, as a device's does, refuses a
    /// <paramref name="ratio"/> above 0 with <c>UNSUPPORTED_CAPABILITY</c>, even under <see cref="Not"/>.
    /// </summary>
    public Task ToBeInViewportAsync(
        double? ratio = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        var api = "expect." + (_negated ? "not." : "") + "toBeInViewport";
        if (ratio is { } given && !(given >= 0 && given <= 1))
        {
            throw new TestException("INVALID_ARGUMENT", api + " option ratio must be a number from 0 to 1");
        }

        // 0 asks for any area inside, as the default does.
        var minimum = ratio == 0 ? null : ratio;
        LocatorEngine.ViewportRead? read = null;
        return PollAsync(
            "toBeInViewport",
            minimum is { } least
                ? "at least " + least.ToString(CultureInfo.InvariantCulture) + " of its box inside the viewport"
                : "inside the viewport",
            timeout,
            includeHidden: false,
            _ =>
            {
                if (read is null || read.Stale)
                {
                    return new Verdict(null, "a node that went stale before it was measured");
                }

                if (read.Node is null || read.Intersection is not { } intersection)
                {
                    return new Verdict(false, "no node");
                }

                if (!intersection.Intersects)
                {
                    return new Verdict(false, "outside the viewport");
                }

                if (intersection.Ratio is not { } share)
                {
                    return minimum is null
                        ? new Verdict(true, "inside the viewport")
                        : throw new ConfigurationException(
                            EngineErrorCodes.UnsupportedCapability,
                            api
                                + " option ratio needs the share of the box inside the viewport, and this target's engine reports only the part of a box that is visible; drop ratio to check that any of it is"
                        );
                }

                return new Verdict(
                    minimum is null || share > minimum - RatioTolerance,
                    DescribeRatio(share, minimum) + " of its box inside the viewport"
                );
            },
            cancellationToken,
            MissingFrame.Empty,
            async (reads, token) =>
            {
                read = await _locator
                    .Screen.Engine.ReadViewportAsync(_locator.Query, token, reads)
                    .ConfigureAwait(false);
                return read.Node is null ? [] : [read.Node];
            }
        );
    }

    /// <summary>Waits for one match to exist, visible or not. <paramref name="attached"/> false waits for none.</summary>
    public Task ToBeAttachedAsync(
        bool attached = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return PollAsync(
            "toBeAttached",
            attached ? "attached" : "detached",
            timeout,
            includeHidden: true,
            matches =>
                matches.Count > 1
                    ? Verdict.Strict(matches.Count)
                    : new Verdict((matches.Count == 1) == attached, matches.Count == 1 ? "attached" : "no node"),
            cancellationToken,
            MissingFrame.Empty
        );
    }

    /// <summary>Waits for enabled state. <paramref name="enabled"/> false waits for disabled state.</summary>
    public Task ToBeEnabledAsync(
        bool enabled = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return StateAsync(
            "toBeEnabled",
            node => node.States?.Disabled is not true,
            enabled,
            enabled ? "enabled" : "disabled",
            timeout,
            cancellationToken
        );
    }

    /// <summary>Waits for disabled state.</summary>
    public Task ToBeDisabledAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return StateAsync(
            "toBeDisabled",
            node => node.States?.Disabled is true,
            true,
            "disabled",
            timeout,
            cancellationToken
        );
    }

    /// <summary>
    /// Waits for an enabled control that is not read-only; <paramref name="editable"/> false waits for a disabled or read-only one.
    /// Only a node the engine reports a read-only state for is read (on the web, an input, textarea, select, editing host, or a role
    /// that takes <c>aria-readonly</c>); any other node fails either way.
    /// </summary>
    public Task ToBeEditableAsync(
        bool editable = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return PollSingleAsync(
            "toBeEditable",
            editable ? "editable" : "read-only or disabled",
            timeout,
            node =>
                EditState(node) is not { } state
                    ? new Verdict(null, ObservedNoReadOnlyState(node))
                    : new Verdict(state == "editable" == editable, state),
            cancellationToken
        );
    }

    /// <summary>Waits for checked state. <paramref name="isChecked"/> false waits for unchecked state.</summary>
    public Task ToBeCheckedAsync(
        bool isChecked = true,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return StateAsync(
            "toBeChecked",
            node => node.States?.Checked is true,
            isChecked,
            isChecked ? "checked" : "unchecked",
            timeout,
            cancellationToken
        );
    }

    /// <summary>Waits for selected state.</summary>
    public Task ToBeSelectedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return StateAsync(
            "toBeSelected",
            node => node.States?.Selected is true,
            true,
            "selected",
            timeout,
            cancellationToken
        );
    }

    /// <summary>Waits for expanded state.</summary>
    public Task ToBeExpandedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return StateAsync(
            "toBeExpanded",
            node => node.States?.Expanded is true,
            true,
            "expanded",
            timeout,
            cancellationToken
        );
    }

    /// <summary>Waits for focused state.</summary>
    public Task ToBeFocusedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return StateAsync(
            "toBeFocused",
            node => node.States?.Focused is true,
            true,
            "focused",
            timeout,
            cancellationToken
        );
    }

    /// <summary>
    /// Waits for the one match to be empty, as the engine reports it. On the web, as Playwright's <c>toBeEmpty</c> reads it: an input or
    /// textarea by its value as it is (a space is not empty), any other element by its trimmed text content, hidden text included. A
    /// node the engine reports no empty state for fails either way, and a secure field is <c>POLICY_DENIED</c>, negated too.
    /// </summary>
    public Task ToBeEmptyAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        return PollSingleAsync(
            "toBeEmpty",
            "empty",
            timeout,
            node =>
            {
                _locator.DenySecureRead([node]);
                return node.States?.Empty is not { } empty
                    ? new Verdict(null, "no empty state, which this engine does not report")
                    : new Verdict(empty, empty ? "empty" : "not empty");
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Waits for exact normalized text: the node's rendered text (<c>innerText</c> on the web), not its label.
    /// <paramref name="ignoreCase"/> folds a string's case, and adds or removes a pattern's.
    /// </summary>
    public Task ToHaveTextAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextAsync(Field.HasText, expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>Waits for exactly as many matches as entries, each with its entry's text, in order.</summary>
    /// <remarks>
    /// Both list forms check order. To check a complete list of exact, normalized strings in any order, read every row in the intended list
    /// with <see cref="Locator.AllTextContentsAsync(CancellationToken)"/> and compare sorted copies with
    /// <see cref="ValueExpectation{T}.ToEqual(object?)"/>. Each string must appear the expected number of times. This comparison rejects
    /// extra rows and does not match substrings or regular expressions.
    /// </remarks>
    public Task ToHaveTextAsync(
        IReadOnlyList<TextMatch> expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextListAsync(Field.HasText, expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>Waits for contained normalized text.</summary>
    public Task ToContainTextAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextAsync(Field.ContainsText, expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>Waits for each entry to be contained by a distinct match, in order. Extra matches are allowed.</summary>
    /// <remarks>
    /// Both list forms check order. To check a complete list of exact, normalized strings in any order, read every row in the intended list
    /// with <see cref="Locator.AllTextContentsAsync(CancellationToken)"/> and compare sorted copies with
    /// <see cref="ValueExpectation{T}.ToEqual(object?)"/>. Each string must appear the expected number of times. This comparison rejects
    /// extra rows and does not match substrings or regular expressions.
    /// </remarks>
    public Task ToContainTextAsync(
        IReadOnlyList<TextMatch> expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextListAsync(Field.ContainsText, expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>Waits for a form control's value, compared as it is. Fails on a node that is not a form control, negated too.</summary>
    public Task ToHaveValueAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextAsync(Field.Value, expected, null, timeout, cancellationToken);
    }

    /// <summary>Waits for an accessible name.</summary>
    public Task ToHaveAccessibleNameAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        return TextAsync(Field.Name, expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for the one match to have the role, compared as a string. only the exact <c>img</c> reads as <c>image</c>, as <c>GetByRole</c> reads it;
    /// any other string is compared as written, and an empty one is <c>INVALID_ARGUMENT</c>.
    /// </summary>
    public Task ToHaveRoleAsync(string role, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(role))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "expect." + (_negated ? "not." : "") + "toHaveRole role must be a non-empty string"
            );
        }

        var expected = LocatorExpression.CanonicalRole(role);
        return PollSingleAsync(
            "toHaveRole",
            "role " + Quote(expected),
            timeout,
            node => new Verdict(
                string.Equals(node.Role, expected, StringComparison.Ordinal),
                node.Role is null ? "no role" : "role " + Quote(node.Role)
            ),
            cancellationToken
        );
    }

    /// <summary>Waits for the attribute to be present.</summary>
    public Task ToHaveAttributeAsync(
        string name,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(name);
        return AttributeAsync(name, null, null, timeout, cancellationToken);
    }

    /// <summary>Waits for the attribute to be present and its normalized value to match.</summary>
    public Task ToHaveAttributeAsync(
        string name,
        TextMatch value,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        return AttributeAsync(name, value, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for the <c>class</c> attribute of the one match to equal <paramref name="expected"/> after whitespace normalization, or to match it:
    /// a string is the whole class list and a <see cref="Regex"/> is tested against it. An empty <c>class=""</c> is an empty class list; no
    /// <c>class</c> attribute is not. A node that is not there yet keeps the matcher polling, and a node that never arrives fails it as an
    /// assertion observing no node; several matches fail at once with <c>LOCATOR_AMBIGUOUS</c>. An engine that exposes no DOM classes is
    /// <c>UNSUPPORTED_CAPABILITY</c>, negated too. Upstream's <c>expect(locator).toHaveClass</c>.
    /// </summary>
    public Task ToHaveClassAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var api = "expect." + (_negated ? "not." : "") + "toHaveClass";
        return PollSingleAsync(
            "toHaveClass",
            "class " + expected.DescribePattern(),
            timeout,
            node =>
            {
                var actual = LocatorEngine.AttributeOf(node, "class");
                if (actual is null)
                {
                    return new Verdict(false, "no class attribute");
                }

                return new Verdict(
                    TextRules.Compare(actual, expected, contains: false, normalize: true, ignoreCase: null),
                    "class " + Quote(actual)
                );
            },
            cancellationToken,
            guard: () =>
            {
                if (_locator.Screen.Engine.Session?.DomClasses != true)
                {
                    throw new ConfigurationException(
                        "UNSUPPORTED_CAPABILITY",
                        api + " requires a target that exposes DOM classes"
                    );
                }
            }
        );
    }

    /// <summary>Waits for an exact match count.</summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <paramref name="count"/> is negative, negated too.</exception>
    public Task ToHaveCountAsync(int count, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        if (count < 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "expect." + (_negated ? "not." : "") + "toHaveCount count must be a non-negative integer"
            );
        }
        return PollAsync(
            "toHaveCount",
            "count " + Number(count),
            timeout,
            includeHidden: false,
            matches => new Verdict(matches.Count == count, "count " + Number(matches.Count)),
            cancellationToken,
            MissingFrame.Empty
        );
    }

    private Task VisibilityAsync(string matcher, bool visible, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        // Text queries keep hidden matches, so a match can be hidden. Visible is
        // one match that is not hidden; hidden is no match or one hidden match.
        return PollAsync(
            matcher,
            visible ? "visible" : "hidden or absent",
            timeout,
            includeHidden: false,
            matches =>
            {
                if (visible && matches.Count > 1)
                {
                    return Verdict.Strict(matches.Count);
                }

                var shown = matches.Count == 1 && LocatorEngine.IsNodeVisible(matches[0]);
                var observed = matches.Count switch
                {
                    0 => "absent",
                    1 => shown ? "visible" : "hidden",
                    _ => matches.Count.ToString(CultureInfo.InvariantCulture) + " nodes",
                };
                var hidden = matches.Count == 0 || (matches.Count == 1 && !shown);
                return new Verdict(visible ? shown : hidden, observed);
            },
            cancellationToken,
            MissingFrame.Empty
        );
    }

    private Task StateAsync(
        string matcher,
        Func<SemanticNode, bool> state,
        bool expected,
        string describeExpected,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        return PollSingleAsync(
            matcher,
            describeExpected,
            timeout,
            node => new Verdict(state(node) == expected, ObservedStates(node)),
            cancellationToken
        );
    }

    private Task TextAsync(
        Field field,
        TextMatch expected,
        bool? ignoreCase,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var pattern = expected.WithIgnoreCase(ignoreCase);
        return PollSingleAsync(
            field.Matcher,
            field.DescribeExpected(pattern.Describe(ignoreCase)),
            timeout,
            node =>
            {
                if (field.ReadsWithheld)
                {
                    _locator.DenySecureRead([node]);
                }

                var actual = field.Read(node);
                if (actual is null)
                {
                    // No sample of a node without the field can answer, so the matcher fails negated or not.
                    return new Verdict(
                        null,
                        "no "
                            + field.Label
                            + " (not a form control, or a label of a secure field whose value is withheld)"
                    );
                }

                return new Verdict(field.Compare(actual, pattern, ignoreCase), field.Label + " " + field.Print(actual));
            },
            cancellationToken
        );
    }

    private Task TextListAsync(
        Field field,
        IReadOnlyList<TextMatch> expected,
        bool? ignoreCase,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var patterns = expected
            .Select(entry =>
            {
                ArgumentNullException.ThrowIfNull(entry, nameof(expected));
                return entry.WithIgnoreCase(ignoreCase);
            })
            .ToList();
        bool Satisfies(SemanticNode node, TextMatch pattern) =>
            field.Read(node) is { } actual && field.Compare(actual, pattern, ignoreCase);
        return PollAsync(
            field.Matcher,
            field.DescribeExpected(
                "[" + string.Join(", ", patterns.Select(pattern => pattern.Describe(ignoreCase))) + "]"
            ),
            timeout,
            includeHidden: false,
            matches =>
            {
                _locator.DenySecureRead(matches);
                var holds = field.Contains
                    ? MatchesSubsequence(matches, patterns, Satisfies)
                    : MatchesPositionally(matches, patterns, Satisfies);
                return new Verdict(
                    holds,
                    field.Label
                        + " ["
                        + string.Join(
                            ", ",
                            matches.Select(node =>
                                field.Read(node) is { } actual ? field.Print(actual) : "no " + field.Label
                            )
                        )
                        + "]"
                );
            },
            cancellationToken,
            MissingFrame.Empty
        );
    }

    private Task AttributeAsync(
        string name,
        TextMatch? value,
        bool? ignoreCase,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        var pattern = value?.WithIgnoreCase(ignoreCase);
        return PollSingleAsync(
            "toHaveAttribute",
            pattern is null
                ? "attribute \"" + name + "\""
                : "attribute \"" + name + "\" " + pattern.Describe(ignoreCase),
            timeout,
            node =>
            {
                if (LocatorEngine.ReadsFieldValue(name))
                {
                    _locator.DenySecureRead([node]);
                }

                if (LocatorEngine.AttributeOf(node, name) is not { } attribute)
                {
                    return new Verdict(false, "attribute \"" + name + "\" absent");
                }

                var holds =
                    pattern is null
                    || TextRules.Compare(attribute, pattern, contains: false, normalize: true, ignoreCase);
                return new Verdict(holds, "attribute \"" + name + "\" " + Quote(attribute));
            },
            cancellationToken
        );
    }

    /// <summary>A matcher that needs exactly one match before its condition means anything.</summary>
    private Task PollSingleAsync(
        string matcher,
        string describeExpected,
        TimeSpan? timeout,
        Func<SemanticNode, Verdict> check,
        CancellationToken cancellationToken,
        Action? guard = null
    )
    {
        return PollAsync(
            matcher,
            describeExpected,
            timeout,
            includeHidden: false,
            matches =>
                matches.Count switch
                {
                    0 => new Verdict(null, "no node"),
                    1 => check(matches[0]),
                    _ => Verdict.Strict(matches.Count),
                },
            cancellationToken,
            MissingFrame.Empty,
            guard: guard
        );
    }

    /// <summary>
    /// Polls until a read sees the condition hold, or, negated, not hold (see <see cref="Time.PollReadsAsync"/>).
    /// A sample that cannot answer keeps the poll waiting: <c>not.toBeChecked</c> on no node is not a pass.
    /// </summary>
    private Task PollAsync(
        string matcher,
        string describeExpected,
        TimeSpan? timeout,
        bool includeHidden,
        Func<IReadOnlyList<SemanticNode>, Verdict> evaluate,
        CancellationToken cancellationToken,
        MissingFrame missingFrame = MissingFrame.Wait,
        Func<ReadWindow, CancellationToken, Task<IReadOnlyList<SemanticNode>>>? sample = null,
        Action? guard = null
    ) =>
        _locator.Screen.RunStepAsync(
            StepKind.Assertion,
            "expect." + (_negated ? "not." : "") + matcher,
            _locator.Query.Describe(),
            () =>
            {
                guard?.Invoke();
                return PollCoreAsync(
                    matcher,
                    describeExpected,
                    timeout,
                    includeHidden,
                    evaluate,
                    missingFrame,
                    cancellationToken,
                    sample
                );
            },
            verifies: true
        );

    private async Task PollCoreAsync(
        string matcher,
        string describeExpected,
        TimeSpan? timeout,
        bool includeHidden,
        Func<IReadOnlyList<SemanticNode>, Verdict> evaluate,
        MissingFrame missingFrame,
        CancellationToken cancellationToken,
        Func<ReadWindow, CancellationToken, Task<IReadOnlyList<SemanticNode>>>? sample = null
    )
    {
        var given = _locator.Screen.Token(cancellationToken);
        var clock = _locator.Screen.Clock;
        Verdict last = default;
        IReadOnlyList<SemanticNode> lastMatches = [];
        var samples = new SampleHistory("expect", _locator.Screen.Redact);
        try
        {
            var deadline = _locator.Screen.Engine.AssertionDeadlineFor(
                timeout,
                "expect." + (_negated ? "not." : "") + matcher
            );
            await samples
                .RecordAsync(_locator.Screen.Steps, given, () =>
                    _locator.Screen.VerifyAsync(cancellationToken, token => Time.PollReadsAsync(
                            new PollReadsOptions
                            {
                                Deadline = deadline,
                                Reads = _locator.Screen.Reads(deadline),
                                Clock = clock,
                                Token = token,
                                Negated = _negated,
                                Interval = _locator.Screen.PollInterval,
                                Evaluate = async reads =>
                                {
                                    var matches = sample is null
                                        ? await _locator
                                            .ResolveAsync(token, includeHidden, reads, missingFrame)
                                            .ConfigureAwait(false)
                                        : await sample(reads, token).ConfigureAwait(false);
                                    last = evaluate(matches);
                                    lastMatches = matches;
                                    if (last.StrictCount > 1)
                                    {
                                        var ambiguous = await _locator
                                            .Screen.Engine.AmbiguousAsync(_locator.Query, last.StrictCount, token)
                                            .ConfigureAwait(false);
                                        throw ExpectHeading.LabelAmbiguous(ambiguous, _message);
                                    }

                                    samples.Add(
                                        last.Observed
                                            + " ("
                                            + Number(matches.Count)
                                            + (matches.Count == 1 ? " match)" : " matches)")
                                    );
                                    return last.Holds;
                                },
                                OnTimeoutAsync = async cause =>
                                    // With nothing matched, the element may be on a screen the app opened since: `screen` stays on the first.
                                    Failure(
                                        matcher,
                                        describeExpected,
                                        last,
                                        lastMatches,
                                        cause,
                                        lastMatches.Count == 0
                                            ? await _locator.Screen.Engine.MissHintAsync(token).ConfigureAwait(false)
                                            : ""
                                    ),
                            }
                        ))
                )
                .ConfigureAwait(false);
            _locator.Screen.NotifyVerified();
        }
        catch (TestException)
        {
            _locator.Screen.NotifyFailed();
            throw;
        }
        catch (OperationCanceledException ex) when (given.IsCancellationRequested)
        {
            throw new TestException(EngineErrorCodes.Cancelled, "operation cancelled", ex);
        }
    }

    /// <summary>The error a matcher throws at its deadline, built from its last sample.</summary>
    private TestException Failure(
        string matcher,
        string describeExpected,
        Verdict verdict,
        IReadOnlyList<SemanticNode> matches,
        Exception? cause = null,
        string hint = ""
    )
    {
        var name = (_negated ? "not." : "") + matcher;
        var code = verdict.StrictCount > 1 ? "LOCATOR_AMBIGUOUS" : "ASSERTION_FAILED";
        List<string> lines =
        [
            ExpectHeading.WithMessage(_message, "expect." + name + " failed"),
            "locator: " + _locator.Query.Describe(),
            "expected: " + (_negated ? "not " : "") + describeExpected,
            "observed: " + verdict.Observed + " (match count " + Number(matches.Count) + ")",
            .. hint.Length == 0 ? (string[])[] : [hint],
        ];
        var message = string.Join("\n", lines);
        // The same facts, one per field, for a reporter that lays them out.
        var details = new ErrorDetails
        {
            Locator = _locator.Query.Describe(),
            Expected = (_negated ? "not " : "") + describeExpected,
            Observed = verdict.Observed,
            Matches = matches.Count,
        };
        return ErrorRedaction.Failure(code, message, cause, _locator.Screen.Redact, details);
    }

    /// <summary>Slack on a measured share, so <c>ratio: 0.5</c> passes on a box measured at 0.4999999999 (upstream's <c>RATIO_TOLERANCE</c>).</summary>
    private const double RatioTolerance = 1e-9;

    /// <summary>
    /// A measured share as the failure prints it: rounded to three places, unless rounding would show a share that falls short of
    /// <paramref name="minimum"/> as met, which prints in full. Upstream's <c>describeRatio</c>.
    /// </summary>
    private static string DescribeRatio(double ratio, double? minimum)
    {
        var rounded = Math.Round(ratio, 3, MidpointRounding.AwayFromZero);
        if (minimum is not { } least)
        {
            return rounded.ToString(CultureInfo.InvariantCulture);
        }

        var met = ratio > least - RatioTolerance;
        return (rounded >= least) == met
            ? rounded.ToString(CultureInfo.InvariantCulture)
            : ratio.ToString(CultureInfo.InvariantCulture);
    }

    private static bool MatchesPositionally(
        IReadOnlyList<SemanticNode> nodes,
        List<TextMatch> patterns,
        Func<SemanticNode, TextMatch, bool> satisfies
    )
    {
        if (nodes.Count != patterns.Count)
        {
            return false;
        }

        for (var i = 0; i < nodes.Count; i++)
        {
            if (!satisfies(nodes[i], patterns[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether every pattern is satisfied by a distinct node, in order. Greedy, which finds a subsequence whenever one exists.</summary>
    private static bool MatchesSubsequence(
        IReadOnlyList<SemanticNode> nodes,
        List<TextMatch> patterns,
        Func<SemanticNode, TextMatch, bool> satisfies
    )
    {
        var next = 0;
        foreach (var node in nodes)
        {
            if (next == patterns.Count)
            {
                break;
            }

            if (satisfies(node, patterns[next]))
            {
                next++;
            }
        }

        return next == patterns.Count;
    }

    /// <summary>
    /// What <c>ToBeEditableAsync</c> reads: null for a node the engine reports no read-only state for, which the matcher cannot judge;
    /// else disabled first, as Playwright reads it, then read-only.
    /// </summary>
    private static string? EditState(SemanticNode node)
    {
        if (node.States?.Readonly is not { } readOnly)
        {
            return null;
        }

        return node.States?.Disabled is true ? "disabled"
            : readOnly ? "read-only"
            : "editable";
    }

    private static string ObservedNoReadOnlyState(SemanticNode node) =>
        (node.Role is null ? "no role" : "role " + Quote(node.Role)) + ", no read-only state";

    private static string ObservedStates(SemanticNode node)
    {
        var states = node.States ?? new SemanticNodeStates();
        var active = new List<string>();
        void Add(bool? on, string name)
        {
            if (on is true)
            {
                active.Add(name);
            }
        }

        Add(states.Checked, "checked");
        Add(states.Disabled, "disabled");
        Add(states.Expanded, "expanded");
        Add(states.Focused, "focused");
        Add(states.Hidden, "hidden");
        Add(states.Secure, "secure");
        Add(states.Readonly == true, "readonly");
        Add(states.Selected, "selected");
        Add(states.Pressed, "pressed");
        return active.Count == 0 ? "default states" : "states: " + string.Join(", ", active);
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static readonly JsonSerializerOptions QuoteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Prints a value as upstream does with <c>JSON.stringify</c>: quoted, with newlines and quotes escaped.</summary>
    internal static string Quote(string? value) => JsonSerializer.Serialize(value ?? "", QuoteOptions);

    /// <summary>One sample's answer: <see cref="Holds"/> is null when the sample cannot answer, such as no node or several.</summary>
    private readonly record struct Verdict(bool? Holds, string Observed, int StrictCount = 0)
    {
        public static Verdict Strict(int count) => new(null, "matched " + Number(count) + " nodes", count);
    }

    /// <summary>The node field a text matcher reads, and how it compares.</summary>
    private sealed class Field
    {
        public static readonly Field HasText = new(
            "toHaveText",
            "text",
            contains: false,
            normalize: true,
            readsWithheld: true,
            pattern => "text " + pattern
        );

        public static readonly Field ContainsText = new(
            "toContainText",
            "text",
            contains: true,
            normalize: true,
            readsWithheld: true,
            pattern => "text containing " + pattern
        );

        public static readonly Field Value = new(
            "toHaveValue",
            "value",
            contains: false,
            normalize: false,
            readsWithheld: true,
            pattern => "value " + pattern
        );

        public static readonly Field Name = new(
            "toHaveAccessibleName",
            "accessible name",
            contains: false,
            normalize: true,
            readsWithheld: false,
            pattern => "accessible name " + pattern
        );

        /// <summary>
        /// Roles whose node carries a value: the editable roles plus the controls a platform reports a value
        /// for without taking typed text (a range input, a number stepper, a multiple select).
        /// </summary>
        private static readonly HashSet<string> ValueRoles =
        [
            "textbox",
            "searchbox",
            "combobox",
            "spinbutton",
            "slider",
            "listbox",
        ];

        private readonly bool _normalize;

        private Field(
            string matcher,
            string label,
            bool contains,
            bool normalize,
            bool readsWithheld,
            Func<string, string> describeExpected
        )
        {
            Matcher = matcher;
            Label = label;
            Contains = contains;
            _normalize = normalize;
            ReadsWithheld = readsWithheld;
            DescribeExpected = describeExpected;
        }

        public string Matcher { get; }

        public string Label { get; }

        public bool Contains { get; }

        public bool ReadsWithheld { get; }

        public Func<string, string> DescribeExpected { get; }

        /// <summary>
        /// The field as the matcher reads it. Text and name read as the empty string when absent. The web engine
        /// reports text for every node, empty for an icon button, so text falls back to the name only for a node
        /// with no text at all, as the document engine's controls have. A value reads as the empty string only on
        /// a control whose role carries one, because an engine omits an empty value; any other node is not a form
        /// control and has no value (null).
        /// </summary>
        public string? Read(SemanticNode node)
        {
            if (ReferenceEquals(this, Value))
            {
                return node.Value ?? (ValueRoles.Contains(node.Role ?? "") ? "" : null);
            }

            if (ReferenceEquals(this, Name))
            {
                return node.Name ?? "";
            }

            return node.Text ?? node.Name ?? "";
        }

        public bool Compare(string actual, TextMatch pattern, bool? ignoreCase)
        {
            return TextRules.Compare(actual, pattern, Contains, _normalize, ignoreCase);
        }

        public string Print(string actual) => Quote(_normalize ? TextRules.Normalize(actual) : actual);
    }
}

/// <summary>
/// Matchers on the whole screen: <see cref="ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/> and
/// <see cref="ToHaveTitleAsync(TextMatch, TimeSpan?, CancellationToken)"/> on a windowed screen, and
/// <see cref="ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)"/>.
/// </summary>
public sealed class ScreenExpect
{
    private readonly Screen _screen;
    private readonly bool _negated;
    private readonly string? _message;

    internal ScreenExpect(Screen screen, bool negated, string? message)
    {
        _screen = screen;
        _negated = negated;
        _message = message;
    }

    /// <summary>Inverts the matcher: waits for the screen to differ from its stored screenshot.</summary>
    public ScreenExpect Not => new(_screen, !_negated, _message);

    /// <summary>
    /// Waits for the screen's URL to equal <paramref name="expected"/>, resolved against the base URL, or to match it. Both sides are compared
    /// normalized, without the URL's text fragment directive (the part after <c>:~:</c> in the fragment). <paramref name="ignoreCase"/> compares a
    /// string without case and adds the <c>i</c> flag to a <see cref="Regex"/>; false removes it.
    /// A relative string with no base URL is <c>APP_URL_REQUIRED</c> on a target that navigates and <c>INVALID_ARGUMENT</c> on one that does not, as on
    /// Electron. A screen whose engine declares no URL is <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>expect(screen).toHaveURL</c>.
    /// </summary>
    public Task ToHaveURLAsync(
        string expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        return UrlAsync(TextMatch.FromString(expected), expected, ignoreCase, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for the screen's URL to match <paramref name="expected"/>, tested against the URL without its text fragment directive.
    /// <paramref name="ignoreCase"/> true adds <see cref="RegexOptions.IgnoreCase"/> to the pattern, and false removes it. See
    /// <see cref="ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/>.
    /// </summary>
    public Task ToHaveURLAsync(
        Regex expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var pattern = TextMatch.FromRegex(expected);
        return UrlAsync(pattern, pattern.ToString(), ignoreCase, timeout, cancellationToken);
    }

    /// <summary>
    /// Waits for the screen's title to equal <paramref name="expected"/> after whitespace normalization, or to match it: the document's title, or,
    /// on an engine that reports a window title such as Electron or desktop, the OS window's when the document has none. A web tab returns its
    /// document title alone. On a windowed screen (a browser tab, an Electron window, or a desktop window). A screen that is not windowed is
    /// <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>expect(screen).toHaveTitle</c>.
    /// </summary>
    public Task ToHaveTitleAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var api = ApiName("toHaveTitle");
        var window = Windowed(api);
        var windows = WindowsOf(window, api);
        return PollScreenAsync(
            api,
            expected.Pattern is null ? expected.Text! : expected.ToString(),
            "title " + expected.DescribePattern(),
            timeout,
            async (reads, token) =>
            {
                var title = await reads
                    .ReadAsync(budget =>
                        windows.TitleAsync(window.Engine.ReadOperation(budget) with { Signal = token })
                    )
                    .ConfigureAwait(false);
                return (
                    TextRules.Compare(title, expected, contains: false, normalize: true, ignoreCase: null),
                    "title " + LocatorExpect.Quote(title)
                );
            },
            cancellationToken
        );
    }

    private Task UrlAsync(
        TextMatch expected,
        string stepLabel,
        bool? ignoreCase,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        var api = ApiName("toHaveURL");
        var window = Windowed(api);
        var windows = WindowsOf(window, api);
        if (!windows.HasUrl)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                api + " requires a target that exposes screen URLs"
            );
        }

        var navigable = window.Engine.Session?.Verbs.Contains("navigate") == true;
        var matcher = UrlMatcher.Create(api, expected, window.Engine.BaseUrl, navigable, ignoreCase);
        return PollScreenAsync(
            api,
            stepLabel,
            matcher.Expected,
            timeout,
            async (reads, token) =>
            {
                var url = await reads
                    .ReadAsync(budget => windows.UrlAsync(window.Engine.ReadOperation(budget) with { Signal = token }))
                    .ConfigureAwait(false);
                var (matches, observed) = matcher.Evaluate(Urls.WithoutFragmentDirective(url));
                return (matches, observed);
            },
            cancellationToken
        );
    }

    private string ApiName(string matcher) => "expect." + (_negated ? "not." : "") + matcher;

    private WindowScreen Windowed(string api) =>
        _screen is WindowScreen window && !window.IsScoped
            ? window
            : throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                api
                    + " is not available on this screen: call it on a browser tab, an Electron window, or a desktop window"
            );

    private static ISessionWindows WindowsOf(WindowScreen window, string api) =>
        window.Engine.Windows
        ?? throw new ConfigurationException("UNSUPPORTED_CAPABILITY", api + " requires a screen of an engine session");

    private Task PollScreenAsync(
        string api,
        string stepLabel,
        string expectedLabel,
        TimeSpan? timeout,
        Func<ReadWindow, CancellationToken, Task<(bool? Holds, string Observed)>> read,
        CancellationToken cancellationToken
    ) =>
        _screen.RunStepAsync(
            StepKind.Assertion,
            api,
            stepLabel,
            () => PollScreenCoreAsync(api, expectedLabel, timeout, read, cancellationToken),
            verifies: true
        );

    private async Task PollScreenCoreAsync(
        string api,
        string expectedLabel,
        TimeSpan? timeout,
        Func<ReadWindow, CancellationToken, Task<(bool? Holds, string Observed)>> read,
        CancellationToken cancellationToken
    )
    {
        var given = _screen.Token(cancellationToken);
        var clock = _screen.Clock;
        var deadline = _screen.Engine.AssertionDeadlineFor(timeout, api);
        string? observed = null;
        var samples = new SampleHistory("expect", _screen.Redact);
        try
        {
            await samples
                .RecordAsync(_screen.Steps, given, () =>
                    _screen.VerifyAsync(cancellationToken, token => Time.PollReadsAsync(
                            new PollReadsOptions
                            {
                                Deadline = deadline,
                                Reads = _screen.Reads(deadline),
                                Clock = clock,
                                Token = token,
                                Negated = _negated,
                                Interval = _screen.PollInterval,
                                Evaluate = async reads =>
                                {
                                    bool? holds;
                                    try
                                    {
                                        (holds, observed) = await read(reads, token).ConfigureAwait(false);
                                    }
                                    catch (EngineException cause) when (cause.Retryable)
                                    {
                                        observed ??= "nothing: " + cause.Message;
                                        samples.Add(observed);
                                        return null;
                                    }

                                    samples.Add(observed);
                                    return holds;
                                },
                                OnTimeout = cause =>
                                {
                                    var message = string.Join(
                                        "\n",
                                        ExpectHeading.WithMessage(_message, api + " failed"),
                                        "expected: " + (_negated ? "not " : "") + expectedLabel,
                                        "observed: " + (observed ?? "nothing")
                                    );
                                    return ErrorRedaction.Failure("ASSERTION_FAILED", message, cause, _screen.Redact);
                                },
                            }
                        ))
                )
                .ConfigureAwait(false);
            _screen.NotifyVerified();
        }
        catch (TestException)
        {
            _screen.NotifyFailed();
            throw;
        }
        catch (EngineException cause)
        {
            // Upstream's pollScreen: an engine failure as the test reads it, naming the matcher it answered.
            throw ErrorSerializer.TranslateEngineError(cause, " in " + api);
        }
        catch (OperationCanceledException cause) when (given.IsCancellationRequested)
        {
            throw new TestException(EngineErrorCodes.Cancelled, "operation cancelled", cause);
        }
    }

    /// <summary>
    /// Waits for the screen to look like its stored screenshot, <c>&lt;test file&gt;-snapshots/&lt;name&gt;-&lt;target&gt;-&lt;os&gt;.png</c>
    /// beside the file this call is in. <paramref name="name"/> defaults to the test's title and a count. A missing screenshot is
    /// written and fails the call, or, with <c>E2E_UPDATE_SNAPSHOTS=1</c>, written and passed. Only the web engine captures pixels.
    /// </summary>
    public Task ToHaveScreenshotAsync(
        string? name = null,
        ScreenScreenshotOptions? options = null,
        [CallerFilePath] string? callerFile = null
    ) =>
        _screen.IsScoped
            // A scoped screen (a frame) refuses, since its box is not known.
            ? Task.FromException(
                new TestException(
                    "INVALID_ARGUMENT",
                    "toHaveScreenshot compares the whole screen or one locator; call it on screen, or on a locator inside the frame"
                )
            )
            : ScreenshotAssertion.ExpectScreenshotAsync(
                _screen,
                null,
                _negated,
                _message,
                name,
                options,
                callerFile,
                default
            );

    /// <inheritdoc cref="ToHaveScreenshotAsync(string?, ScreenScreenshotOptions?, string?)"/>
    public Task ToHaveScreenshotAsync(ScreenScreenshotOptions options, [CallerFilePath] string? callerFile = null) =>
        ToHaveScreenshotAsync(null, options, callerFile);
}
