// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.BrowserCache;

/// <summary>Ported from <c>describe('browserCacheDirectory')</c> in upstream's <c>packages/dom/tests/unit/browser-cache.test.ts</c>.</summary>
public sealed class BrowserCacheDirectoryTests
{
    private static string Of(string configured) =>
        E2E.Engine.BrowserCache.BrowserCacheDirectory(
            new Dictionary<string, string?> { ["E2E_BROWSERS_PATH"] = configured }
        );

    [Fact]
    public void Takes_E2E_BROWSERS_PATH_resolved_before_the_default_for_the_system()
    {
        Assert.Equal(Path.GetFullPath("browsers"), Of("browsers"));
        Assert.Matches(@"e2e[\\/]browsers\z", Of(""));
    }
}
