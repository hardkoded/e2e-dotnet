// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// <c>expect(screen)</c> and <c>screen.waitForURL</c> of an Electron target: conditions of the screen's own window polled against a deadline, as
/// <c>expect(browser)</c> polls a tab's on the web. Each failure reports the last read. Port of upstream's <c>expectation.ts</c>
/// (<c>WindowConditions</c>) and the <c>waitForURL</c> of <c>page-reads.ts</c>.
/// </summary>
/// <param name="surface">The surface the conditions read.</param>
/// <param name="root">The screen the members are of: its clock, timeouts, and phase bound a poll.</param>
internal sealed partial class WindowConditions(ElectronSurface surface, Screen root)
{
    private readonly ElectronSurface _surface = surface;
    private readonly Screen _root = root;

    /// <summary>The <c>screen.waitForURL</c> step: the poll <c>toHaveURL</c> runs, up to the test timeout. Upstream's <c>waitForURL</c>.</summary>
    public Func<TextMatch, TimeSpan?, CancellationToken, Task> WaitForUrl(EngineStepFactory step)
    {
        const string Name = "screen.waitForURL";
        var run = step.Step<TextMatch, (TimeSpan? Timeout, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = Name,
                Label = args => args[0]?.ToString() ?? "",
                Timeout = _ => EngineStepBudget.None,
                Verifies = true,
            },
            (call, expected, bound) => ElectronExtension.RunAsync(call, bound.Token, async operation =>
                {
                    var fallback = _root.BudgetDeadline is null ? _root.ActionTimeout : Time.Unbounded;
                    await UrlAsync(new PollCall(Name, false), expected, null, bound.Timeout, fallback, operation)
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (expected, timeout, cancellationToken) => run(expected, (timeout, cancellationToken));
    }

    /// <summary>The <c>expect(screen)</c> matchers, or their negations, each recorded as an assertion step. Upstream's <c>expectation</c>.</summary>
    public IElectronExpectation Expectation(EngineStepFactory step, bool negated = false)
    {
        var prefix = $"expect.{(negated ? "not." : "")}";
        var url = Assertion<ElectronUrlExpectOptions>(
            step,
            $"{prefix}toHaveURL",
            (call, expected, options, operation) =>
                UrlAsync(call, expected, options?.IgnoreCase, options?.Timeout, _root.AssertionTimeout, operation),
            negated
        );
        var title = Assertion<ElectronExpectOptions>(
            step,
            $"{prefix}toHaveTitle",
            (call, expected, options, operation) => TitleAsync(call, expected, options?.Timeout, operation),
            negated
        );
        var className = ClassAssertion(step, $"{prefix}toHaveClass", negated);
        return new Matchers(url, title, className, () => Expectation(step, !negated));
    }

    private static Func<TextMatch, TOptions?, Task> Assertion<TOptions>(
        EngineStepFactory step,
        string name,
        Func<PollCall, TextMatch, TOptions?, OperationContext, Task> poll,
        bool negated
    )
        where TOptions : ElectronExpectOptions
    {
        var run = step.Step<TextMatch, TOptions?, bool>(
            new EngineStepOptions
            {
                Name = name,
                Assertion = true,
                Label = args => args[0]?.ToString() ?? "",
                Timeout = _ => EngineStepBudget.None,
            },
            (call, expected, options) => ElectronExtension.RunAsync(call, CancellationToken.None, async operation =>
                {
                    ArgumentNullException.ThrowIfNull(expected);
                    await poll(new PollCall(name, negated), expected, options, operation).ConfigureAwait(false);
                    return true;
                })
        );
        return (expected, options) => run(expected, options);
    }

    private Func<Locator, TextMatch, ElectronExpectOptions?, Task> ClassAssertion(
        EngineStepFactory step,
        string name,
        bool negated
    )
    {
        var run = step.Step<Locator, (TextMatch Expected, ElectronExpectOptions? Options), bool>(
            new EngineStepOptions
            {
                Name = name,
                Assertion = true,
                Label = args =>
                    (((TextMatch Expected, ElectronExpectOptions? Options))args[1]!).Expected?.ToString() ?? "",
                Timeout = _ => EngineStepBudget.None,
            },
            (call, target, bound) => ElectronExtension.RunAsync(call, CancellationToken.None, async operation =>
                {
                    ArgumentNullException.ThrowIfNull(target);
                    ArgumentNullException.ThrowIfNull(bound.Expected);
                    // A locator of another screen would read another window, and its match would verify this one.
                    _root.OwnLocator(target, "expect(screen).toHaveClass");
                    await ClassAsync(
                            new PollCall(name, negated),
                            target,
                            bound.Expected,
                            bound.Options?.Timeout,
                            operation
                        )
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (target, expected, options) => run(target, (expected, options));
    }

    /// <summary>Polls <paramref name="read"/> until it matches, or fails with the last read once the deadline is over. Upstream's <c>poll</c>.</summary>
    private async Task PollAsync(
        PollCall call,
        string label,
        Func<Deadline, Task<Sample>> read,
        Deadline deadline,
        OperationContext operation
    )
    {
        Sample? last = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = _root.Clock,
                    Token = operation.Signal,
                    Negated = call.Negated,
                    Evaluate = async () =>
                    {
                        try
                        {
                            last = await read(deadline).ConfigureAwait(false);
                        }
                        catch (Exception cause) when (Passing(cause, operation.Screen))
                        {
                            // What the read before it saw stays what the failure reports: this one saw nothing.
                            last = new Sample(null, last?.Observed ?? "nothing: the window was loading or closing");
                        }

                        return last.Matches;
                    },
                    OnTimeout = cause =>
                    {
                        var message =
                            $"{call.Name} failed\nexpected: {(call.Negated ? "not " : "")}{label}\nobserved: {last?.Observed ?? "nothing"}";
                        return cause is null
                            ? new TestException("ASSERTION_FAILED", message)
                            : new TestException("ASSERTION_FAILED", message, cause);
                    },
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Whether a failed read is one a wait goes on through: the document went away under it (a navigation), or the window is closed or not
    /// there yet while the app still runs. A read that hangs is the poll's own to judge. Upstream's <c>passing</c>.
    /// </summary>
    private bool Passing(Exception cause, string? screen) =>
        cause is EngineException engine
        && (
            engine.Retryable
            || (engine.Code == EngineErrorCodes.InvalidState && _surface.AppRunning && !_surface.ScreenCrashed(screen))
        );

    private Deadline DeadlineOf(PollCall call, TimeSpan? timeout, TimeSpan fallback) =>
        Time.StepDeadline(timeout, call.Name, fallback, _root.BudgetDeadline, _root.Clock);

    private Task UrlAsync(
        PollCall call,
        TextMatch expected,
        bool? ignoreCase,
        TimeSpan? timeout,
        TimeSpan fallback,
        OperationContext operation
    )
    {
        string? wanted = null;
        // The URL parser drops leading and trailing control characters and spaces before it reads a URL.
        var text = expected.Text?.Trim([.. Enumerable.Range(0, 0x21).Select(code => (char)code)]);
        // An Electron target has no base URL, and the window's own moves with the wait: a relative string has nothing to resolve against.
        if (expected.Pattern is null)
        {
            // A `file:` URL with no slash after the scheme is the URL it parses to alone (`file:index.html` is `file:///index.html`), never a path
            // under the window's own; .NET's `Uri` refuses it.
            if (text is not null && SlashlessFile().IsMatch(text))
            {
                text = "file:///" + text[5..];
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var absolute) || !HasScheme(text!))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{call.Name} takes an absolute URL or a RegExp, not {System.Text.Json.JsonSerializer.Serialize(expected.Text)}: an Electron app has no base URL to resolve it against"
                );
            }

            // Parsed once, on its own: `https:page` would resolve against a base of the same scheme, and the window's moves.
            wanted = absolute.AbsoluteUri;
        }

        var shown = wanted ?? expected.ToString();
        return PollAsync(
            call,
            $"URL {shown}{(ignoreCase == true ? " (ignoring case)" : "")}",
            _ =>
            {
                var url = _surface.WaitedScreenWindow(operation.Screen).Page.Url();
                var matches = wanted is null
                    ? Urls.UrlMatches(url, expected.Pattern!, ignoreCase)
                    : Urls.UrlMatches(url, wanted, wanted, ignoreCase);
                return Task.FromResult(new Sample(matches, $"URL {url}"));
            },
            DeadlineOf(call, timeout, fallback),
            operation
        );
    }

    private Task TitleAsync(PollCall call, TextMatch expected, TimeSpan? timeout, OperationContext operation) =>
        PollAsync(
            call,
            $"title {expected}",
            async deadline =>
            {
                var window = _surface.WaitedScreenWindow(operation.Screen);
                var title = await _surface
                    .CurrentTitleAsync(window, operation with { Timeout = deadline.Remaining(_root.Clock.GetUtcNow()) })
                    .ConfigureAwait(false);
                return new Sample(
                    TextRules.MatchesText(title, expected),
                    $"title {System.Text.Json.JsonSerializer.Serialize(title)}"
                );
            },
            DeadlineOf(call, timeout, _root.AssertionTimeout),
            operation
        );

    private Task ClassAsync(
        PollCall call,
        Locator target,
        TextMatch expected,
        TimeSpan? timeout,
        OperationContext operation
    ) =>
        PollAsync(
            call,
            $"class {expected}",
            async deadline =>
            {
                (bool Found, string? Value) read;
                try
                {
                    // A locator read takes the action timeout; the poll's deadline is the tighter bound.
                    var pending = ReadClassAsync(target);
                    _ = pending.ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                    read = await Time.WithTimeout(pending, deadline.Remaining(_root.Clock.GetUtcNow()), () =>
                            new EngineException(
                                EngineErrorCodes.OperationTimeout,
                                "class read timed out",
                                retryable: false
                            )
                        )
                        .ConfigureAwait(false);
                }
                catch (E2EException cause) when (cause.Code == "LOCATOR_NOT_FOUND")
                {
                    return new Sample(null, "no node");
                }

                if (!read.Found)
                {
                    return new Sample(null, "no node");
                }

                // An absent attribute is no class list at all, which '' does not match, as on the web.
                var value = read.Value;
                if (value is null)
                {
                    return new Sample(false, "no class attribute");
                }

                return new Sample(
                    TextRules.MatchesText(TextRules.Normalize(value), expected),
                    $"class {System.Text.Json.JsonSerializer.Serialize(value)}"
                );
            },
            DeadlineOf(call, timeout, _root.AssertionTimeout),
            operation
        );

    [GeneratedRegex(@"^file:(?![/\\])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex SlashlessFile();

    /// <summary>Whether a text starts with a URL scheme: on Unix <c>Uri</c> reads <c>/page</c> as a file path, where upstream's <c>URL.canParse</c> refuses it.</summary>
    private static bool HasScheme(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"^[A-Za-z][A-Za-z0-9+.\-]*:",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1)
        );

    /// <summary>
    /// The class attribute of one match, null while nothing matches. A read waits for its match until the action timeout, so the poll
    /// samples absence first: a node that never arrives stays an assertion failure. Upstream's <c>readClass</c>.
    /// </summary>
    private static async Task<(bool Found, string? Value)> ReadClassAsync(Locator target)
    {
        if (await target.CountAsync().ConfigureAwait(false) == 0)
        {
            return (false, null);
        }

        return (true, await target.GetAttributeAsync("class").ConfigureAwait(false));
    }

    /// <summary>One read of a poll: whether the condition holds (null: nothing to read yet), and what was seen.</summary>
    private sealed record Sample(bool? Matches, string Observed);

    /// <summary>What names one poll: the call its failure belongs to.</summary>
    private sealed record PollCall(string Name, bool Negated);

    private sealed class Matchers(
        Func<TextMatch, ElectronUrlExpectOptions?, Task> url,
        Func<TextMatch, ElectronExpectOptions?, Task> title,
        Func<Locator, TextMatch, ElectronExpectOptions?, Task> className,
        Func<IElectronExpectation> negation
    ) : IElectronExpectation
    {
        public IElectronExpectation Not => negation();

        public Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null) =>
            url(expected, options);

        public Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null) =>
            title(expected, options);

        public Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null) =>
            className(target, expected, options);
    }
}
