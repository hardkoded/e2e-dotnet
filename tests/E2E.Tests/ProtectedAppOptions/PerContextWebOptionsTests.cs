// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ProtectedAppOptions;

/// <summary>Ported from <c>describe('per-context web options')</c> in upstream's <c>packages/web/tests/unit/protected-app-options.test.ts</c>.</summary>
public sealed class PerContextWebOptionsTests
{
    [Fact]
    public void Checks_overrides_against_the_shared_browser_settings_and_rejects_engine_only_keys()
    {
        var settings = new WebEngineOptions
        {
            Headers = new Dictionary<string, string> { ["Accept-Language"] = "en" },
            DeviceScaleFactor = 2,
        };
        Assert.Contains(
            "accept-language",
            Assert
                .Throws<TestException>(() =>
                    WebEngineAdapter.ContextSettings(settings, new WebLaunchOptions { Locale = "de-DE" })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "deviceScaleFactor",
            Assert
                .Throws<TestException>(() =>
                    WebEngineAdapter.ContextSettings(settings, new WebLaunchOptions { Viewport = null })
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "viewport",
            Assert
                .Throws<TestException>(() =>
                    WebEngineAdapter.ContextSettings(
                        settings,
                        new WebLaunchOptions { Viewport = new WebViewport(0, 800) }
                    )
                )
                .Message,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "timezoneId",
            Assert
                .Throws<TestException>(() =>
                    WebEngineAdapter.ContextSettings(settings, new WebLaunchOptions { TimezoneId = "unknown" })
                )
                .Message,
            StringComparison.Ordinal
        );
        var invalid = Assert.Throws<TestException>(() =>
            WebEngineAdapter.ContextSettings(settings, new WebLaunchOptions { Locale = "!!" })
        );
        Assert.Equal("INVALID_ARGUMENT", invalid.Code);
        Assert.Contains("web launch overrides", invalid.Message, StringComparison.Ordinal);

        // Engine settings cannot be changed on a single context.
        var engineOnly = Assert.Throws<TestException>(() =>
            WebEngineAdapter.ContextSettings(settings, new { Browser = "firefox" })
        );
        Assert.Equal("INVALID_ARGUMENT", engineOnly.Code);
        Assert.Contains("\"browser\"", engineOnly.Message, StringComparison.Ordinal);
    }
}
