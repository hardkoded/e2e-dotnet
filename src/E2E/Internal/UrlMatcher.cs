// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>
/// Prepared DOM <c>toHaveURL</c> matcher: the expected label failures print and each read's evaluation. Upstream's
/// <c>DomUrlMatcher</c> and <c>createUrlMatcher</c> (<c>dom/src/testing.ts</c>).
/// </summary>
internal sealed class UrlMatcher
{
    private readonly TextMatch _expected;
    private readonly string? _appBase;
    private readonly bool? _ignoreCase;

    private UrlMatcher(TextMatch expected, string? appBase, bool? ignoreCase, string label)
    {
        _expected = expected;
        _appBase = appBase;
        _ignoreCase = ignoreCase;
        Expected = label;
    }

    /// <summary>The expected URL as failures print it: resolved against the base URL, a regular expression as written, and whether it ignores case.</summary>
    public string Expected { get; }

    /// <summary>
    /// Validates a <c>toHaveURL</c> expectation before polling: a relative string resolves against <paramref name="appBase"/>, or fails with
    /// <c>APP_URL_REQUIRED</c> on a navigable target without one and <c>INVALID_ARGUMENT</c> on a target that has no base URL.
    /// </summary>
    public static UrlMatcher Create(string api, TextMatch expected, string? appBase, bool navigable, bool? ignoreCase)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var suffix = ignoreCase == true ? " (ignoring case)" : "";
        WhatwgUrl? resolved = expected.Pattern is null ? WhatwgUrl.Parse(expected.Text!, appBase) : null;
        if (resolved is null && expected.Pattern is null && appBase is null)
        {
            if (navigable)
            {
                throw new ConfigurationException(
                    "APP_URL_REQUIRED",
                    $"{api} needs an app URL to resolve {E2E.LocatorExpect.Quote(expected.Text!)}"
                );
            }

            throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} takes an absolute URL or a RegExp, not {E2E.LocatorExpect.Quote(expected.Text!)}"
            );
        }

        var shown =
            resolved is not null ? resolved.Href
            : expected.Pattern is null ? expected.Text
            : expected.ToString();
        return new UrlMatcher(expected, appBase, ignoreCase, "URL " + shown + suffix);
    }

    /// <summary>Evaluates one URL read: whether it matches and what was seen, as <c>URL &lt;observed&gt;</c>.</summary>
    public (bool Matches, string Observed) Evaluate(string url) =>
        (
            _expected.Pattern is null
                ? Urls.UrlMatches(url, _expected.Text!, _appBase, _ignoreCase)
                : Urls.UrlMatches(url, _expected.Pattern, _ignoreCase),
            "URL " + url
        );
}
