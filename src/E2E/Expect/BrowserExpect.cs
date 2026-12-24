// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Polling assertions for the <see cref="Browser"/>: its URL and its title. Like the
/// locator matchers, a passing one verifies the previous <c>agent.act</c>. A read is
/// bounded by the matcher's own deadline, so a page that stops answering ends the
/// assertion at its timeout.
/// </summary>
public sealed class BrowserExpect
{
    private readonly Browser _browser;
    private readonly bool _negated;

    internal BrowserExpect(Browser browser, bool negated)
    {
        _browser = browser;
        _negated = negated;
    }

    /// <summary>Inverts the matcher. A negated matcher passes on the first read that satisfies the negation.</summary>
    public BrowserExpect Not => new(_browser, !_negated);

    /// <summary>
    /// Waits for the URL to equal <paramref name="expected"/>, resolved against the base URL.
    /// Both sides are compared normalized (default port, trailing slash, dot segments, percent-encoding).
    /// <paramref name="ignoreCase"/> compares without case.
    /// </summary>
    public Task ToHaveURLAsync(
        string expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var target = Routes.Absolute(_browser.BaseUrl, expected).AbsoluteUri;
        var comparison = ignoreCase == true ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return UrlAsync(
            target,
            ignoreCase,
            timeout,
            current => string.Equals(Normalize(WithoutFragmentDirective(current)), target, comparison),
            cancellationToken
        );
    }

    /// <summary>
    /// Waits for the URL to match <paramref name="expected"/>, tested against the complete URL.
    /// <paramref name="ignoreCase"/> true adds <see cref="RegexOptions.IgnoreCase"/> to the pattern, and false removes it.
    /// </summary>
    public Task ToHaveURLAsync(
        Regex expected,
        bool? ignoreCase = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        var pattern = ignoreCase switch
        {
            true => new Regex(expected.ToString(), expected.Options | RegexOptions.IgnoreCase, expected.MatchTimeout),
            false => new Regex(expected.ToString(), expected.Options & ~RegexOptions.IgnoreCase, expected.MatchTimeout),
            null => expected,
        };
        return UrlAsync(
            TextMatch.FromRegex(expected).ToString(),
            ignoreCase,
            timeout,
            pattern.IsMatch,
            cancellationToken
        );
    }

    /// <summary>
    /// <c>context.waitForURL</c>: the poll <see cref="ToHaveURLAsync(string, bool?, TimeSpan?, CancellationToken)"/> runs, except that a string
    /// is a URL glob (<see cref="UrlGlob"/>), printed resolved against the base URL when the wait fails.
    /// </summary>
    internal Task WaitForUrlAsync(object expected, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var compiled = UrlGlob.UrlPattern(expected, _browser.BaseHref);
        return PollCoreAsync(
            "context.waitForURL",
            "URL " + compiled.Label,
            timeout,
            ReadUrlSampleAsync(compiled.Matches),
            cancellationToken
        );
    }

    /// <summary>Waits for the title to equal <paramref name="expected"/> after whitespace normalization, or to match it.</summary>
    public Task ToHaveTitleAsync(
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(expected);
        return PollAsync(
            "toHaveTitle",
            "title " + expected,
            timeout,
            async token =>
            {
                var title = await _browser.ReadTitleAsync(token).ConfigureAwait(false);
                return (
                    TextRules.Compare(title, expected, contains: false, normalize: true, ignoreCase: null),
                    "title " + LocatorExpect.Quote(title)
                );
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Waits for the <c>class</c> attribute of <paramref name="target"/> to match <paramref name="expected"/>: a string is the whole class
    /// list, whitespace-normalized, and a <see cref="Regex"/> is tested against it. An empty <c>class=""</c> is an empty class list; no
    /// <c>class</c> attribute is not. A node that is not there yet keeps the matcher polling, and a node that never arrives fails it as an
    /// assertion observing no node, where a read of the same locator would fail with <c>LOCATOR_NOT_FOUND</c>. Several matches fail at once with
    /// <c>LOCATOR_AMBIGUOUS</c>. Upstream's <c>expect(browser).toHaveClass</c>.
    /// </summary>
    public Task ToHaveClassAsync(
        Locator target,
        TextMatch expected,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(expected);

        // A locator of another attempt would read another page, and its match would verify this one.
        _browser.Context?.Root.OwnLocator(target, "toHaveClass");
        return PollAsync(
            "toHaveClass",
            "class " + expected,
            timeout,
            async token =>
            {
                string? value;
                try
                {
                    // A locator read takes the action timeout; the poll's deadline, which ends the token, is the tighter bound.
                    var read = await ReadClassAsync(target, token).ConfigureAwait(false);
                    if (!read.Found)
                    {
                        return (null, "no node");
                    }

                    value = read.Value;
                }
                catch (TestException ex) when (ex.Code == "LOCATOR_NOT_FOUND")
                {
                    return (null, "no node");
                }

                if (value is null)
                {
                    return (false, "no class attribute");
                }

                return (
                    TextRules.Compare(value, expected, contains: false, normalize: true, ignoreCase: null),
                    "class " + LocatorExpect.Quote(value)
                );
            },
            cancellationToken
        );
    }

    /// <summary>
    /// The class attribute of one match: not found while nothing matches, and a null value for a node with no <c>class</c> attribute. A
    /// read waits for its match until the action timeout, so the poll samples absence first: a node that never arrives stays an
    /// assertion failure.
    /// </summary>
    private static async Task<(bool Found, string? Value)> ReadClassAsync(Locator target, CancellationToken token)
    {
        if (await target.CountAsync(token).ConfigureAwait(false) == 0)
        {
            return (false, null);
        }

        return (true, await target.GetAttributeAsync("class", token).ConfigureAwait(false));
    }

    // The URL is compared as the browser serializes it, so the expected side goes through the same Uri form as the read one.
    private static string Normalize(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : url;

    // Upstream's withoutFragmentDirective (browser-screen.ts): a URL keeps a text fragment directive after its
    // `#`, and toHaveURL compares the URL without that directive, as the page's location.href and Playwright do.
    private static string WithoutFragmentDirective(string url)
    {
        var hash = url.IndexOf('#');
        if (hash < 0)
        {
            return url;
        }

        var directive = url.IndexOf(":~:", hash, StringComparison.Ordinal);
        if (directive < 0)
        {
            return url;
        }

        return url.Substring(0, directive == hash + 1 ? hash : directive);
    }

    private Task UrlAsync(
        string label,
        bool? ignoreCase,
        TimeSpan? timeout,
        Func<string, bool> matches,
        CancellationToken cancellationToken
    )
    {
        return PollAsync(
            "toHaveURL",
            "URL " + label + (ignoreCase == true ? " (ignoring case)" : ""),
            timeout,
            ReadUrlSampleAsync(matches),
            cancellationToken
        );
    }

    private Func<CancellationToken, Task<(bool? Holds, string Observed)>> ReadUrlSampleAsync(
        Func<string, bool> matches
    ) =>
        async token =>
        {
            var url = await _browser.ReadUrlAsync(token).ConfigureAwait(false);
            return (matches(url), "URL " + url);
        };

    /// <summary>
    /// Polls until a read sees the condition hold, or, negated, not hold, as
    /// the locator matchers do (see <see cref="Time.PollConditionAsync"/>). Each read is bounded by the time left.
    /// </summary>
    private Task PollAsync(
        string matcher,
        string describeExpected,
        TimeSpan? timeout,
        Func<CancellationToken, Task<(bool? Holds, string Observed)>> read,
        CancellationToken cancellationToken
    ) =>
        _browser.RunStepAsync(
            StepKind.Assertion,
            "expect." + (_negated ? "not." : "") + matcher,
            "page",
            () => PollCoreAsync(CallName(matcher), describeExpected, timeout, read, cancellationToken),
            verifies: true
        );

    private string CallName(string matcher) => "expect." + (_negated ? "not." : "") + matcher;

    // `call` names the poll to its timeout and heads its failure (`expect.not.toHaveURL`, `context.waitForURL`), as upstream's pollBrowser.
    private async Task PollCoreAsync(
        string call,
        string describeExpected,
        TimeSpan? timeout,
        Func<CancellationToken, Task<(bool? Holds, string Observed)>> read,
        CancellationToken cancellationToken
    )
    {
        var token = _browser.Token(cancellationToken);
        var clock = TimeProvider.System;
        var deadline = Time.StepDeadline(timeout, call, _browser.AssertionTimeout, _browser.BudgetDeadline, clock);
        string? observed = null;
        try
        {
            await Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = deadline,
                        Clock = clock,
                        Token = token,
                        Negated = _negated,
                        Evaluate = async () =>
                        {
                            var left = deadline.Remaining(clock.GetUtcNow());
                            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
                            bounded.CancelAfter(
                                left > Time.Unbounded ? Time.Unbounded
                                : left > Time.PollInterval ? left
                                : Time.PollInterval
                            );
                            try
                            {
                                var sample = await read(bounded.Token).ConfigureAwait(false);
                                observed = sample.Observed;
                                return sample.Holds;
                            }
                            catch (Exception ex)
                                when (bounded.IsCancellationRequested
                                    && !token.IsCancellationRequested
                                    && ex
                                        is OperationCanceledException
                                            or EngineException
                                            {
                                                Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout
                                            }
                                )
                            {
                                throw new EngineException(
                                    EngineErrorCodes.OperationTimeout,
                                    call + " read timed out",
                                    retryable: false,
                                    ex
                                );
                            }
                        },
                        OnTimeout = cause => Failure(call, describeExpected, observed!, cause),
                    }
                )
                .ConfigureAwait(false);
            _browser.NotifyVerified();
        }
        catch (TestException)
        {
            _browser.NotifyFailed();
            throw;
        }
        catch (OperationCanceledException ex) when (token.IsCancellationRequested)
        {
            throw new TestException(EngineErrorCodes.Cancelled, "operation cancelled", ex);
        }
    }

    private TestException Failure(string call, string describeExpected, string observed, Exception? cause = null)
    {
        var message =
            call + " failed\nexpected: " + (_negated ? "not " : "") + describeExpected + "\nobserved: " + observed;
        return ErrorRedaction.Failure("ASSERTION_FAILED", message, cause, _browser.Redact);
    }
}
