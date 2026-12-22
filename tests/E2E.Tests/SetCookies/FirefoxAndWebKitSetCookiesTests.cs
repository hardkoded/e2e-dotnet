// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.SetCookies;

/// <summary>
/// .NET-only: Firefox and WebKit cookies do not go through Playwright for .NET's public calls, which hold an expiry in a float and
/// take <c>Secure</c> from a cookie's URL (#4259). Upstream runs <c>set-cookies.test.ts</c> on Chromium only.
/// A test passes without running when its browser is not installed.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FirefoxAndWebKitSetCookiesTests
{
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Sets_and_reads_an_expiry_unrounded(BrowserName name)
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        await ContextSetCookiesTests.WithBrowserAsync(
            async (browser, origin) =>
            {
                // Odd, so no float holds it.
                var expires = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86_400 | 1;
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "domain",
                        Value = "1",
                        Domain = "127.0.0.1",
                        Expires = expires,
                    },
                    new BrowserCookie
                    {
                        Name = "url",
                        Value = "1",
                        Url = origin + "/",
                        Expires = expires,
                    },
                ]);

                var saved = await browser.CookiesAsync();
                Assert.Equal([expires, expires], saved.Select(cookie => cookie.Expires!.Value));
                Assert.Equal(saved, await browser.CookiesAsync(origin + "/"));
                await browser.ClearCookiesAsync();
                await browser.SetCookiesAsync(saved);
                Assert.Equal(saved, await browser.CookiesAsync());
            },
            name
        );
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Preserves_an_explicit_secure_flag_on_URL_form_cookies(BrowserName name)
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        await ContextSetCookiesTests.WithBrowserAsync(
            async (browser, origin) =>
            {
                await browser.SetCookiesAsync([
                    new BrowserCookie
                    {
                        Name = "secure-http",
                        Value = "1",
                        Url = "http://example.test/api/login",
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
                ]);

                var cookies = (await browser.CookiesAsync())
                    .Select(cookie => (cookie.Name, cookie.Domain!, cookie.Path!, cookie.Secure!.Value))
                    .OrderBy(cookie => cookie.Name, StringComparer.Ordinal);
                Assert.Equal(
                    [
                        ("inferred-https", "example.test", "/", true),
                        ("insecure-https", "example.test", "/", false),
                        ("secure-http", "example.test", "/api", true),
                    ],
                    cookies
                );
            },
            name
        );
    }

    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        var browser = name == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        return File.Exists(browser.ExecutablePath);
    }
}
