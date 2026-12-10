// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop.Tests.SurfaceWindows;

/// <summary>
/// Ported from <c>describe('DesktopSurface on Windows')</c> in upstream's <c>packages/desktop/tests/unit/surface-windows.test.ts</c>. Not ported, because
/// <c>E2E.Desktop</c> has no Windows driver (Windows apps run on <c>E2E.WinApp</c>, a separate engine): "launches with the target's arguments alone, and only the
/// system's variables of the run's environment, in any case", "presses ControlOrMeta as Control, and refuses Alt+F4", "launches an appPath .exe by its path, and refuses a
/// bundleId that is not its name, or a .app bundle", and "checks no macOS permission in doctor" (hardkoded/e2e-dotnet#3266).
/// </summary>
public sealed class DesktopSurfaceOnWindowsTests : SurfaceTestBase
{
    private static readonly Dictionary<string, string?> WindowsEnv = new()
    {
        ["SystemRoot"] = "C:\\Windows",
        ["windir"] = "C:\\Windows",
        ["Path"] = "C:\\Windows\\system32",
        ["TEMP"] = "C:\\Temp",
        ["USERPROFILE"] = "C:\\Users\\ada",
        ["HOME"] = "C:\\Users\\ada",
        ["LC_ALL"] = "C",
        ["E2E_PROBE_SECRET"] = "hunter2",
    };

    private static LaunchOptions OnWindows(
        string? projectRoot = null,
        DesktopOptions? options = null,
        bool liveSession = false
    ) =>
        new()
        {
            Platform = "windows",
            Env = WindowsEnv,
            ProjectRoot = projectRoot,
            Options = options,
            LiveSession = liveSession,
        };

    [Fact]
    public async Task Refuses_desktop_attach_even_in_an_e2e_mcp_session_before_it_touches_anything()
    {
        var fake = NewFake();
        var thrown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Initialized(fake, OnWindows(options: new DesktopOptions { Attach = true }, liveSession: true))
        );
        Assert.Equal("INVALID_CONFIG", thrown.Code);
        Assert.Matches("attaches on macOS only; on Windows the session launches its own copy", thrown.Message);
        Assert.Empty(fake.Calls);
    }
}
