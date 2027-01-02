// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Selector;

namespace E2E.MobileExperimental.Tests.Selector;

/// <summary>.NET-only: a selector's pattern is JavaScript's, which .NET reads differently. No upstream <c>it</c> covers it.</summary>
public sealed class JavaScriptPatternTests
{
    [Theory]
    [InlineData("label~=/Total$/", "Total\n", false)]
    [InlineData("label~=/Total$/m", "Total\nPaid", true)]
    [InlineData(@"label~=/^\d+$/", "١٢", false)]
    [InlineData(@"label~=/^[\w-]+$/", "żółw", false)]
    [InlineData("label~=/a.b/", "a\rb", false)]
    [InlineData("label~=/a.b/s", "a\rb", true)]
    [InlineData(@"label~=/^\$[.$]$/", "$.", true)]
    [InlineData(@"label~=/\bcaf\b/", "café", true)]
    [InlineData(@"label~=/caf\B/", "café", false)]
    [InlineData(@"label~=/^[\D]$/", "١", true)]
    [InlineData(@"label~=/^[\W\d]+$/", "é1", true)]
    [InlineData(@"label~=/^[^\Wk]+$/", "a_", true)]
    [InlineData(@"label~=/^[^\Wk]+$/", "é", false)]
    [InlineData(@"label~=/\W/i", "k", false)]
    [InlineData(@"label~=/[\Wx]/i", "K", false)]
    [InlineData(@"label~=/\w/iu", "\u212A", true)]
    [InlineData(@"label~=/^[\d-z]+$/", "1-z", true)]
    [InlineData(@"label~=/^[\d-z]+$/", "y", false)]
    [InlineData(@"label~=/a\sb/", "a\uFEFFb", true)]
    [InlineData(@"label~=/a\sb/", "a\u0085b", false)]
    [InlineData("label~=/a[]/", "a", false)]
    [InlineData(@"label~=/^[\w-+-9]+$/", ",", false)]
    [InlineData(@"label~=/^[\d-a-)]+$/", "1-a)", true)]
    [InlineData(@"label~=/^[\x41-\x43-]+$/", "AB-", true)]
    [InlineData(@"label~=/a\_\x\c/", "a_x\\c", true)]
    [InlineData("label~=/a[^]b/", "a\nb", true)]
    [InlineData(@"label~=/\Atotal\z/", "Atotalz", true)]
    // i folds as JavaScript does (#4872): the Kelvin sign is k only with u, and the long s is s only with u.
    [InlineData(@"label~=/^k$/i", "\u212A", false)]
    [InlineData(@"label~=/^K$/i", "\u212A", false)]
    [InlineData(@"label~=/^\u212A$/i", "k", false)]
    [InlineData(@"label~=/^\u212A$/iu", "k", true)]
    [InlineData(@"label~=/^[k]$/i", "\u212A", false)]
    [InlineData(@"label~=/^[a-z]$/i", "\u212A", false)]
    [InlineData(@"label~=/^s$/iu", "\u017F", true)]
    [InlineData(@"label~=/^\u017F$/iu", "s", true)]
    [InlineData(@"label~=/^\u017F$/i", "s", false)]
    [InlineData(@"label~=/^[a-z]$/iu", "\u017F", true)]
    [InlineData(@"label~=/^[a-z]$/iu", "\u212A", true)]
    [InlineData(@"label~=/^\u00B5$/i", "\u03BC", true)]
    [InlineData(@"label~=/^\u03A3$/i", "\u03C2", true)]
    // u reads code points (#4872): . takes one, and a brace escape and an astral range name one.
    [InlineData(@"label~=/^.$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^.$/", "\U0001F600", false)]
    [InlineData(@"label~=/^..$/u", "\U0001F600", false)]
    [InlineData(@"label~=/^\u{1F600}$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^\u{1F600}$/u", "\U0001F64F", false)]
    [InlineData(@"label~=/^[\u{1F600}-\u{1F64F}]$/u", "\U0001F64F", true)]
    [InlineData(@"label~=/^[\u{1F600}-\u{1F64F}]$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^[\u{1F600}-\u{1F64F}]$/u", "A", false)]
    [InlineData(@"label~=/^[\u{10000}-\u{10FFFF}]$/u", "\U0010FFFF", true)]
    [InlineData(@"label~=/^\u{10000}$/u", "\U00010000", true)]
    [InlineData(@"label~=/^[^a]$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^\u{10428}$/iu", "\U00010400", true)]
    [InlineData(@"label~=/^[\uD800-\uDFFF]$/u", "\U0001F600", false)]
    // Without u a decimal escape past the last group is a legacy octal escape, or the digit (#4872).
    [InlineData(@"label~=/^\2$/", "\u0002", true)]
    [InlineData(@"label~=/^\12$/", "\n", true)]
    [InlineData(@"label~=/^\18$/", "\u00018", true)]
    [InlineData(@"label~=/^\8$/", "8", true)]
    [InlineData(@"label~=/^[\8]$/", "8", true)]
    [InlineData(@"label~=/^(a)\1$/", "aa", true)]
    // Groups keep their prefix and JavaScript's numbers, and a reference to one that has not captured is empty.
    [InlineData(@"label~=/^(?:a)$/", "a", true)]
    [InlineData(@"label~=/(?=a)a/", "a", true)]
    [InlineData(@"label~=/(?<=a)b(?!c)/", "ab", true)]
    [InlineData(@"label~=/^(?<x>a)(b)\1\2$/", "abab", true)]
    [InlineData(@"label~=/^(?<x>a)\k<x>$/i", "aA", true)]
    [InlineData(@"label~=/^\k$/", "k", true)]
    [InlineData(@"label~=/^(a)\1$/i", "aA", true)]
    [InlineData(@"label~=/^(a)\1$/", "aA", false)]
    [InlineData(@"label~=/^\1(a)$/", "a", true)]
    [InlineData(@"label~=/^(?:(a)|b)\1$/", "b", true)]
    [InlineData(@"label~=/^\141$/i", "A", true)]
    // Only a whole {n}, {n,} or {n,m} is a quantifier.
    [InlineData(@"label~=/^{1x}$/", "{1x}", true)]
    [InlineData(@"label~=/^a{2,}$/", "aaa", true)]
    // A surrogate pair of escapes, a long brace escape and a property under u.
    [InlineData(@"label~=/^\uD83D\uDE00$/iu", "\U0001F600", true)]
    [InlineData(@"label~=/^\uD83D\uDE00+$/u", "\U0001F600\U0001F600", true)]
    [InlineData(@"label~=/^[\uD83D\uDE00-\uD83D\uDE02]$/u", "\U0001F601", true)]
    [InlineData(@"label~=/^\u{0000041}$/u", "A", true)]
    [InlineData(@"label~=/^\p{L}+$/u", "a\U00010400", true)]
    [InlineData(@"label~=/^\p{Letter}$/u", "1", false)]
    [InlineData(@"label~=/^[\p{gc=Lu}\d]+$/iu", "a1", true)]
    [InlineData(@"label~=/^\P{L}$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^[^\p{Lu}]$/iu", "a", false)]
    // A backreference under i compares as JavaScript folds case (#4958).
    [InlineData(@"label~=/^(k)\1$/i", "k\u212A", false)]
    [InlineData(@"label~=/^(k)\1$/iu", "k\u212A", true)]
    [InlineData(@"label~=/^(s)\1$/i", "s\u017F", false)]
    [InlineData(@"label~=/^(?<x>s)\k<x>$/iu", "s\u017F", true)]
    [InlineData(@"label~=/^(\u{10400})\1$/iu", "\U00010400\U00010428", true)]
    // Each repetition clears the captures inside it, and an optional one that matches empty is dropped (#4958).
    [InlineData(@"label~=/^(?:(a)|b)+\1$/", "ab", true)]
    [InlineData(@"label~=/^(?:(a)|b)+\1$/", "aba", false)]
    [InlineData(@"label~=/^(?:(a)|b){2}\1$/", "ab", true)]
    [InlineData(@"label~=/^(?:(a)|b)*?\1$/", "ab", true)]
    [InlineData(@"label~=/^(?:(a)|b*)*\1$/", "a", false)]
    [InlineData(@"label~=/^(?:(a)|b*)*\1$/", "aa", true)]
    [InlineData(@"label~=/^(?:(a)|b*){1,3}\1$/", "aa", true)]
    [InlineData(@"label~=/^(a\1){2}$/", "aa", true)]
    [InlineData(@"label~=/^(?:(?:(a)|b)+c)+\1$/", "acbc", true)]
    [InlineData(@"label~=/(?<=^\1(?:(a)|b){2})$/", "ba", true)]
    [InlineData(@"label~=/(?<=^\1(?:(a)|b){2})$/", "ab", false)]
    [InlineData(@"label~=/^x(a){0}\1$/", "x", true)]
    [InlineData(@"label~=/^x(?:(a)){0}\1$/", "x", true)]
    // A script and a binary property under u (#4958).
    [InlineData(@"label~=/^\p{Script=Greek}+$/u", "αβ", true)]
    [InlineData(@"label~=/^\p{sc=Grek}$/u", "a", false)]
    [InlineData(@"label~=/^\p{Script=Arabic}$/u", "،", false)]
    [InlineData(@"label~=/^\p{Script_Extensions=Arab}$/u", "،", true)]
    [InlineData(@"label~=/^\p{Emoji}$/u", "\U0001F600", true)]
    [InlineData(@"label~=/^\P{Alpha}$/u", "1", true)]
    [InlineData(@"label~=/^[^\p{scx=Latin}\p{White_Space}]$/u", "a", false)]
    [InlineData(@"label~=/^\p{Lowercase}$/iu", "A", true)]
    public void Reads_a_pattern_as_JavaScript_does(string selector, string label, bool matches) =>
        Assert.Equal(matches, Found(selector, label).Any());

    [Fact]
    public void Fails_as_an_engine_error_when_a_pattern_takes_too_long()
    {
        var error = Assert.Throws<EngineException>(() => Found("label~=/(a+)+b/", new string('a', 64)));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains("took too long to match", error.Message);
    }

    private static IReadOnlyList<ProjectedNode> Found(string selector, string label) =>
        Subject.CompileSelector(selector, Platform.Ios)(
            Project([new("Button") { Label = label, Rect = new Rect(0, 0, 10, 10) }]).Index
        );
}
