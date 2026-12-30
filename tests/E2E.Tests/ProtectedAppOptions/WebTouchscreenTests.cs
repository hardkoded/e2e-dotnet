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
            WebEngine.Create(new WebEngineOptions { BrowserName = browser, Touchscreen = true })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Contains("Use browser: 'chromium'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Accepts_touchscreen_true_on_chromium_and_any_browser_without_it()
    {
        _ = WebEngine.Create(new WebEngineOptions { Touchscreen = true });
        _ = WebEngine.Create(new WebEngineOptions { BrowserName = BrowserName.Chromium, Touchscreen = true });
        _ = WebEngine.Create(new WebEngineOptions { BrowserName = BrowserName.Firefox, Touchscreen = false });
        _ = WebEngine.Create(new WebEngineOptions { BrowserName = BrowserName.Webkit });
    }

    [Fact]
    public void Includes_touchscreen_in_ReplayProfile_only_when_enabled()
    {
        Assert.Null(WebEngine.Create().ReplayProfile!(null));
        Assert.Null(WebEngine.Create(new WebEngineOptions { Touchscreen = false }).ReplayProfile!(null));
        var profile = WebEngine.Create(new WebEngineOptions { Touchscreen = true }).ReplayProfile!(null);
        Assert.NotNull(profile);
        Assert.Equal("chromium", (string?)profile["browser"]);
        Assert.True((bool?)profile["touchscreen"]);
    }
}
