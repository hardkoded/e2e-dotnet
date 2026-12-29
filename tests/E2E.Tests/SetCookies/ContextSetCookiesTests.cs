// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.SetCookies;

/// <summary>Upstream's <c>describe('context.setCookies')</c> of <c>packages/web/tests/integration/set-cookies.test.ts</c>.</summary>
/// <remarks>
/// Not ported, because <see cref="BrowserCookie"/> refuses them at compile time: the refusal rows <c>a single cookie, not an array</c>,
/// <c>an array entry</c>, <c>a missing name</c> (<c>Name</c> is required), <c>a number value</c>, <c>a string expires</c>,
/// <c>a NaN expires</c> (<c>Expires</c> is a <c>long</c>), <c>a string httpOnly</c>, <c>an unknown key</c>,
/// <c>a misspelled key</c>, and <c>a hole</c> (a list has no holes; <c>a null entry</c> covers the absent cookie).
/// </remarks>
[Collection(BrowserCollection.Name)]
public sealed class ContextSetCookiesTests
{
    [Fact]
    public Task Sets_every_shape_the_Cookie_type_allows_as_written() =>
        WithBrowserAsync(
            async (browser, origin) =>
            {
                var tomorrow = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86_400;
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "session",
                        Value = "root",
                        Domain = "127.0.0.1",
                    },
                    new BrowserCookie
                    {
                        Name = "admin",
                        Value = "",
                        Domain = "127.0.0.1",
                        Path = "/admin",
                        HttpOnly = true,
                        Secure = false,
                        SameSite = "Strict",
                    },
                    new BrowserCookie
                    {
                        Name = "theme",
                        Value = "dark",
                        Url = origin + "/settings",
                        Expires = tomorrow,
                        SameSite = "Lax",
                    },
                    new BrowserCookie
                    {
                        Name = "lang",
                        Value = "en",
                        Url = "/",
                    },
                ]);

                var cookies = (await browser.CookiesAsync())
                    .Select(cookie =>
                        (cookie.Name, cookie.Value, cookie.Path, cookie.HttpOnly, cookie.SameSite, cookie.Expires)
                    )
                    .OrderBy(cookie => cookie.Name, StringComparer.Ordinal);
                Assert.Equal(
                    [
                        ("admin", "", "/admin", true, "Strict", (long?)null),
                        ("lang", "en", "/", false, "Lax", null),
                        ("session", "root", "/", false, "Lax", null),
                        ("theme", "dark", "/", false, "Lax", tomorrow),
                    ],
                    cookies
                );
            }
        );

    [Fact]
    public Task Scopes_a_URL_form_cookie_to_the_RFC_6265_default_path_of_its_URL() =>
        WithBrowserAsync(
            async (browser, origin) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "nested",
                        Value = "1",
                        Url = origin + "/api/login",
                    },
                    new BrowserCookie
                    {
                        Name = "trailing",
                        Value = "1",
                        Url = origin + "/api/",
                    },
                    new BrowserCookie
                    {
                        Name = "top",
                        Value = "1",
                        Url = origin + "/login",
                    },
                ]);

                var paths = (await browser.CookiesAsync()).ToDictionary(cookie => cookie.Name, cookie => cookie.Path);
                Assert.Equal(
                    new Dictionary<string, string?>
                    {
                        ["nested"] = "/api",
                        ["trailing"] = "/api",
                        ["top"] = "/",
                    },
                    paths
                );
            }
        );

    [Fact]
    public Task Takes_a_domain_with_a_leading_dot() =>
        WithBrowserAsync(
            async (browser, _) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "session",
                        Value = "root",
                        Domain = ".127.0.0.1",
                    },
                ]);
                Assert.Equal(
                    [("session", "127.0.0.1")],
                    (await browser.CookiesAsync()).Select(cookie => (cookie.Name, cookie.Domain!))
                );
            }
        );

    [Fact]
    public Task Preserves_an_explicit_secure_flag_on_URL_form_cookies() =>
        WithBrowserAsync(
            async (browser, origin) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "secure-http",
                        Value = "1",
                        Url = origin + "/",
                        Secure = true,
                    },
                    new BrowserCookie
                    {
                        Name = "insecure-https",
                        Value = "1",
                        Url = "https://example.test/",
                        Secure = false,
                    },
                    new BrowserCookie
                    {
                        Name = "inferred-https",
                        Value = "1",
                        Url = "https://example.test/",
                    },
                    new BrowserCookie
                    {
                        Name = "samesite-none-https",
                        Value = "1",
                        Url = "https://example.test/",
                        SameSite = "None",
                    },
                ]);

                var byName = (await browser.CookiesAsync()).ToDictionary(
                    cookie => cookie.Name,
                    cookie => cookie.Secure
                );
                Assert.True(byName["secure-http"]);
                Assert.False(byName["insecure-https"]);
                Assert.True(byName["inferred-https"]);
                Assert.True(byName["samesite-none-https"]);
            }
        );

    [Theory]
    [InlineData("an uppercase host", "EXAMPLE.test", "example.test")]
    [InlineData("a punycode host", "xn--bcher-kva.example", "xn--bcher-kva.example")]
    [InlineData("a unicode host", "bücher.example", "xn--bcher-kva.example")]
    [InlineData("an IPv6 host", "[::1]", "[::1]")]
    [InlineData("a host with a trailing dot", "example.test.", "example.test.")]
    public Task Takes_s_as_the_host_it_names(string name, string domain, string stored)
    {
        _ = name;
        return WithBrowserAsync(
            async (browser, _) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "session",
                        Value = "root",
                        Domain = domain,
                    },
                ]);
                Assert.Equal([stored], (await browser.CookiesAsync()).Select(cookie => cookie.Domain));
            }
        );
    }

    [Fact]
    public Task Takes_minus_1_as_a_session_cookie_and_the_end_of_the_year_9999_as_the_latest_expiry() =>
        WithBrowserAsync(
            async (browser, _) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "session",
                        Value = "root",
                        Domain = "127.0.0.1",
                        Expires = -1,
                    },
                    new BrowserCookie
                    {
                        Name = "theme",
                        Value = "dark",
                        Domain = "127.0.0.1",
                        Expires = 253_402_300_799,
                    },
                ]);

                var cookies = (await browser.CookiesAsync())
                    .Select(cookie => (cookie.Name, Persistent: cookie.Expires is not null))
                    .OrderBy(cookie => cookie.Name, StringComparer.Ordinal);
                Assert.Equal([("session", false), ("theme", true)], cookies);
            }
        );

    [Fact]
    public Task Takes_back_the_cookies_browser_cookies_returns() =>
        WithBrowserAsync(
            async (browser, _) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "session",
                        Value = "root",
                        Domain = "127.0.0.1",
                        HttpOnly = true,
                        SameSite = "Strict",
                    },
                    new BrowserCookie
                    {
                        Name = "theme",
                        Value = "dark",
                        Url = "/settings",
                        Expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86_400,
                    },
                ]);

                var saved = await browser.CookiesAsync();
                await browser.ClearCookiesAsync();
                await browser.SetCookiesAsync(saved);
                Assert.Equal(saved, await browser.CookiesAsync());
            }
        );

    [Theory]
    [InlineData("a null entry", "context.setCookies cookies[0] must be an object, got null")]
    [InlineData("no url and no domain", "cookies[0] needs a url, or a domain with an optional path")]
    [InlineData("url and domain", "cookies[0] takes url, or domain with an optional path, not both")]
    [InlineData("url and path", "cookies[0] takes url, or domain with an optional path, not both")]
    [InlineData(
        "an empty domain",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"\""
    )]
    [InlineData(
        "a domain with a scheme",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"https://127.0.0.1\""
    )]
    [InlineData(
        "a domain with a path",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"127.0.0.1/app\""
    )]
    [InlineData(
        "a domain with a port",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"127.0.0.1:4399\""
    )]
    [InlineData(
        "a domain with a space",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \" 127.0.0.1\""
    )]
    [InlineData(
        "a short IPv4 domain the parser fills in",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"1.2.3\""
    )]
    [InlineData(
        "a percent-encoded domain",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"%41.com\""
    )]
    [InlineData(
        "a domain with an empty label",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"a..example.com\""
    )]
    [InlineData(
        "a domain with two leading dots",
        "cookies[0] domain must be a host name like \"example.com\" or \".example.com\", got \"..example.com\""
    )]
    [InlineData(
        "an expires in milliseconds",
        "cookies[0] expires must be a Unix timestamp in seconds (not milliseconds), got 1767225600000"
    )]
    [InlineData(
        "a negative expires",
        "cookies[0] expires must be a Unix timestamp in seconds (not milliseconds), got -5"
    )]
    [InlineData(
        "an expires past the year 9999",
        "cookies[0] expires must be a Unix timestamp in seconds (not milliseconds), got 253402300800"
    )]
    [InlineData("a lowercase sameSite", "cookies[0] sameSite must be \"Strict\", \"Lax\", or \"None\", got \"strict\"")]
    [InlineData("sameSite None with secure false", "cookies[0] sameSite \"None\" requires secure: true")]
    [InlineData("sameSite None on http url without secure", "cookies[0] sameSite \"None\" requires secure: true")]
    [InlineData("sameSite None on domain cookie without secure", "cookies[0] sameSite \"None\" requires secure: true")]
    [InlineData("a bad second cookie", "context.setCookies cookies[1] sameSite")]
    public Task Partial_Refuses_s_with_INVALID_ARGUMENT_setting_nothing(string name, string message) =>
        WithBrowserAsync(
            async (browser, _) =>
            {
                var error = await Assert.ThrowsAsync<TestException>(() => browser.SetCookiesAsync(Refused(name)));
                Assert.Equal("INVALID_ARGUMENT", error.Code);
                Assert.Contains(message, error.Message, StringComparison.Ordinal);
                Assert.Empty(await browser.CookiesAsync());
            }
        );

    /// <summary>The cookies of one row of upstream's refusal table.</summary>
    private static BrowserCookie[] Refused(string name)
    {
        var good = new BrowserCookie
        {
            Name = "session",
            Value = "root",
            Domain = "127.0.0.1",
        };
        var byUrl = new BrowserCookie { Name = "session", Value = "root" };
        return name switch
        {
            "a null entry" => [null!],
            "no url and no domain" => [byUrl],
            "url and domain" => [good with { Url = "/" }],
            "url and path" => [byUrl with { Url = "/", Path = "/admin" }],
            "an empty domain" => [good with { Domain = "" }],
            "a domain with a scheme" => [good with { Domain = "https://127.0.0.1" }],
            "a domain with a path" => [good with { Domain = "127.0.0.1/app" }],
            "a domain with a port" => [good with { Domain = "127.0.0.1:4399" }],
            "a domain with a space" => [good with { Domain = " 127.0.0.1" }],
            "a short IPv4 domain the parser fills in" => [good with { Domain = "1.2.3" }],
            "a percent-encoded domain" => [good with { Domain = "%41.com" }],
            "a domain with an empty label" => [good with { Domain = "a..example.com" }],
            "a domain with two leading dots" => [good with { Domain = "..example.com" }],
            "an expires in milliseconds" => [good with { Expires = 1_767_225_600_000 }],
            "a negative expires" => [good with { Expires = -5 }],
            "an expires past the year 9999" => [good with { Expires = 253_402_300_800 }],
            "a lowercase sameSite" => [good with { SameSite = "strict" }],
            "sameSite None with secure false" =>
            [
                byUrl with
                {
                    Url = "https://example.test/",
                    SameSite = "None",
                    Secure = false,
                },
            ],
            "sameSite None on http url without secure" =>
            [
                byUrl with
                {
                    Url = "http://example.test/",
                    SameSite = "None",
                },
            ],
            "sameSite None on domain cookie without secure" => [good with { SameSite = "None" }],
            "a bad second cookie" => [good, good with { SameSite = "lax" }],
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    /// <summary>Opens an empty page on a local site, whose origin is the base URL.</summary>
    internal static async Task WithBrowserAsync(
        Func<Browser, string, Task> body,
        BrowserName name = BrowserName.Chromium
    )
    {
        using var site = await TinySite.StartAsync("<!doctype html><title>Cookies</title>");
        var projectRoot = Directory.CreateTempSubdirectory("e2e-set-cookies-").FullName;
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(
                        WebEngine.Create(new WebEngineOptions { BrowserName = name, Headless = true })
                    ),
                    HookApp = HookApps.At(site.Url),
                    BaseUrl = site.Url,
                    ProjectRoot = projectRoot,
                    TestTitle = "context.setCookies",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    TestTimeout = TimeSpan.FromSeconds(30),
                }
            );
            await WebEngineTests.RunAsync(session, async () =>
            {
                await session.Screen.NavigateAsync("/");
                await body(session.BrowserCore, new Uri(site.Url).GetLeftPart(UriPartial.Authority));
            });
        }
        finally
        {
            Directory.Delete(projectRoot, recursive: true);
        }
    }
}
