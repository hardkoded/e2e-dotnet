// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron;

/// <summary>
/// Port of upstream's <c>install-lock.ts</c>, so far only its constants and path: <c>holdInstallLock</c> and the process that runs the
/// package's <c>install.js</c> under it (<c>install-process.ts</c>) are not ported yet. .NET-only holder name.
/// </summary>
internal static class InstallLock
{
    /// <summary>Beside install.js while its dist is incomplete, including after an interrupted extraction. Upstream's <c>INCOMPLETE_INSTALL</c>.</summary>
    public const string IncompleteInstall = ".e2e-install.incomplete";

    /// <summary>Where the lock of the <c>electron</c> package at <paramref name="directory"/> is: beside its <c>install.js</c>. Upstream's <c>installLockPath</c>.</summary>
    public static string InstallLockPath(string directory) => Path.Combine(directory, ".e2e-install.lock");
}
