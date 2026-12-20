// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>
/// A <see cref="FactAttribute"/> that reports the test as skipped on Windows and for root, as upstream's
/// <c>it.skipIf(process.platform === 'win32' || process.getuid?.() === 0)</c> does: root deletes a read-only directory anyway, and Windows ignores its mode.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipOnWindowsOrRootAttribute : FactAttribute
{
    public FactSkipOnWindowsOrRootAttribute()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Skip =
                "Skipped on Windows and for root, as upstream's it.skipIf(process.platform === 'win32' || process.getuid?.() === 0).";
        }
    }
}
