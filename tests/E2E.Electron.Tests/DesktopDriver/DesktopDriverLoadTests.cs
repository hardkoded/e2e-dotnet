// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Electron.Tests.DesktopDriver;

/// <summary>
/// Ported, as far as it has a .NET counterpart, from upstream's <c>desktop-driver-load.test.ts</c>. Upstream's loader picks a
/// native addon build from a checkout or a platform package and passes over one built before a call was added; the port's driver
/// is managed code in the referenced <c>E2E.Desktop</c> assembly, so there is no addon file for those checks to lay out. What
/// carries over is the contract: one driver for the machine, loaded once, and a refusal off macOS.
/// </summary>
public sealed class DesktopDriverLoadTests
{
    [Fact]
    public void Partial_Loads_one_driver_for_the_machine_on_macOS_and_refuses_off_it()
    {
        if (OperatingSystem.IsMacOS())
        {
            var first = global::E2E.Electron.DesktopDriverCalls.Load("electron.menu");
            var second = global::E2E.Electron.DesktopDriverCalls.Load("electron.menu");
            Assert.IsType<MacOsDriver>(first);
            Assert.Same(first, second);
            return;
        }

        var refused = Assert.Throws<EngineException>(() =>
            global::E2E.Electron.DesktopDriverCalls.Load("electron.menu")
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("runs on macOS only", refused.Message, StringComparison.Ordinal);
        Assert.Contains("no build for", refused.Message, StringComparison.Ordinal);
    }
}
