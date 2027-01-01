// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// Upstream's 'gives tests whose titles differ only in symbols unnamed screenshots of their own, and keeps the names that did not collide' in screenshot-assertions.test.ts: the tests whose dashed stems collide get an unnamed screenshot name with a digest of the whole title path, and the others keep their plain names.
/// </summary>
public sealed class UnnamedScreenshotTitleTests
{
    [Fact]
    public void Gives_tests_whose_titles_differ_only_in_symbols_unnamed_screenshots_of_their_own_and_keeps_the_names_that_did_not_collide()
    {
        static string Checkout() => string.Concat(Enumerable.Repeat("checkout ", 13));
        var stems = new List<string>
        {
            // 'theme C', 'theme C++', and the nested describe's 'theme'/'C' share the dashed stem 'theme-c'.
            ScreenshotContext.UnnamedScreenshotTitle(["theme C"], true),
            ScreenshotContext.UnnamedScreenshotTitle(["theme C++"], true),
            ScreenshotContext.UnnamedScreenshotTitle(["theme", "C"], true),
            // 'theme D' did not collide.
            ScreenshotContext.UnnamedScreenshotTitle(["theme D"], false),
            // The two long 'checkout' titles share a dashed stem, but the cut makes each keep a digest.
            ScreenshotContext.UnnamedScreenshotTitle([Checkout() + "C++"], true),
            ScreenshotContext.UnnamedScreenshotTitle([Checkout() + "C#"], true),
            // 'mode A', 'mode A+', and 'mode A#' share the dashed stem 'mode-a', but their scopes are disjoint, so none is shared.
            ScreenshotContext.UnnamedScreenshotTitle(["mode A"], false),
            ScreenshotContext.UnnamedScreenshotTitle(["mode A+"], false),
            ScreenshotContext.UnnamedScreenshotTitle(["mode A#"], false),
        };
        Assert.Equal(3, stems.Count(stem => Regex.IsMatch(stem, @"^theme-c-[0-9a-f]{8}$")));
        Assert.Contains(stems, stem => stem == "theme-d");
        Assert.Contains(stems, stem => stem == "mode-a");
        Assert.Equal(2, stems.Count(stem => Regex.IsMatch(stem, @"^checkout-.*-[0-9a-f]{8}$")));
    }
}
