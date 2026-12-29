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
