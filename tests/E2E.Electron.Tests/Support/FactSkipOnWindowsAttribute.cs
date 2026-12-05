// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>A <see cref="FactAttribute"/> that reports the test as skipped on Windows, as upstream's <c>it.skipIf(process.platform === 'win32')</c> does.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipOnWindowsAttribute : FactAttribute
{
    public FactSkipOnWindowsAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Skipped on Windows, as upstream's it.skipIf(process.platform === 'win32').";
        }
    }
}
