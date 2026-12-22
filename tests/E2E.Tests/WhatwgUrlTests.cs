// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests;

/// <summary>.NET-only: <c>WhatwgUrl</c> stands in for the <c>URL</c> upstream gets from Node, so no upstream <c>it</c> covers it.</summary>
[Collection(BrowserCollection.Name)]
public sealed class WhatwgUrlTests
{
    [Fact]
    public Task Denies_a_cookie_URL_that_Uri_reads_and_the_WHATWG_parser_refuses() =>
        SetCookies.ContextSetCookiesTests.WithBrowserAsync(
            async (browser, _) =>
            {
                var url = "https://example.123/";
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
}
