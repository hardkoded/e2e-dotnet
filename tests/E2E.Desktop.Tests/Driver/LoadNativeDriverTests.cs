// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.InteropServices;
using E2E.Desktop;

namespace E2E.Desktop.Tests.Driver;

/// <summary>Ported from <c>describe('loadNativeDriver')</c> in upstream's <c>packages/desktop/tests/unit/driver.test.ts</c>.</summary>
public sealed class LoadNativeDriverTests
{
    /// <summary>Every function of <see cref="IDesktopDriver"/>; the test fails when the interface gains or loses one. Upstream's <c>NATIVE_FUNCTIONS</c>.</summary>
    private static readonly string[] NativeFunctions =
    [
        "Status",
        "ScreenLocked",
        "ProcessStarted",
        "InDock",
        "ProcessesCarryingAsync",
        "ForgetProcess",
        "LaunchAsync",
        "RunningCopiesAsync",
        "ReopenAsync",
        "ListWindowsAsync",
        "SnapshotAsync",
        "StatusItemsAsync",
        "ActAsync",
        "InputId",
        "CancelInput",
        "PressAsync",
        "CheckComboAsync",
        "ReleaseClipboardAsync",
        "FocusWindowAsync",
        "CloseWindowAsync",
        "PointerAsync",
        "MouseMoveAsync",
        "MouseDownAsync",
        "MouseUpAsync",
        "ReleasePointerAsync",
        "ScreenshotAsync",
        "MenuBarAsync",
        "MenuLevelAsync",
        "MenuClickAsync",
    ];

    [Fact]
    public void Lists_every_function_of_the_driver_interface()
    {
        var declared = typeof(IDesktopDriver)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .Order()
            .ToArray();
        Assert.Equal(NativeFunctions.Order().ToArray(), declared);
    }

    /// <summary>
    /// Partial: upstream asserts the version is <c>checkout build</c> for an addon built into the package's directory, and that the loader takes
    /// that build before a platform package. The port's drivers are managed code in this assembly, so its version is the assembly's and there is
    /// no second build to prefer. That every function is callable is the compiler's here (<c>MacOsDriver</c> and <c>WindowsDriver</c> implement the interface).
    /// </summary>
    [DriverHostFact]
    public void Partial_Names_the_build_it_loaded_and_keeps_every_native_function_callable()
    {
        var driver = DesktopDriverCalls.LoadNativeDriver();
        Assert.False(string.IsNullOrEmpty(driver.Version));
        _ = driver.Status().Accessibility;
        // Input ids come from the driver, which every worker thread of the process shares with its cancel marks.
        var first = driver.InputId();
        Assert.True(driver.InputId() > first);
    }

    [Theory]
    [InlineData("linux", "x64", "drives macOS apps, and Windows apps on x64")]
    [InlineData("win32", "arm64", "run under x64 .NET")]
    public void Reports_the_OS_as_unsupported_no_driver_is_built_for_it(string platform, string arch, string guidance)
    {
        var unsupported = Assert.Throws<EngineException>(() => DesktopDriverCalls.LoadNativeDriver(platform, arch));
        Assert.Equal("UNSUPPORTED_CAPABILITY", unsupported.Code);
        Assert.Contains($"no native driver for {platform} on {arch}", unsupported.Message);
        Assert.Contains(guidance, unsupported.Message);
    }
}

/// <summary>A test of the driver built for this machine: skipped where none is, which is any host but macOS and Windows on x64. .NET-only test support.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class DriverHostFactAttribute : FactAttribute
{
    public DriverHostFactAttribute()
    {
        if (
            !OperatingSystem.IsMacOS()
            && !(OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64)
        )
        {
            Skip = "needs macOS, or Windows on x64";
        }
    }
}
