// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests;

/// <summary>A theory that runs on Linux only, where a shell script can start a helper in a session of its own with <c>setsid</c>. .NET-only.</summary>
public sealed class TheoryOnLinuxAttribute : TheoryAttribute
{
    public TheoryOnLinuxAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "Skipped off Linux: the stub binary needs setsid.";
        }
    }
}
