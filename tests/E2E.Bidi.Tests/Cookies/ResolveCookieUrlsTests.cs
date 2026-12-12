// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Cookies;

/// <summary>Ported from <c>describe('resolveCookieUrls')</c> in upstream's <c>packages/bidi/tests/unit/cookies.test.ts</c>.</summary>
public sealed class ResolveCookieUrlsTests
{
    private static string ResolveUrl(string url) => new Uri(new Uri("http://localhost:3000/"), url).AbsoluteUri;

    // A C# list has no holes: a null element is its sparse array's hole, which reads as undefined.
    [Fact]
    public void Refuses_a_hole_in_a_sparse_array_like_any_other_non_string()
    {
        string?[] sparse = [null, "http://localhost:3000/"];
        var error = Assert.Throws<TestException>(() => E2E.Bidi.Cookies.ResolveCookieUrls(sparse, ResolveUrl));
        Assert.Matches("takes a URL or an array of URLs, got undefined", error.Message);
    }

    [Fact]
    public void Resolves_each_URL_of_an_array()
    {
        Assert.Equal(
            ["http://localhost:3000/a", "http://localhost:3000/b"],
            E2E.Bidi.Cookies.ResolveCookieUrls(["/a", "http://localhost:3000/b"], ResolveUrl)
        );
    }
}
