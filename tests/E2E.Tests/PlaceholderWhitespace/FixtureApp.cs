// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.PlaceholderWhitespace;

/// <summary>The <c>/placeholders</c> page of upstream's fixture app (<c>tests/helpers/fixture-app.ts</c>).</summary>
internal static class FixtureApp
{
    /// <summary>
    /// Placeholders whose whitespace differs from the text a person reads: a doubled space, a trailing space, a line break, and
    /// characters a selector or a RegExp treats specially. A query string matches them after whitespace normalization, as every other
    /// engine compares them.
    /// </summary>
    public static readonly string Placeholders = $$"""
        <!doctype html>
        <html>
        <head><title>Fixture Placeholders</title></head>
        <body>
        <h1>Placeholders</h1>
        <input data-testid="doubled" placeholder="Search  products">
        <input data-testid="lower" placeholder="search products">
        <input data-testid="search" placeholder="Search">
        <input data-testid="trailing" placeholder="Email ">
        <textarea data-testid="broken" placeholder="Line one
        Line two"></textarea>
        <input data-testid="quoted" placeholder="Say &quot;hi&quot; &gt;&gt; now">
        <input data-testid="special" placeholder="a/b (c) [d]*">
        <input data-testid="backslashes" placeholder="a\\&quot;b &#39;c\\&#39; d\\&#96;">
        <input data-testid="one-backslash" placeholder="a\&quot;b &#39;c\&#39; d\&#96;">
        <input data-testid="adjacent-double" placeholder="Example: {&quot;name&quot;:&quot;&quot;}">
        <input data-testid="adjacent-single" placeholder="e.g. 5&#39; 10&#39;&#39;">
        <input data-testid="sharp-s" placeholder="PLZ / STRAẞE">
        <input data-testid="kelvin" placeholder="Scale &#x212A;">
        <input data-testid="deseret" placeholder="&#x10400;">
        <input data-testid="empty" placeholder="">
        <input data-testid="spaces" placeholder="   ">
        <input data-testid="long-spaces-x" placeholder="{{new string(' ', 30_000)}}x">
        </body>
        </html>
        """;
}
