// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>What a run says of the tests it did not find (upstream's <c>collect/no-tests.ts</c>).</summary>
internal static class NoTests
{
    /// <summary>
    /// One warning per target that runs no test while another target does (upstream's <c>emptyTargetNotices</c>). A run with no test at
    /// all says nothing here.
    /// </summary>
    public static IReadOnlyList<string> EmptyTargetNotices(IReadOnlyList<(string Target, int Tests)> perTarget) =>
        perTarget.Any(entry => entry.Tests > 0)
            ?
            [
                .. perTarget
                    .Where(entry => entry.Tests == 0)
                    .Select(entry => $"target \"{entry.Target}\" has no matching tests"),
            ]
            : [];
}
