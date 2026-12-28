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
