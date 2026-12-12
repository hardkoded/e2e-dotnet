// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;

namespace ElectronTestbed.E2ETests.Fixtures;

/// <summary>A <see cref="FactAttribute"/> that reports the test as skipped off macOS, as upstream's <c>test.skipIf(process.platform !== 'darwin')</c> does. .NET-only: the suite's platform gate.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipOffMacOSAttribute : FactAttribute
{
    public FactSkipOffMacOSAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1
    )
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "the menu bar and native keys run on macOS only";
        }
    }
}

/// <summary>A <see cref="FactAttribute"/> that reports the test as skipped on macOS, as upstream's <c>test.skipIf(process.platform === 'darwin')</c> does. .NET-only: the suite's platform gate.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipOnMacOSAttribute : FactAttribute
{
    public FactSkipOnMacOSAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1
    )
        : base(sourceFilePath, sourceLineNumber)
    {
        if (OperatingSystem.IsMacOS())
        {
            Skip = "runs on macOS, where the refusal under test does not happen";
        }
    }
}
