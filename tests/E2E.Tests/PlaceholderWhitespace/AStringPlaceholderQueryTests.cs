// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.PlaceholderWhitespace;

/// <summary>
/// Upstream's <c>describe('a string placeholder query')</c> (<c>packages/web/tests/integration/placeholder-whitespace.test.ts</c>): a
/// string placeholder query compares after whitespace normalization, as core resolves it for every other engine: runs of whitespace are
/// one space and the ends are trimmed, on the attribute and on the query. Exact stays whole and case-sensitive, substring stays
/// case-insensitive, and a RegExp is passed through as before. The fixture is <c>/placeholders</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AStringPlaceholderQueryTests : IAsyncLifetime
{
    private TinySite? _site;
    private IEngineSession? _session;

    public async Task InitializeAsync()
    {
        _site = await TinySite.StartAsync(FixtureApp.Placeholders);
        _session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = _site.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );
        await _session.OpenAsync(_site.Url, CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        if (_session is not null)
        {
            await _session.DisposeAsync();
        }

        _site?.Dispose();
    }

    [Fact]
    public async Task Matches_exactly_after_normalizing_whitespace_on_both_sides()
    {
        Assert.Equal(["doubled"], await TestIdsAsync(Exact("Search products")));
        Assert.Equal(["doubled"], await TestIdsAsync(Exact("Search  products")));
        Assert.Equal(["lower"], await TestIdsAsync(Exact("search \t products")));
        Assert.Equal(["trailing"], await TestIdsAsync(Exact("Email")));
        Assert.Equal(["trailing"], await TestIdsAsync(Exact("  Email\t")));
        Assert.Equal(["broken"], await TestIdsAsync(Exact("Line one Line two")));
    }

    [Fact]
    public async Task Keeps_an_exact_match_whole_case_sensitive_and_literal()
    {
        Assert.Equal(["search"], await TestIdsAsync(Exact("Search")));
        Assert.Equal(["lower"], await TestIdsAsync(Exact("search products")));
        Assert.Empty(await TestIdsAsync(Exact("Search product")));
        Assert.Equal(["quoted"], await TestIdsAsync(Exact("Say \"hi\" >> now")));
        Assert.Equal(["special"], await TestIdsAsync(Exact("a/b (c) [d]*")));
        Assert.Empty(await TestIdsAsync(Exact("a/b (c) [d]")));
        Assert.Equal(["backslashes"], await TestIdsAsync(Exact("a\\\\\"b 'c\\\\' d\\\\`")));
        Assert.Equal(["one-backslash"], await TestIdsAsync(Exact("a\\\"b 'c\\' d\\`")));
        Assert.Equal(["adjacent-double"], await TestIdsAsync(Exact("Example: {\"name\":\"\"}")));
        Assert.Equal(["adjacent-single"], await TestIdsAsync(Exact("e.g. 5' 10''")));
        Assert.Equal(["empty", "spaces"], await TestIdsAsync(Exact("")));
        Assert.Equal(["empty", "spaces"], await TestIdsAsync(Exact("   ")));
        Assert.Equal(["doubled"], await TestIdsAsync(Exact("Search products")));
    }

    [Fact]
    public async Task Matches_a_case_insensitive_substring_after_normalizing_whitespace()
    {
        Assert.Equal(["doubled", "lower"], await TestIdsAsync(Substring("search products")));
        Assert.Equal(["doubled", "lower", "search"], await TestIdsAsync(Substring(" SEARCH ")));
        Assert.Equal(["broken"], await TestIdsAsync(Substring("one line")));
        Assert.Equal(["quoted"], await TestIdsAsync(Substring("\"hi\" >>")));
        Assert.Equal(["adjacent-double"], await TestIdsAsync(Substring("\"\"")));
        Assert.Equal(["adjacent-single"], await TestIdsAsync(Substring("10''")));
        Assert.Equal(["sharp-s"], await TestIdsAsync(Substring("straße")));
        Assert.Equal(["kelvin"], await TestIdsAsync(Substring("scale k")));
        Assert.Equal(["deseret"], await TestIdsAsync(Substring("𐐨")));
        Assert.Equal(["backslashes"], await TestIdsAsync(Substring("\\\\\"")));
    }

    // Partial: upstream's second RegExp carries the u flag, which a .NET Regex cannot, so it runs without it.
    [Fact]
    public async Task Still_matches_a_RegExp()
    {
        Assert.Equal(
            ["doubled", "lower"],
            await TestIdsAsync(Pattern(new Regex("products$", RegexOptions.IgnoreCase)))
        );
        Assert.Equal(["quoted"], await TestIdsAsync(Pattern(new Regex("\"hi\" >>"))));
    }

    private static LocatorExpression Exact(string value) =>
        new()
        {
            Kind = "placeholder",
            Value = value,
            Exact = true,
        };

    private static LocatorExpression Substring(string value) =>
        new()
        {
            Kind = "placeholder",
            Value = value,
            Exact = false,
        };

    private static LocatorExpression Pattern(Regex value) =>
        new()
        {
            Kind = "placeholder",
            Value = value,
            Exact = true,
        };

    private async Task<IReadOnlyList<string?>> TestIdsAsync(LocatorExpression expression) =>
        (await _session!.LocateAsync(expression, TimeSpan.FromSeconds(30), CancellationToken.None))
            .Select(node => node.TestId)
            .ToList();
}
