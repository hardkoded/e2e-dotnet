// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.Cookies;

/// <summary>
/// Ported from <c>describe('sameSiteOf')</c> in upstream's <c>packages/bidi/tests/unit/cookies.test.ts</c>. Upstream's <c>{ sameSite }</c> and
/// <c>{}</c> are a string and null.
/// </summary>
public sealed class SameSiteOfTests
{
    [Fact]
    public void Names_what_the_cookie_set()
    {
        Assert.Equal("Strict", E2E.Bidi.Cookies.SameSiteOf("strict", BrowserName.Firefox));
        Assert.Equal("Lax", E2E.Bidi.Cookies.SameSiteOf("lax", BrowserName.Firefox));
        Assert.Equal("None", E2E.Bidi.Cookies.SameSiteOf("none", BrowserName.Chromium));
    }

    [Fact]
    public void Reads_a_cookie_set_with_no_SameSite_as_Lax_on_Chromium_which_treats_it_so()
    {
        Assert.Equal("Lax", E2E.Bidi.Cookies.SameSiteOf("default", BrowserName.Chromium));
    }

    [Fact]
    public void Leaves_SameSite_out_on_Firefox_which_would_refuse_None_on_a_cookie_that_is_not_secure()
    {
        Assert.Null(E2E.Bidi.Cookies.SameSiteOf("default", BrowserName.Firefox));
        Assert.Null(E2E.Bidi.Cookies.SameSiteOf(null, BrowserName.Firefox));
    }
}
