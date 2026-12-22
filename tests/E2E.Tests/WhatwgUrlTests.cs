// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests;

/// <summary>.NET-only: <c>WhatwgUrl</c> stands in for the <c>URL</c> upstream gets from Node, so no upstream <c>it</c> covers it.</summary>
[Collection(BrowserCollection.Name)]
public sealed class WhatwgUrlTests
{
    [Theory]
    [InlineData("https://example.123/")]
    [InlineData("http://[fe80::1%12]/")]
    public Task Denies_a_cookie_URL_that_Uri_reads_and_the_WHATWG_parser_refuses(string url) =>
        SetCookies.ContextSetCookiesTests.WithBrowserAsync(
            async (browser, _) =>
            {
                var write = await Assert.ThrowsAsync<TestException>(() =>
                    browser.SetCookiesAsync([
                        new E2E.Engine.BrowserCookie
                        {
                            Name = "a",
                            Value = "1",
                            Url = url,
                        },
                    ])
                );
                var read = await Assert.ThrowsAsync<TestException>(() => browser.CookiesAsync(url));
                Assert.Equal(["POLICY_DENIED", "POLICY_DENIED"], new[] { write.Code, read.Code });
            }
        );

    [Fact]
    public void Refuses_an_IPv6_host_with_a_zone_ID() => Assert.False(WhatwgUrl.CanParse("http://[fe80::1%12]/"));

    [Theory]
    [InlineData("http://[::ffff:127.0.0.1]/", "[::ffff:7f00:1]")]
    [InlineData("http://[2001:0DB8:0:0:1:0:0:1]/", "[2001:db8::1:0:0:1]")]
    [InlineData("http://[0:0:0:0:0:0:0:0]/", "[::]")]
    public void Writes_an_IPv6_host_as_the_URL_standard_does(string url, string hostname) =>
        Assert.Equal(hostname, WhatwgUrl.Parse(url)!.Hostname);

    [Fact]
    public Task Reads_back_a_cookie_of_an_IPv4_mapped_IPv6_URL() =>
        SetCookies.ContextSetCookiesTests.WithBrowserAsync(
            async (browser, _) =>
            {
                var url = "http://[::ffff:127.0.0.1]/";
                await browser.SetCookiesAsync([
                    new E2E.Engine.BrowserCookie
                    {
                        Name = "a",
                        Value = "1",
                        Url = url,
                    },
                ]);
                Assert.Single(await browser.CookiesAsync(url));
            }
        );

    [Fact]
    public Task Keeps_the_encoded_path_of_a_cookie_URL() =>
        SetCookies.ContextSetCookiesTests.WithBrowserAsync(
            async (browser, origin) =>
            {
                var url = origin + "/%61pi/login";
                await browser.SetCookiesAsync([
                    new E2E.Engine.BrowserCookie
                    {
                        Name = "a",
                        Value = "1",
                        Url = url,
                    },
                ]);
                Assert.Equal("/%61pi", Assert.Single(await browser.CookiesAsync(url)).Path);
            }
        );
}
