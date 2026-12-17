// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.Urls;

/// <summary>Upstream: packages/e2e/tests/unit/urls.test.ts, describe('redactUrlsInText').</summary>
public sealed class RedactUrlsInTextTests : IAsyncLifetime
{
    private static readonly LaunchApp App = new() { Url = "http://127.0.0.1:8080" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-urls-tests-").FullName;

    private readonly List<IAsyncDisposable> _contexts = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var context in _contexts)
        {
            try
            {
                await context.DisposeAsync();
            }
            catch (AggregateException)
            {
                // Closing is checked by the tests that look at it.
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    private async Task<Context> LaunchAsync(Func<string, Exception?> onNavigate, LaunchApp? app = null)
    {
        var context = await Launch.LaunchAsync(
            new CoreFakeEngine { OnNavigate = onNavigate },
            new LaunchOptions
            {
                App = app,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _contexts.Add(context);
        return context;
    }

    private static async Task<Exception?> NavigateAsync(Context context, string url)
    {
        try
        {
            await context.Screen.NavigateAsync(url);
            return null;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            return cause;
        }
    }

    [Fact]
    public void Strips_userinfo_query_strings_and_fragments_from_URLs_inside_error_text()
    {
        Assert.True(
            E2E.Internal.Urls.ContainsSensitiveUrl(
                "navigating to https://user:secret@app.test/cb?token=xyz#frag failed."
            )
        );
        Assert.Equal(
            "navigating to https://app.test/cb failed.",
            E2E.Internal.Urls.RedactUrlsInText("navigating to https://user:secret@app.test/cb?token=xyz#frag failed.")
        );
        Assert.Equal(
            "failed (myapp://callback), retry",
            E2E.Internal.Urls.RedactUrlsInText("failed (myapp://callback?code=123), retry")
        );
        // Apostrophes inside passwords and fragments must stay part of the sensitive component.
        Assert.True(E2E.Internal.Urls.ContainsSensitiveUrl("navigating to https://user:p'ass@app.test/ failed"));
        Assert.Equal(
            "navigating to https://app.test/ failed",
            E2E.Internal.Urls.RedactUrlsInText("navigating to https://user:p'ass@app.test/ failed")
        );
        Assert.Equal(
            "failed at https://app.test/cb",
            E2E.Internal.Urls.RedactUrlsInText("failed at https://app.test/cb#alpha'SECRET")
        );
        Assert.Equal(
            "failed at 'https://app.test/x' now",
            E2E.Internal.Urls.RedactUrlsInText("failed at 'https://user:p'ass@app.test/x?t=1' now")
        );
        // Comma-separated URLs, digit-prefixed scheme runs, nested redirect URLs, backticks, punctuation after apostrophes, file:, protocol-relative, and root-relative URLs.
        Assert.True(
            E2E.Internal.Urls.ContainsSensitiveUrl(
                "navigation failed https://clean.test/,https://user:secret@app.test/"
            )
        );
        Assert.Equal(
            "navigation failed https://clean.test/,https://app.test/",
            E2E.Internal.Urls.RedactUrlsInText("navigation failed https://clean.test/,https://user:secret@app.test/")
        );
        Assert.Equal(
            "hop 2.https://sso.test/cb",
            E2E.Internal.Urls.RedactUrlsInText("hop 2.https://sso.test/cb?code=SECRET")
        );
        Assert.Equal(
            "https://clean.test/,1https://x.test/",
            E2E.Internal.Urls.RedactUrlsInText("https://clean.test/,1https://user:hunter2@x.test/")
        );
        Assert.Equal(
            "net::ERR_ABORTED at https://idp.test/authorize",
            E2E.Internal.Urls.RedactUrlsInText(
                "net::ERR_ABORTED at https://idp.test/authorize?redirect_uri=https://app.test/cb&code=SECRET"
            )
        );
        Assert.Equal(
            "https://app.test/cb",
            E2E.Internal.Urls.RedactUrlsInText("https://app.test/cb#https://other.test/SECRET")
        );
        Assert.Equal(
            "failed at 'https://app.test/'",
            E2E.Internal.Urls.RedactUrlsInText("failed at 'https://user:pa'!SSword@app.test/'")
        );
        Assert.Equal(
            "failed at https://app.test/cb",
            E2E.Internal.Urls.RedactUrlsInText("failed at https://app.test/cb?token=abc`SECRET")
        );
        Assert.True(
            E2E.Internal.Urls.ContainsSensitiveUrl(
                "navigation failed file:///tmp/app/missing.html?token=SECRET#FRAGMENT"
            )
        );
        Assert.Equal(
            "navigation failed file:///tmp/app/missing.html",
            E2E.Internal.Urls.RedactUrlsInText("navigation failed file:///tmp/app/missing.html?token=SECRET#FRAGMENT")
        );
        // Schemeless/relative redirects and protocol-relative userinfo are detected so navigation errors fail closed without mangling regexes or XPath.
        foreach (
            var residual in new[]
            {
                "Location: callback?code=PRIVATE",
                "redirect to /cb?token=SECRET failed",
                "redirect to /?code=SECRET",
                "redirect to /#access_token=SECRET",
                "redirect to ../cb?token=SECRET",
                "redirect to .//cb?token=SECRET",
                "failed at //user:SECRET@sso.test/cb",
                "failed at //user:SECRET[@sso.test/cb?ids[]=1&token=PRIVATE",
            }
        )
        {
            Assert.True(E2E.Internal.Urls.ContainsSensitiveUrl(residual), residual);
        }

        // Ordinary prose and regex literals stay unrewritten by redactUrlsInText.
        Assert.Equal(
            "frame #3 detached; issue #12?",
            E2E.Internal.Urls.RedactUrlsInText("frame #3 detached; issue #12?")
        );
        Assert.False(E2E.Internal.Urls.ContainsSensitiveUrl("frame #3 detached; issue #12?"));
        Assert.Equal("expected /foo?/ to match", E2E.Internal.Urls.RedactUrlsInText("expected /foo?/ to match"));
        // Long non-matching URL paths and dotted host runs scan in linear time without backtracking.
        Assert.False(
            E2E.Internal.Urls.ContainsSensitiveUrl($"navigation failed at https://app.test/{new string('a', 64_000)}")
        );
        Assert.False(
            E2E.Internal.Urls.ContainsSensitiveUrl(
                $"navigation failed at https://{string.Concat(Enumerable.Repeat("a.", 32_000))}test/"
            )
        );
    }

    [Fact]
    public void Leaves_clean_URLs_and_at_prefixed_path_segments_untouched()
    {
        const string clean = "page.goto: net::ERR_ABORTED at https://app.test/users/@ada";
        Assert.False(E2E.Internal.Urls.ContainsSensitiveUrl(clean));
        Assert.Equal(clean, E2E.Internal.Urls.RedactUrlsInText(clean));
    }

    [Fact]
    public async Task Scrubs_driver_errors_carrying_redirected_credential_or_token_URLs_even_for_a_clean_relative_path()
    {
        var redirect = true;
        var context = await LaunchAsync(
            _ =>
                redirect
                    ? new InvalidOperationException(
                        "page.goto: net::ERR_CERT_AUTHORITY_INVALID at https://user:hunter2@sso.test/cb?token=secret123#frag"
                    )
                    : new InvalidOperationException("page.goto: net::ERR_ABORTED at http://127.0.0.1:8080/ok"),
            App
        );
        var redacted = await NavigateAsync(context, "/auth");
        Assert.Contains("ERR_CERT_AUTHORITY_INVALID", redacted!.Message, StringComparison.Ordinal);
        Assert.Contains("https://sso.test/cb", redacted.Message, StringComparison.Ordinal);
        Assert.DoesNotMatch("hunter2|secret123|frag", redacted.ToString());

        redirect = false;
        var clean = await NavigateAsync(context, "/ok");
        Assert.Contains("ERR_ABORTED", clean!.Message, StringComparison.Ordinal);

        // Relative/slash-free redirects (Location: callback?code=PRIVATE, .//cb?token=x, //user:SECRET@sso) fail closed to generic fallback.
        foreach (
            var driverMessage in new[]
            {
                "Location: callback?code=PRIVATE",
                "redirect to .//cb?token=PRIVATE",
                "failed at //user:SECRET[@sso.test/cb?ids[]=1&token=PRIVATE",
            }
        )
        {
            var relative = await LaunchAsync(_ => new InvalidOperationException(driverMessage), App);
            var error = await NavigateAsync(relative, "/auth");
            Assert.Equal("navigation to /auth failed", error!.Message);
            Assert.DoesNotMatch("PRIVATE|SECRET", error.Message);
        }

        // Replacement-string tokens like $& must not expand and reintroduce the raw query.
        var dollar = await LaunchAsync(_ => new InvalidOperationException("failed at /$&?token=SECRET"), App);
        var dollarError = await NavigateAsync(dollar, "/$&?token=SECRET");
        Assert.DoesNotContain("SECRET", dollarError!.Message, StringComparison.Ordinal);

        // Deeply nested AggregateException chains must still trigger redaction.
        var deep = await LaunchAsync(
            _ =>
            {
                Exception error = new InvalidOperationException("https://user:deepsecret@sso.test/cb");
                for (var i = 0; i < 8; i++)
                {
                    error = new AggregateException("wrapper", error);
                }

                return error;
            },
            App
        );
        var deepError = await NavigateAsync(deep, "/auth");
        Assert.Null(deepError!.InnerException);
        Assert.DoesNotContain("deepsecret", deepError.Message, StringComparison.Ordinal);

        // Spaced/quoted sensitive inputs with no app.url must fall back to the safe fixed message without leaking raw fragments.
        var noBase = await LaunchAsync(_ => null);
        foreach (
            var bad in new[]
            {
                "/cb?q=a b&token=SECRET",
                " /user:SECRET@sso.test/cb?code=xyz ",
                "/cb?a=\"x\"&token=SECRET",
            }
        )
        {
            var error = await NavigateAsync(noBase, bad);
            Assert.DoesNotMatch("SECRET|code=xyz", error?.Message ?? "");
        }
    }
}
