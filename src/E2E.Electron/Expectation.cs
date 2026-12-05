// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// <c>expect(electron)</c> and <c>electron.waitForURL</c>: conditions of the active window polled against the assertion timeout, as
/// <c>expect(browser)</c> polls a tab's on the web. Each failure reports the last read. Port of upstream's <c>expectation.ts</c>
/// (<c>WindowConditions</c>). .NET-only: the fixture context's assertion timeout, signal, and operations are passed as
/// <paramref name="assertionTimeout"/>, <paramref name="signal"/>, and <paramref name="operation"/>, since the port's
/// <see cref="EngineFixtureContext"/> has none of them yet (#2737).
/// </summary>
/// <param name="surface">The surface the conditions read.</param>
/// <param name="assertionTimeout">How long a condition polls unless its call names a timeout.</param>
/// <param name="signal">Cancels a poll.</param>
/// <param name="operation">Makes the operation a read runs under, with the timeout a call was given.</param>
internal sealed class WindowConditions(
    ElectronSurface surface,
    TimeSpan assertionTimeout,
    CancellationToken signal,
    Func<TimeSpan, OperationContext> operation
)
{
    private readonly ElectronSurface _surface = surface;
    private readonly Func<TimeSpan, OperationContext> _operation = operation;

    /// <summary>How often a read of one window checks that the window is still the active one.</summary>
    private static readonly TimeSpan s_activeCheck = TimeSpan.FromMilliseconds(50);

    /// <summary><c>electron.waitForURL()</c>: the poll <c>expect(electron).toHaveURL</c> runs. Upstream's <c>waitForURL</c>.</summary>
    public Task WaitForUrlAsync(TextMatch expected, TimeSpan? timeout) =>
        UrlAsync(new PollCall("electron.waitForURL", "electron.waitForURL", false), expected, null, timeout);

    /// <summary>The <c>expect(electron)</c> matchers, or their negations. Upstream's <c>expectation</c>.</summary>
    public IElectronExpectation Expectation(bool negated = false) => new Matchers(this, negated);

    /// <summary>Polls <paramref name="read"/> until it matches, or fails with the last read once the assertion timeout (or <paramref name="timeout"/>) is over.</summary>
    private async Task PollAsync(PollCall call, string label, Func<Deadline, Task<Sample>> read, TimeSpan? timeout)
    {
        Time.CheckStepTimeout(timeout, call.Api);
        var budget = timeout is { } own ? (own == TimeSpan.Zero ? Time.Unbounded : own) : assertionTimeout;
        var deadline = new Deadline(_operation(budget).Timeout ?? Time.Unbounded, TimeProvider.System);
        Sample? last = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = TimeProvider.System,
                    Token = signal,
                    Negated = call.Negated,
                    Evaluate = async () =>
                    {
                        // A dialog nothing answered fails this step, as it fails any other: one that opens under the wait, too.
                        _surface.FailOnDialog();
                        try
                        {
                            last = await read(deadline).ConfigureAwait(false);
                        }
                        catch (Exception cause) when (Passing(cause))
                        {
                            // What the read before it saw stays what the failure reports: this one saw nothing.
                            last = new Sample(null, last?.Observed ?? "nothing: the window was loading or closing");
                        }

                        // One that opened while the read ran is this step's too. Outside the catch: it is no read to wait through.
                        _surface.FailOnDialog();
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
    /// there yet while the app still runs. A read that hangs is the poll's own to judge.
    /// </summary>
    private bool Passing(Exception cause) =>
        cause is EngineException engine
        && (
            engine.Retryable
            || (engine.Code == EngineErrorCodes.InvalidState && _surface.AppRunning && !_surface.ShownCrashed)
        );

    private Task UrlAsync(PollCall call, TextMatch expected, bool? ignoreCase, TimeSpan? timeout)
    {
        string? wanted = null;
        // The URL parser drops leading and trailing control characters and spaces before it reads a URL.
        var text = expected.Text?.Trim([.. Enumerable.Range(0, 0x21).Select(code => (char)code)]);
        // An Electron target has no base URL, and the window's own moves with the wait: a relative string has nothing to resolve against.
        if (expected.Pattern is null)
        {
            // A `file:` URL with no slash after the scheme is the URL it parses to alone (`file:index.html` is `file:///index.html`), never a path
            // under the window's own; .NET's `Uri` refuses it.
            if (
                text is not null
                && System.Text.RegularExpressions.Regex.IsMatch(
                    text,
                    @"^file:(?![/\\])",
                    System.Text.RegularExpressions.RegexOptions.CultureInvariant
                        | System.Text.RegularExpressions.RegexOptions.IgnoreCase,
                    TimeSpan.FromSeconds(1)
                )
            )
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
                var url = _surface.ShownWindow().Page.Url();
                var matches = wanted is null
                    ? Urls.UrlMatches(url, expected.Pattern!, ignoreCase)
                    : Urls.UrlMatches(url, wanted, wanted, ignoreCase);
                return Task.FromResult(new Sample(matches, $"URL {url}"));
            },
            timeout
        );
    }

    /// <summary>Whether a text starts with a URL scheme: on Unix <c>Uri</c> reads <c>/page</c> as a file path, where upstream's <c>URL.canParse</c> refuses it.</summary>
    private static bool HasScheme(string text) =>
        System.Text.RegularExpressions.Regex.IsMatch(
            text,
            @"^[A-Za-z][A-Za-z0-9+.\-]*:",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1)
        );

    /// <summary>
    /// Resolves once <paramref name="window"/> is no longer the active one, checked every <see cref="s_activeCheck"/> until
    /// <paramref name="stop"/> is cancelled. Nothing tells the surface of the switch but its own reads, so it is sampled. Upstream's <c>whenInactive</c>.
    /// </summary>
    private Task WhenInactiveAsync(AppWindow window, CancellationToken stop) =>
        Task.Run(
            async () =>
            {
                while (_surface.IsActiveWindow(window))
                {
                    await Task.Delay(s_activeCheck, stop).ConfigureAwait(false);
                }
            },
            stop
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

    /// <summary>What names one poll: the call its timeout belongs to, and the heading of its failure.</summary>
    private sealed record PollCall(string Api, string Name, bool Negated);

    private sealed class Matchers(WindowConditions conditions, bool negated) : IElectronExpectation
    {
        public IElectronExpectation Not => new Matchers(conditions, !negated);

        public Task ToHaveUrlAsync(TextMatch expected, ElectronUrlExpectOptions? options = null) =>
            conditions.UrlAsync(Call("toHaveURL"), expected, options?.IgnoreCase, options?.Timeout);

        public Task ToHaveTitleAsync(TextMatch expected, ElectronExpectOptions? options = null) =>
            conditions.PollAsync(
                Call("toHaveTitle"),
                $"title {expected}",
                async deadline =>
                {
                    var window = conditions._surface.ShownWindow();
                    using var stopSampling = new CancellationTokenSource();
                    var switched = conditions.WhenInactiveAsync(window, stopSampling.Token);
                    string? title;
                    try
                    {
                        // A slow read of a window that is no longer the active one is not waited for: the next poll reads the one that is.
                        var read = conditions._surface.CurrentTitleAsync(
                            window,
                            conditions._operation(deadline.Remaining(DateTimeOffset.UtcNow))
                        );
                        title =
                            await Task.WhenAny(read, switched).ConfigureAwait(false) == read
                                ? await read.ConfigureAwait(false)
                                : null;
                    }
                    finally
                    {
                        await stopSampling.CancelAsync().ConfigureAwait(false);
                        _ = switched.ContinueWith(
                            static task => _ = task.Exception,
                            CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                    }

                    // Another window became the active one while this one answered: its title is not the one asked about.
                    if (title is not { } shown || !conditions._surface.IsActiveWindow(window))
                    {
                        return new Sample(null, "nothing: the active window changed");
                    }

                    return new Sample(
                        TextRules.MatchesText(shown, expected),
                        $"title {System.Text.Json.JsonSerializer.Serialize(shown)}"
                    );
                },
                options?.Timeout
            );

        public Task ToHaveClassAsync(Locator target, TextMatch expected, ElectronExpectOptions? options = null) =>
            conditions.PollAsync(
                Call("toHaveClass"),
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
                        read = await Time.WithTimeout(pending, deadline.Remaining(DateTimeOffset.UtcNow), () =>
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
                options?.Timeout
            );

        private PollCall Call(string api) => new(api, $"expect.{(negated ? "not." : "")}{api}", negated);
    }
}
