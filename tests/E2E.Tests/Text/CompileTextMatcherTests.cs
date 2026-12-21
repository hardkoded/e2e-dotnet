// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Tests.Text;

/// <summary>
/// Upstream's <c>compileTextMatcher</c> tests (<c>text.test.ts</c>), adapted to a <see cref="Regex"/> the caller
/// constructs: a .NET <see cref="Regex"/> has no global or sticky flag and no <c>lastIndex</c>, so upstream's
/// <c>it.each(['g', 'y'])</c> is a <c>Partial_</c> test that no candidate's match carries into the next, and an invalid
/// source fails at construction instead of when a candidate is tested (the second test).
/// </summary>
public sealed class CompileTextMatcherTests
{
    [Fact]
    public void Partial_Starts_each_candidate_at_the_beginning()
    {
        var matches = TextRules.CompileTextMatcher(TextMatch.FromRegex(new Regex(@"\ABuy now\z")));
        string[] candidates = [" Buy now ", "Buy\u00a0now", "Buy  now", "Buy later", "Buy now"];
        bool[] expected = [true, true, true, false, true];
        Assert.Equal(expected, candidates.Select(matches));
        // A second pass over the same candidates gives the same answers: no match state leaks between candidates.
        Assert.Equal(expected, candidates.Select(matches));
    }

    [Fact]
    public void An_invalid_expression_is_rejected_when_the_regex_is_constructed()
    {
        Assert.Throws<RegexParseException>(() => new Regex("("));
    }
}
