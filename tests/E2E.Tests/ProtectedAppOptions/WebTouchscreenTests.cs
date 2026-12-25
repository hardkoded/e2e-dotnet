// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ProtectedAppOptions;

/// <summary>
/// Upstream's <c>describe('web({ touchscreen })')</c> of <c>packages/web/tests/unit/protected-app-options.test.ts</c>.
/// The non-boolean value case cannot be written against the port's <c>bool?</c> option, so it is not ported.
/// </summary>
public sealed class WebTouchscreenTests
{
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public void Refuses_touchscreen_true_on_firefox_and_webkit(BrowserName browser)
    {
        var error = Assert.Throws<EngineException>(() =>
            new WebEngineAdapter(new WebEngineOptions { BrowserName = browser, Touchscreen = true })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains("Use browser: 'chromium'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Accepts_touchscreen_true_on_chromium_and_any_browser_without_it()
    {
        _ = new WebEngineAdapter(new WebEngineOptions { Touchscreen = true });
        _ = new WebEngineAdapter(new WebEngineOptions { BrowserName = BrowserName.Chromium, Touchscreen = true });
        _ = new WebEngineAdapter(new WebEngineOptions { BrowserName = BrowserName.Firefox, Touchscreen = false });
        _ = new WebEngineAdapter(new WebEngineOptions { BrowserName = BrowserName.Webkit });
    }

    [Fact]
    public void Includes_touchscreen_in_ReplayProfile_only_when_enabled()
    {
        Assert.Null(new WebEngineAdapter().ReplayProfile());
        Assert.Null(new WebEngineAdapter(new WebEngineOptions { Touchscreen = false }).ReplayProfile());
        var profile = new WebEngineAdapter(new WebEngineOptions { Touchscreen = true }).ReplayProfile();
        Assert.NotNull(profile);
        Assert.Equal("chromium", (string?)profile["browser"]);
        Assert.True((bool?)profile["touchscreen"]);
    }
}
