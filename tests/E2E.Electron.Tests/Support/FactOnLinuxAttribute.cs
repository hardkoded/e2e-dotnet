// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>A fact that runs on Linux only: upstream's <c>describe.skipIf(process.platform !== 'linux')</c>. .NET-only.</summary>
public sealed class FactOnLinuxAttribute : FactAttribute
{
    public FactOnLinuxAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Skipped off Linux, as upstream's describe.skipIf(process.platform !== 'linux').";
        }
    }
}
