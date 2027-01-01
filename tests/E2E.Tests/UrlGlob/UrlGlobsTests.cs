// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Tests.UrlGlob;

public sealed class UrlGlobsTests
{
    private const string Base = "http://localhost:3000/";

    /// <summary>Whether <paramref name="expected"/> matches <paramref name="url"/>, as waitForURL, route, unroute, and waitForResponse read it.</summary>
    private static bool Matches(object expected, string url, string @base = Base) =>
        Internal.UrlGlob.UrlPattern(expected, () => @base).Matches(url);

    private static string NoBase() => throw new TestException("APP_URL_REQUIRED", "no app url");

    private static string Href(string path) => WhatwgUrl.Parse(path, Base)!.Href;

    [Fact]
    public void Reads_a_string_as_a_glob_resolved_against_the_base_URL()
    {
        Assert.True(Matches("**/checkout", "http://localhost:3000/checkout"));
        Assert.True(Matches("**/checkout", "https://shop.test/checkout"));
        Assert.True(Matches("/orders/*", "http://localhost:3000/orders/42"));
        Assert.False(Matches("/orders/*", "http://other.test/orders/42"));
        Assert.True(Matches("a/*", "http://localhost:3000/a/b"));
        Assert.True(Matches("https://*.example.com/**", "https://shop.example.com/a"));
        Assert.False(Matches("https://*.example.com/**", "https://example.com/a"));
    }

    [Fact]
    public void Keeps_star_in_one_segment_lets_double_star_cross_slash_and_reads_a_b_as_either()
    {
        Assert.False(Matches("/orders/*", "http://localhost:3000/orders/42/items"));
        Assert.True(Matches("/orders/**", "http://localhost:3000/orders/42/items"));
        Assert.True(Matches("/a/**/b", "http://localhost:3000/a/b"));
        Assert.True(Matches("/a/**/b", "http://localhost:3000/a/x/y/b"));
        Assert.True(Matches("/{cart,checkout}", "http://localhost:3000/cart"));
        Assert.False(Matches("/{cart,checkout}", "http://localhost:3000/home"));
    }

    [Fact]
    public void Reads_question_mark_as_a_literal_the_start_of_a_query_which_a_later_dot_dot_stays_inside()
    {
        Assert.True(Matches("**/search?q=*", "http://localhost:3000/search?q=shoes"));
        Assert.False(Matches("**/search?q=*", "http://localhost:3000/searchXq=shoes"));
        Assert.False(Matches("**/search?q=?", "http://localhost:3000/search?q=a"));
        Assert.False(Matches("**/v?", "http://localhost:3000/v1"));
        Assert.True(Matches("/x*?q=1/../y", "http://localhost:3000/xyz?q=1/../y"));
        Assert.False(Matches("/x*?q=1/../y", "http://localhost:3000/y"));
    }

    [Fact]
    public void Normalizes_literal_suffixes_and_preserves_literal_host_characters()
    {
        Assert.True(Matches("http://*.example.com/x#t\tab ", "http://a.example.com/x#tab"));
        Assert.False(Matches("https://%2a.example.test?q=*", "https://shop.example.test/?q=1"));
        Assert.True(Matches("https://%2a.example.test?q=*", "https://*.example.test/?q=1"));
    }

    [Fact]
    public void Matches_complete_URL_alternatives_with_different_schemes_and_ports()
    {
        var glob = "{http://a.test:8080/x,https://b.test/y}";
        Assert.True(Matches(glob, "http://a.test:8080/x"));
        Assert.True(Matches(glob, "https://b.test/y"));
        Assert.False(Matches(glob, "http://a.test/x"));
    }

    [Fact]
    public void Resolves_the_literal_URL_before_a_query_or_fragment_glob()
    {
        Assert.True(Matches("..?page=*", "https://shop.test/orders/?page=2", "https://shop.test/orders/archive/"));
        Assert.True(Matches("/orders/%2e%2e#tab-*", "http://localhost:3000/#tab-2"));
        Assert.True(Matches("https://bücher.test:443?q=*", "https://xn--bcher-kva.test/?q=one"));
        Assert.False(Matches("https://shop.test:8443?q=*", "https://shop.test/?q=one"));
    }

    [Fact]
    public void Keeps_a_fragment_behind_its_hash_so_a_later_dot_dot_stays_in_the_fragment_and_the_host_keeps_its_case_rules()
    {
        Assert.True(Matches("/account#tab*/../orders", "http://localhost:3000/account#tab1/../orders"));
        Assert.False(Matches("/account#tab*/../orders", "http://localhost:3000/orders"));
        Assert.True(Matches("https://example.com#Tab*", "https://example.com/#Tab1"));
        Assert.False(Matches("https://example.com#Tab*", "https://example.com/#tab1"));
    }

    [Fact]
    public void Globs_the_scheme_matching_it_and_the_host_in_any_case_and_keeps_the_path_in_its_case()
    {
        Assert.True(Matches("http{,s}://localhost:3000/a", "http://localhost:3000/a"));
        Assert.True(Matches("http{,s}://localhost:3000/a", "https://localhost:3000/a"));
        Assert.False(Matches("http{,s}://localhost:3000/a", "ftp://localhost:3000/a"));
        Assert.True(Matches("https://*.EXAMPLE.COM/**", "https://shop.example.com/a"));
        Assert.False(Matches("https://*.example.com/A*", "https://shop.example.com/abc"));
    }

    [Fact]
    public void Resolves_a_globbed_scheme_with_no_double_slash_against_the_base_as_Playwright_does()
    {
        Assert.True(Matches("http{,s}:/orders", "http://localhost:3000/orders"));
        Assert.True(Matches("http*:/orders", "https://localhost:3000/orders"));
        Assert.False(Matches("http{,s}:/orders", "http://orders/"));
        Assert.True(Matches("http{,s}:", "https://localhost:3000/"));
    }

    [Fact]
    public void Leaves_a_glob_that_starts_with_about_unresolved_and_reads_an_escaped_star_and_other_characters_as_themselves()
    {
        Assert.True(Matches("about:*", "about:blank"));
        Assert.True(Matches("/a\\*b", "http://localhost:3000/a*b"));
        Assert.False(Matches("/a\\*b", "http://localhost:3000/axb"));
        Assert.True(Matches("**/a.b", "http://localhost:3000/a.b"));
        Assert.False(Matches("**/a.b", "http://localhost:3000/aXb"));
    }

    [Fact]
    public void Matches_text_and_spaces_in_any_glob_the_way_the_browser_encodes_them()
    {
        Assert.True(Matches("/検索/*", "http://localhost:3000/%E6%A4%9C%E7%B4%A2/1"));
        Assert.True(Matches("/検索?q=*", "http://localhost:3000/%E6%A4%9C%E7%B4%A2?q=1"));
        Assert.True(Matches("**/検索?q=*", "http://localhost:3000/%E6%A4%9C%E7%B4%A2?q=1"));
        Assert.True(Matches("/search?q=café*", "http://localhost:3000/search?q=caf%C3%A9-1"));
        Assert.True(Matches("/files/my file*", "http://localhost:3000/files/my%20file.pdf"));
        Assert.True(Matches("**/files/my file*", "http://localhost:3000/files/my%20file.pdf"));
        Assert.True(Matches("**/files/my%20file*", "http://localhost:3000/files/my%20file.pdf"));
        Assert.True(Matches("**/😀*", "http://localhost:3000/%F0%9F%98%80x"));
    }

    [Fact]
    public void Encodes_an_apostrophe_in_a_special_URL_query_and_leaves_path_and_fragment_apostrophes_literal()
    {
        var path = "/a'b?next=/c'd#e'f";
        Assert.Equal($"{Base}a'b?next=/c%27d#e'f", Href(path));
        Assert.True(Matches("/a'b?next=/c'd*#e'f", Href(path)));
        Assert.True(Matches("/a'b?next=/c%27d*#e'f", Href(path)));
        Assert.True(Matches("custom://x.test/a?x='*", "custom://x.test/a?x='1"));
        Assert.False(Matches("custom://x.test/a?x='*", "custom://x.test/a?x=%271"));
        Assert.True(Matches("**/a?x='*", "https://x.test/a?x=%271"));
        Assert.False(Matches("**/a?x='*", "https://x.test/a?x=%25271"));
        foreach (var scheme in new[] { "http", "https", "ws", "wss", "ftp", "file" })
        {
            var url = WhatwgUrl.Parse($"{scheme}://x.test/a?x='1")!;
            Assert.Equal("?x=%271", url.Search);
            Assert.True(Matches("**/a?x='*", url.Href), scheme);
        }

        Assert.True(Matches("/{a?x='*,b'c}", $"{Base}b'c"));
        Assert.False(Matches("/{a?x='*,b'c}", $"{Base}b%27c"));
    }

    [Fact]
    public void Encodes_a_backtick_in_a_path_or_fragment_while_keeping_query_backticks_and_escapes_literal()
    {
        var url = Href("/a`*?x=`1#b`2");
        Assert.Equal($"{Base}a%60*?x=`1#b%602", url);
        Assert.True(Matches("/a`\\*\\?x=`*#b`*", url));
        Assert.True(Matches("/a%60\\*?x=`*#b%60*", url));
        Assert.False(Matches("/a`\\*?x=`*#b`*", Href("/a`other?x=`1#b`2")));
        Assert.False(Matches("/a`\\*?x=%60*#b`*", url));
        Assert.True(Matches("**/a`*", "https://x.test/a%601"));
        Assert.True(Matches("about:`*", "about:`a"));
        Assert.False(Matches("about:`*", "about:%60a"));
    }

    [Theory]
    [InlineData("/p?x=\"*", "/p?x=\"1", "p?x=%221")]
    [InlineData("/a\"*", "/a\"1", "a%221")]
    [InlineData("/a<*", "/a<1", "a%3C1")]
    [InlineData("/p#a>*", "/p#a>1", "p#a%3E1")]
    public void Matches_a_glob_against_the_browser_serialization_of_a_path(string glob, string path, string encoded)
    {
        var url = Href(path);
        Assert.Equal(Base + encoded, url);
        Assert.True(Matches(glob, url));
    }

    [Fact]
    public void Matches_a_raw_path_caret_or_pipe_against_the_percent_encoded_URL_Chromium_reports()
    {
        Assert.True(Matches("/a^*", $"{Base}a%5E1"));
        Assert.True(Matches("**/a|b", $"{Base}a%7Cb"));
        Assert.True(Matches("**/a|b", $"{Base}a|b"));
        Assert.True(Matches("/a|b", $"{Base}a%7Cb"));
        Assert.True(Matches("/a|b", $"{Base}a|b"));
        Assert.False(Matches("/a?x=|", $"{Base}a?x=%7C"));
        Assert.False(Matches("/a%7Cb", $"{Base}a|b"));
    }

    [Fact]
    public void Matches_escaped_braces_against_their_path_encoding_and_keeps_query_braces_raw()
    {
        var url = Href("/a{b}1?x={2");
        Assert.Equal($"{Base}a%7Bb%7D1?x={{2", url);
        Assert.True(Matches("**/a\\{b\\}*", url));
        Assert.True(Matches("/a\\{b\\}*?x=\\{*", url));
        Assert.False(Matches("**/a?x=\\{*", $"{Base}a?x=%7B1"));
    }

    [Fact]
    public void Matches_only_the_browser_spelling_in_each_brace_alternative()
    {
        var glob = "/{search?next=,authors}/O'Neil";
        Assert.True(Matches(glob, Base + "authors/O'Neil"));
        Assert.False(Matches(glob, Base + "authors/O%27Neil"));
        Assert.True(Matches(glob, Base + "search?next=/O%27Neil"));
        Assert.True(Matches("/{search?next=,authors}/O%27Neil", Base + "authors/O%27Neil"));
    }

    [Fact]
    public void Restores_each_glob_segment_to_its_own_place_when_the_glob_or_the_base_holds_text_like_a_placeholder()
    {
        Assert.True(Matches("/$_2_$/x*", "http://localhost:3000/$_2_$/xyz"));
        Assert.False(Matches("/$_2_$/x*", "http://localhost:3000/xyz/$_2_$"));
        Assert.True(Matches("x*", "http://localhost:3000/$_0_$/xyz", "http://localhost:3000/$_0_$/"));
    }

    [Theory]
    [InlineData("http://demo^qa@x.test/path*", "http://demo%5Eqa@x.test/path1")]
    [InlineData(" \thttp:\n//\r/demo^qa@x.test/path*", "http://demo%5Eqa@x.test/path1")]
    [InlineData("http://bü'cher.test/path*", "http://xn--b'cher-3ya.test/path1")]
    public void Normalizes_the_literal_authority(string glob, string url)
    {
        Assert.True(Matches(glob, url));
    }

    [Fact]
    public void Keeps_host_text_that_normalizes_to_a_marker_lookalike()
    {
        Assert.True(Matches("http://%24_3_1_%24.test/a^b/x*", "http://$_3_1_$.test/a%5Eb/x1"));
        Assert.True(Matches("http://%24_1z.test/a^b/x*", "http://$_1z.test/a%5Eb/x1"));
    }

    [Theory]
    [InlineData("/x*/../'_1_$", "'_1_$")]
    [InlineData("/a'b/../'_1_1_$/*", "'_1_1_$/z")]
    public void Restores_only_the_surviving_segments(string glob, string path)
    {
        Assert.True(Matches(glob, Base + path));
    }

    [Fact]
    public void Matches_a_string_with_no_wildcard_exactly_resolved_against_the_base()
    {
        Assert.True(Matches("/search?q=shoes", "http://localhost:3000/search?q=shoes"));
        Assert.False(Matches("/search?q=s", "http://localhost:3000/search?q=shoes"));
        Assert.True(Matches("/api/flags", "http://localhost:3000/api/flags"));
        Assert.False(Matches("/api/flags", "http://x.test/api/flags"));
    }

    [Fact]
    public void Resolves_a_relative_string_whose_query_or_fragment_holds_a_URL_against_the_base()
    {
        Assert.True(
            Matches(
                "classes?next=http://127.0.0.1/orders",
                "http://localhost:3000/classes?next=http://127.0.0.1/orders"
            )
        );
        Assert.True(Matches("login#next=https://x.test/a", "http://localhost:3000/login#next=https://x.test/a"));
        Assert.True(Matches("x*?next=http://x.test/a", "http://localhost:3000/x1?next=http://x.test/a"));
        Assert.True(Matches("login{,2}#next=https://x.test/*", "http://localhost:3000/login2#next=https://x.test/a"));
        Assert.True(Matches("login?next=https://x.test/*", "http://localhost:3000/login?next=https://x.test/a"));
        Assert.False(
            Matches("classes?next=http://127.0.0.1/orders", "http://x.test/classes?next=http://127.0.0.1/orders")
        );
    }

    [Fact]
    public void Resolves_a_first_segment_that_is_not_a_real_scheme_and_a_scheme_with_no_double_slash_against_the_base()
    {
        foreach (var path in new[] { "a_b:/x", "1:/x", ":/x", "a_b:" })
        {
            Assert.True(Matches(path, $"http://localhost:3000/{path}"), path);
        }

        Assert.True(Matches("http:/x", "http://localhost:3000/x"));
        Assert.True(Matches("http:x", "http://localhost:3000/x"));
        Assert.False(Matches("http:/x", "http://x/"));
        Assert.True(
            Internal.UrlGlob.UrlPattern("https:a/b", () => "https://app.test/").Matches("https://app.test/a/b")
        );
        Assert.True(Internal.UrlGlob.UrlPattern("http:/x", NoBase).Matches("http://x/"));
        var thrown = Assert.Throws<TestException>(() => Internal.UrlGlob.UrlPattern("a_b:/x", NoBase));
        Assert.Equal("APP_URL_REQUIRED", thrown.Code);
    }

    [Fact]
    public void Holds_a_globbed_scheme_while_it_normalizes_the_host_and_the_path()
    {
        Assert.True(Matches("http{,s}://LOCALHOST:3000/a", "https://localhost:3000/a"));
        Assert.True(Matches("http{,s}://localhost:3000/a/../b", "https://localhost:3000/b"));
    }

    [Fact]
    public void Preserves_an_explicit_port_for_schemes_where_it_is_not_the_default()
    {
        foreach (var path in new[] { "/path", "?q=*" })
        {
            var glob = $"http{{,s}}://example.com:80{path}";
            var urlPath = path.Replace("*", "value", StringComparison.Ordinal);
            Assert.True(Matches(glob, $"http://example.com{urlPath}"));
            Assert.True(Matches(glob, $"https://example.com:80{urlPath}"));
            Assert.False(Matches(glob, $"https://example.com{urlPath}"));
        }
    }

    [Fact]
    public void Keeps_a_brace_alternative_when_a_dot_segment_would_split_the_group()
    {
        Assert.True(Matches("/{archive/..?page=*,current}", "http://localhost:3000/current"));
        Assert.True(Matches("/{archive/%2e%2e#page=*,current}", "http://localhost:3000/current"));
        Assert.True(Matches("/archive/..?page=*", "http://localhost:3000/?page=2"));
    }

    [Fact]
    public void Tests_a_RegExp_against_the_full_URL()
    {
        Assert.True(Matches(new Regex(@"\/orders\/\d+$"), "http://localhost:3000/orders/7"));
        Assert.True(Matches(new Regex(@"api\/\w+$"), "http://x.test/api/flags"));
        Assert.False(Matches(new Regex(@"api\/\w+$"), "http://x.test/api/a/b"));
    }

    [Fact]
    public void Reads_every_string_as_Playwright_does_an_escape_in_one_with_no_wildcard_and_the_empty_string_as_any_URL()
    {
        Assert.True(Matches("/a\\.b", "http://localhost:3000/a.b"));
        Assert.True(Matches("", "http://localhost:3000/orders/7"));
        Assert.True(Matches("", "about:blank"));
    }

    [Fact]
    public void Normalizes_an_exact_string_whole_query_included_as_the_browser_reports_the_URL()
    {
        Assert.True(Matches("/search?q=O'Neil", "http://localhost:3000/search?q=O%27Neil"));
        Assert.True(Matches("https://x.test/a b?q=O'Neil", "https://x.test/a%20b?q=O%27Neil"));
        Assert.False(Matches("/search?q=O'Neil", "http://localhost:3000/search?q=Other"));
        Assert.True(Matches("data:text/html,hello world", "data:text/html,hello world"));
    }

    [Fact]
    public void Reads_the_base_only_for_a_pattern_that_needs_one_so_a_target_with_no_app_URL_takes_the_rest()
    {
        foreach (
            var pattern in new object[]
            {
                "https://x.test/a",
                "https://*.x.test/**",
                "http{,s}://x.test/a",
                "http://localhost:3000**",
                "http{,s}:/a",
                "**/a",
                "about:blank",
                "",
                new Regex("a$"),
            }
        )
        {
            Internal.UrlGlob.UrlPattern(pattern, NoBase);
        }

        Assert.True(Internal.UrlGlob.UrlPattern("https://x.test/a", NoBase).Matches("https://x.test/a"));
        foreach (var pattern in new[] { "/a", "a/*", "x*?next=http://x.test/a" })
        {
            var thrown = Assert.Throws<TestException>(() => Internal.UrlGlob.UrlPattern(pattern, NoBase));
            Assert.Equal("APP_URL_REQUIRED", thrown.Code);
        }
    }

    [Fact]
    public void Labels_a_string_resolved_against_the_base_and_a_RegExp_as_written()
    {
        Assert.Equal("**/checkout", Internal.UrlGlob.UrlPattern("**/checkout", () => Base).Label);
        Assert.Equal("http://localhost:3000/orders", Internal.UrlGlob.UrlPattern("/orders", () => Base).Label);
        Assert.Equal("http://localhost:3000/orders/*", Internal.UrlGlob.UrlPattern("/orders/*", () => Base).Label);
        Assert.Equal("/orders/", Internal.UrlGlob.UrlPattern(new Regex("orders"), () => Base).Label);
    }

    [Fact]
    public void Refuses_a_nested_or_unbalanced_brace_before_anything_is_matched()
    {
        foreach (var glob in new[] { "**/{a,{b}}", "**/{a,{b}", "**/{a", "**/a}" })
        {
            var thrown = Assert.Throws<TestException>(() => Internal.UrlGlob.UrlPattern(glob, () => Base));
            Assert.Equal("INVALID_ARGUMENT", thrown.Code);
        }
    }

    [Fact]
    public void Refuses_a_bad_brace_in_the_glob_as_written_even_where_resolving_would_drop_its_segment_or_needs_a_base()
    {
        foreach (var glob in new[] { "/{bad/../orders", "/a}/../orders", "/{a,{b}/../orders" })
        {
            var thrown = Assert.Throws<TestException>(() => Internal.UrlGlob.UrlPattern(glob, () => Base));
            Assert.Equal("INVALID_ARGUMENT", thrown.Code);
        }

        var noBase = Assert.Throws<TestException>(() => Internal.UrlGlob.UrlPattern("/{bad", NoBase));
        Assert.Equal("INVALID_ARGUMENT", noBase.Code);
    }
}
