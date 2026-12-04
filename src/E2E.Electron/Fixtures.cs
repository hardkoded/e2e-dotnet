// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron;

/// <summary>
/// Which window <c>electron.window</c> finds: the first whose title (the document's or the OS window's) and URL match, a string exactly or
/// a regular expression. Upstream's <c>WindowMatcher</c> in <c>fixtures.ts</c>; upstream's <c>string | RegExp</c> is the port's
/// <see cref="TextMatch"/>, which converts implicitly from both.
/// </summary>
public sealed record WindowMatcher
{
    /// <summary>The title to match.</summary>
    public TextMatch? Title { get; init; }

    /// <summary>The URL to match.</summary>
    public TextMatch? Url { get; init; }
}
