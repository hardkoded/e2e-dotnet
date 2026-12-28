// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Tests.Core.Adb;

/// <summary>Upstream's <c>#[cfg(unix)]</c> on a test.</summary>
internal sealed class FactUnixAttribute : FactAttribute
{
    public FactUnixAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Upstream runs it on Unix only.";
        }
    }
}
