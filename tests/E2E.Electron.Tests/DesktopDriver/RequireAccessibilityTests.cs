// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.DesktopDriver;

/// <summary>Ported from <c>describe('requireAccessibility')</c> in upstream's <c>packages/electron/tests/unit/desktop-driver.test.ts</c>.</summary>
public sealed class RequireAccessibilityTests
{
    [Fact]
    public void Refuses_without_the_permission_since_macOS_drops_the_keys_the_driver_would_post()
    {
        var refused = Assert.Throws<EngineException>(() =>
            global::E2E.Electron.DesktopDriverCalls.RequireAccessibility(
                new FakeDesktopDriver { Accessibility = false },
                "electron.menu"
            )
        );
        Assert.Contains("Accessibility permission", refused.Message, StringComparison.Ordinal);
        global::E2E.Electron.DesktopDriverCalls.RequireAccessibility(new FakeDesktopDriver(), "electron.menu");
    }
}
