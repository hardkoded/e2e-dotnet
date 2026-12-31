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
            await context.DisposeAsync();
        }

        Directory.Delete(_dir, recursive: true);
    }

    private async Task<Context> LaunchAsync(Func<string, Exception?> onNavigate, LaunchApp? app = null)
    {
        var context = await Launch.LaunchAsync(
            new CoreFakeEngine { OnNavigate = onNavigate }.Engine,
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
        Assert.Equal(
            "navigating to https://app.test/cb failed.",
            E2E.Internal.Urls.RedactUrlsInText("navigating to https://user:secret@app.test/cb?token=xyz#frag failed.")
        );
        Assert.Equal(
            "failed (myapp://callback), retry",
            E2E.Internal.Urls.RedactUrlsInText("failed (myapp://callback?code=123), retry")
        );
        Assert.Equal(
            "failed at 'https://app.test/x' now",
            E2E.Internal.Urls.RedactUrlsInText("failed at 'https://user:p'ass@app.test/x?t=1' now")
        );
        Assert.Equal(
            "net::ERR_ABORTED at https://idp.test/authorize",
            E2E.Internal.Urls.RedactUrlsInText(
                "net::ERR_ABORTED at https://idp.test/authorize?redirect_uri=https://app.test/cb&code=SECRET"
            )
        );
        Assert.Equal(
            "navigation failed file:///tmp/app/missing.html",
            E2E.Internal.Urls.RedactUrlsInText("navigation failed file:///tmp/app/missing.html?token=SECRET#FRAGMENT")
        );
    }

    [Theory]
    [InlineData("navigation to https://host:bad/cb?token=private failed.", "navigation to <redacted-url> failed.")]
    [InlineData("redirect to /cb?token=PRIVATE failed", "redirect to /cb failed")]
    [InlineData("redirect to '/cb#PRIVATE', then ../next?PRIVATE.", "redirect to '/cb', then ../next.")]
    [InlineData("redirect to cb?user[token]=PRIVATE failed", "redirect to cb failed")]
    [InlineData("redirect to //user:PRIVATE@sso.test/cb failed", "redirect to //sso.test/cb failed")]
    [InlineData(
        "tried https://clean.test/,https://user:PRIVATE@sso.test/",
        "tried https://clean.test/,https://sso.test/"
    )]
    public void Strips_what_may_carry_a_credential_from_a_malformed_or_relative_URL_in(string text, string shown)
    {
        Assert.Equal(shown, E2E.Internal.Urls.RedactUrlsInText(text));
    }

    [Theory]
    [InlineData("page.goto: net::ERR_ABORTED at https://app.test/users/@ada")]
    [InlineData("cannot open http://localhost:99999/ or http://.")]
    [InlineData("No match for button#submit")]
    [InlineData("frame #3 detached; issue #12?")]
    [InlineData("expected /foo?/ to match")]
    public void Leaves_text_as_written(string text)
    {
        Assert.Equal(text, E2E.Internal.Urls.RedactUrlsInText(text));
    }

    [Fact]
    public async Task Scrubs_driver_errors_carrying_redirected_credential_or_token_URLs_even_for_a_clean_relative_path()
    {
        var failMode = "redirect";
        var context = await LaunchAsync(
            _ => new InvalidOperationException(
                failMode switch
                {
                    "redirect" =>
                        "page.goto: net::ERR_CERT_AUTHORITY_INVALID at https://user:hunter2@sso.test/cb?token=secret123#frag",
                    "relative" => "redirect to /cb?token=secret123 failed",
                    "malformed" => "redirect to https://host:bad/cb?token=secret123 failed",
                    _ => "page.goto: net::ERR_ABORTED at http://127.0.0.1:8080/ok",
                }
            ),
            App
        );
        var redacted = await NavigateAsync(context, "/auth");
        Assert.Contains("ERR_CERT_AUTHORITY_INVALID", redacted!.Message, StringComparison.Ordinal);
        Assert.Contains("https://sso.test/cb", redacted.Message, StringComparison.Ordinal);
        Assert.DoesNotMatch("hunter2|secret123|frag", redacted.ToString());

        failMode = "relative";
        var relative = await NavigateAsync(context, "/auth");
        Assert.Contains("redirect to /cb failed", relative!.Message, StringComparison.Ordinal);
        failMode = "malformed";
        var malformed = await NavigateAsync(context, "/auth");
        Assert.Contains("redirect to <redacted-url> failed", malformed!.Message, StringComparison.Ordinal);

        failMode = "clean";
        var clean = await NavigateAsync(context, "/ok");
        Assert.Contains("ERR_ABORTED", clean!.Message, StringComparison.Ordinal);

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
