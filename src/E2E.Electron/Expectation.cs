// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// What <c>expect(electron)</c> asserts of the active window, each polled until the assertion timeout or <c>timeout</c>. Upstream's
/// <c>ElectronExpectation</c> (<c>fixtures.ts</c>); each matcher is recorded as an <c>expect.&lt;matcher&gt;</c> assertion step.
/// </summary>
public sealed class ElectronExpectation
{
    private readonly WindowConditions _conditions;
    private readonly bool _negated;

    internal ElectronExpectation(WindowConditions conditions, bool negated)
    {
        _conditions = conditions;
        _negated = negated;
    }

    /// <summary>The same matchers, negated.</summary>
    public ElectronExpectation Not => new(_conditions, !_negated);

    /// <summary>
    /// The window's URL: a string is an absolute URL, compared as one; a <see cref="Regex"/> is tested against it. Upstream's <c>toHaveURL</c>.
    /// </summary>
    public Task ToHaveUrlAsync(
        TextMatch expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _conditions.ToHaveUrlAsync(_negated, expected, ignoreCase, timeout, cancellationToken);

    /// <summary>The window's title, the document's or else the OS window's. Upstream's <c>toHaveTitle</c>.</summary>
    public Task ToHaveTitleAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _conditions.ToHaveTitleAsync(_negated, expected, timeout, cancellationToken);

    /// <summary>
    /// The <c>class</c> attribute of the one node <paramref name="target"/> matches: a string is the whole class list, a <see cref="Regex"/> is
    /// tested against it. Upstream's <c>toHaveClass</c>.
    /// </summary>
    public Task ToHaveClassAsync(
        Locator target,
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => _conditions.ToHaveClassAsync(_negated, target, expected, timeout, cancellationToken);
}

/// <summary>
/// <c>expect(electron)</c> and <c>electron.waitForURL</c>: conditions of the active window polled against the assertion timeout, as
/// <c>expect(browser)</c> polls a tab's on the web. Each failure reports the last read. Upstream's <c>WindowConditions</c> (<c>expectation.ts</c>).
/// </summary>
internal sealed partial class WindowConditions
{
    /// <summary>How often a read of one window checks that the window is still the active one. Upstream's <c>ACTIVE_CHECK_MS</c>.</summary>
    private static readonly TimeSpan s_activeCheck = TimeSpan.FromMilliseconds(50);

    private readonly Electron _electron;

    public WindowConditions(Electron electron) => _electron = electron;

    private ElectronSurface Surface => _electron.Surface;

    /// <summary>The matchers of <c>expect(electron)</c>. Upstream's <c>expectation</c>.</summary>
    public ElectronExpectation Expectation(bool negated = false) => new(this, negated);

    /// <summary><c>electron.waitForURL()</c>: the poll <c>expect(electron).toHaveURL</c> runs. Upstream's <c>waitForURL</c>.</summary>
    public Task WaitForUrlAsync(TextMatch expected, TimeSpan? timeout, CancellationToken cancellationToken) =>
        _electron.RunAsync(
            "waitForURL",
            expected?.ToString() ?? "",
            timeout,
            ElectronDefault.Assertion,
            cancellationToken,
            async operation =>
            {
                await UrlAsync(
                        new PollCall("electron.waitForURL", "electron.waitForURL", false),
                        expected!,
                        null,
                        operation
                    )
                    .ConfigureAwait(false);
                return true;
            },
            ownsTimeout: true
        );

    /// <summary><c>expect(electron).toHaveURL</c>.</summary>
    public Task ToHaveUrlAsync(
        bool negated,
        TextMatch expected,
        bool? ignoreCase,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    ) =>
        RunAsync(
            negated,
            "toHaveURL",
            (expected ?? throw new ArgumentNullException(nameof(expected))).ToString(),
            timeout,
            cancellationToken,
            (call, operation) => UrlAsync(call, expected, ignoreCase, operation)
        );

    /// <summary><c>expect(electron).toHaveTitle</c>.</summary>
    public Task ToHaveTitleAsync(
        bool negated,
        TextMatch expected,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        return RunAsync(negated, "toHaveTitle", expected.ToString(), timeout, cancellationToken, (call, operation) =>
            PollAsync(
                call,
                $"title {expected}",
                async (deadline, clock) =>
                {
                    var window = Surface.ShownWindow();
                    using var stop = new CancellationTokenSource();
                    var switched = WhenInactiveAsync(window, stop.Token);
                    string? title = null;
                    try
                    {
                        // A slow read of a window that is no longer the active one is not waited for: the next poll reads the one that is.
                        var read = Surface.CurrentTitleAsync(
                            window,
                            operation with
                            {
                                Timeout = Max(TimeSpan.FromMilliseconds(1), deadline.Remaining(clock.GetUtcNow())),
                            }
                        );
                        if (await Task.WhenAny(read, switched).ConfigureAwait(false) == read)
                        {
                            title = await read.ConfigureAwait(false);
                        }
                        else
                        {
                            _ = read.ContinueWith(
                                static task => _ = task.Exception,
                                CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted,
                                TaskScheduler.Default
                            );
                        }
                    }
                    finally
                    {
                        await stop.CancelAsync().ConfigureAwait(false);
                    }

                    // Another window became the active one while this one answered: its title is not the one asked about.
                    if (title is null || !Surface.IsActiveWindow(window))
                    {
                        return new Sample(null, "nothing: the active window changed");
                    }

                    return new Sample(
                        TextRules.Compare(title, expected, contains: false, normalize: true, ignoreCase: null),
                        $"title {Quote(title)}"
                    );
                },
                operation
            )
        );
    }

    /// <summary><c>expect(electron).toHaveClass</c>.</summary>
    public Task ToHaveClassAsync(
        bool negated,
        Locator target,
        TextMatch expected,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(expected);
        return RunAsync(negated, "toHaveClass", expected.ToString(), timeout, cancellationToken, (call, operation) =>
            PollAsync(
                call,
                $"class {expected}",
                async (deadline, clock) =>
                {
                    string? value;
                    try
                    {
                        // A locator read takes the action timeout; the poll's deadline is the tighter bound.
                        value = await Time.WithTimeout(
                                ReadClassAsync(target, operation.Signal),
                                Max(TimeSpan.FromMilliseconds(1), deadline.Remaining(clock.GetUtcNow())),
                                () =>
                                    new EngineException(
                                        EngineErrorCodes.OperationTimeout,
                                        "class read timed out",
                                        retryable: false
                                    )
                            )
                            .ConfigureAwait(false);
                    }
                    catch (TestException missing) when (missing.Code == "LOCATOR_NOT_FOUND")
                    {
                        return new Sample(null, "no node");
                    }

                    if (value is null)
                    {
                        // An absent attribute is no class list at all, which '' does not match, as on the web.
                        return new Sample(false, "no class attribute");
                    }

                    var list = string.Join(
                        ' ',
                        value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    );
                    return new Sample(
                        TextRules.Compare(list, expected, contains: false, normalize: true, ignoreCase: null),
                        $"class {Quote(value)}"
                    );
                },
                operation
            )
        );
    }

    private Task RunAsync(
        bool negated,
        string matcher,
        string label,
        TimeSpan? timeout,
        CancellationToken cancellationToken,
        Func<PollCall, OperationContext, Task> body
    )
    {
        var api = $"expect.{(negated ? "not." : "")}{matcher}";
        Time.CheckStepTimeout(timeout, api);
        var context = _electron.Context;
        var call = new PollCall(api, api, negated);
        Task Run()
        {
            var inherited = context?.Operation() ?? OperationContext.Test;
            return body(
                call,
                _electron.Operation(inherited, timeout, ElectronDefault.Assertion, cancellationToken, true)
            );
        }

        return context is null ? Run() : context.RunOperationAsync(StepKind.Assertion, api, label, async () =>
            {
                await Run().ConfigureAwait(false);
                return true;
            });
    }

    /// <summary>Polls <paramref name="read"/> until it matches, or fails with the last read once the assertion timeout (or <c>timeout</c>) is over. Upstream's <c>poll</c>.</summary>
    private async Task PollAsync(
        PollCall call,
        string label,
        Func<Deadline, TimeProvider, Task<Sample>> read,
        OperationContext operation
    )
    {
        var clock = TimeProvider.System;
        var deadline = new Deadline(operation.Timeout ?? E2EDefaults.AssertionTimeout, clock);
        Sample? last = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = clock,
                    Token = operation.Signal,
                    Negated = call.Negated,
                    Evaluate = async () =>
                    {
                        // A dialog nothing answered fails this step, as it fails any other: one that opens under the wait, too.
                        Surface.FailOnDialog();
                        try
                        {
                            last = await read(deadline, clock).ConfigureAwait(false);
                        }
                        catch (Exception cause) when (Passing(cause))
                        {
                            // What the read before it saw stays what the failure reports: this one saw nothing.
                            last = new Sample(null, last?.Observed ?? "nothing: the window was loading or closing");
                        }

                        // One that opened while the read ran is this step's too. Outside the catch: it is no read to wait through.
                        Surface.FailOnDialog();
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
    private bool Passing(Exception cause) =>
        cause is EngineException engine
        && (
            engine.Retryable
            || (engine.Code == EngineErrorCodes.InvalidState && Surface.AppRunning && !Surface.ShownCrashed)
        );

    private Task UrlAsync(PollCall call, TextMatch expected, bool? ignoreCase, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(expected);
        // An Electron target has no base URL, and the window's own moves with the wait: a relative string has nothing to resolve against.
        string wanted;
        Func<string, bool> matches;
        if (expected.Pattern is { } regex)
        {
            var pattern = ignoreCase switch
            {
                true => new Regex(regex.ToString(), regex.Options | RegexOptions.IgnoreCase, regex.MatchTimeout),
                false => new Regex(regex.ToString(), regex.Options & ~RegexOptions.IgnoreCase, regex.MatchTimeout),
                null => regex,
            };
            wanted = expected.ToString();
            matches = pattern.IsMatch;
        }
        else
        {
            var text = expected.Text ?? "";
            if (!Uri.TryCreate(text, UriKind.Absolute, out var absolute))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{call.Name} takes an absolute URL or a RegExp, not {System.Text.Json.JsonSerializer.Serialize(text)}: an Electron app has no base URL to resolve it against"
                );
            }

            // Parsed once, on its own, and compared as the page serializes it.
            wanted = absolute.AbsoluteUri;
            var comparison = ignoreCase == true ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            matches = url => string.Equals(Normalize(url), wanted, comparison);
        }

        return PollAsync(
            call,
            $"URL {wanted}{(ignoreCase == true ? " (ignoring case)" : "")}",
            (_, _) =>
            {
                var url = Surface.ShownWindow().Page.Url();
                return Task.FromResult(new Sample(matches(url), $"URL {url}"));
            },
            operation
        );
    }

    /// <summary>
    /// Completes with <c>true</c> once <paramref name="window"/> is no longer the active one, checked every 50 ms until <paramref name="stop"/>
    /// is cancelled. Nothing tells the surface of the switch but its own reads, so it is sampled. Upstream's <c>whenInactive</c>.
    /// </summary>
    private async Task<bool> WhenInactiveAsync(AppWindow window, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await Task.Delay(s_activeCheck, stop).ConfigureAwait(false);
                if (!Surface.IsActiveWindow(window))
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Stopped: the read answered first.
            return false;
        }
    }

    /// <summary>
    /// The class attribute of one match, null while the attribute is absent, and a <c>LOCATOR_NOT_FOUND</c> failure while nothing matches. A read
    /// waits for its match until the action timeout, so the poll samples absence first: a node that never arrives stays an assertion failure.
    /// Upstream's <c>readClass</c>.
    /// </summary>
    private static async Task<string?> ReadClassAsync(Locator target, CancellationToken cancellationToken)
    {
        if (await target.CountAsync(cancellationToken: cancellationToken).ConfigureAwait(false) == 0)
        {
            throw new TestException("LOCATOR_NOT_FOUND", "no node");
        }

        return await target.GetAttributeAsync("class", cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static string Quote(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    private static string Normalize(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : url;

    /// <summary>One read of a poll: whether the condition holds (null: nothing to read yet), and what was seen. Upstream's <c>Sample</c>.</summary>
    private sealed record Sample(bool? Matches, string Observed);

    /// <summary>What names one poll: the call its timeout belongs to, and the heading of its failure. Upstream's <c>PollCall</c>.</summary>
    private sealed record PollCall(string Api, string Name, bool Negated);
}
