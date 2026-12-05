// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Support;

/// <summary>.NET-only: the engine's test seams, set from a test and cleared when it ends.</summary>
internal static class InstallLockHooks
{
    /// <summary>What <c>statSync(path).mtimeMs</c> reads in the lock, as upstream's tests mock it.</summary>
    public static Func<string, long>? ModifiedOverride
    {
        set => E2E.Electron.InstallLock.ModifiedOverride = value;
    }
}
