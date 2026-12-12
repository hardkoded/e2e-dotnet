// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Cookies;

/// <summary>Ported from <c>describe('cookieMatchesUrl')</c> in upstream's <c>packages/bidi/tests/unit/cookies.test.ts</c>.</summary>
public sealed class CookieMatchesUrlTests
{
    [Fact]
    public void Sends_a_secure_cookie_to_https_and_to_a_loopback_host_only()
    {
        static CookieScope Secure(string domain) => new(domain, "/", true);
        Assert.True(E2E.Bidi.Cookies.CookieMatchesUrl(Secure("[::1]"), "http://[::1]:3000/"));
        Assert.True(E2E.Bidi.Cookies.CookieMatchesUrl(Secure("localhost"), "http://localhost:3000/"));
        Assert.True(E2E.Bidi.Cookies.CookieMatchesUrl(Secure("127.0.0.1"), "http://127.0.0.1:3000/"));
        Assert.False(E2E.Bidi.Cookies.CookieMatchesUrl(Secure("example.com"), "http://example.com/"));
        Assert.True(E2E.Bidi.Cookies.CookieMatchesUrl(Secure("example.com"), "https://example.com/"));
    }
}
