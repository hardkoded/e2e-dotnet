// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.Text;

/// <summary>
/// Not ported from text.test.ts: the <c>toTextPattern</c> tests and the <c>normalizeRegexpFlags</c> test (the port
/// takes a <c>Regex</c> or a string by type and has no serialized pattern), and the <c>bound</c> test
/// (<c>TextRules.Truncate</c> cuts without an ellipsis and is not surrogate safe, so the behavior differs). The
/// global/sticky regexp reset is covered in .NET form by <c>CompileTextMatcherTests</c>: a .NET <c>Regex</c>
/// carries no such state.
/// </summary>
public sealed class NormalizeTextTests
{
    [Fact]
    public void Trims_and_collapses_unicode_whitespace_runs_to_one_ASCII_space()
    {
        Assert.Equal("a b c", TextRules.Normalize("  a \t\n b c "));
        Assert.Equal("x", TextRules.Normalize(" x "));

        // Already single ASCII spaces: trimming alone is the whole normalization, so the input is not rebuilt.
        var alreadyNormal = "Buy now";
        Assert.Same(alreadyNormal, TextRules.Normalize(alreadyNormal));
        Assert.Equal("Buy now", TextRules.Normalize(" Buy now "));
        Assert.Equal("", TextRules.Normalize(" "));
        Assert.Equal("", TextRules.Normalize("   "));
    }
}
