// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile.Tests;

/// <summary>A test that reads Linux's own facts (upstream's <c>it.runIf(process.platform === 'linux')</c>): skipped elsewhere. .NET-only test support.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LinuxOnlyFactAttribute : FactAttribute
{
    public LinuxOnlyFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "reads Linux's own facts";
        }
    }
}
