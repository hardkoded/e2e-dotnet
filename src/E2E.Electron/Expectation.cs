// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// <c>screen.waitForURL</c> of an Electron target: conditions of the screen's own window polled against a deadline. Each failure reports the last
/// read. Port of the <c>waitForURL</c> of upstream's <c>page-reads.ts</c> (<c>WindowConditions</c>).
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

    /// <summary>One read of a poll: whether the condition holds (null: nothing to read yet), and what was seen.</summary>
    private sealed record Sample(bool? Matches, string Observed);

    /// <summary>What names one poll: the call its failure belongs to.</summary>
    private sealed record PollCall(string Name, bool Negated);
}
