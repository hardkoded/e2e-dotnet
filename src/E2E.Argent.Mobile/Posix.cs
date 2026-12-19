// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;

namespace E2E.Argent.Mobile;

/// <summary>
/// Signals to a process or a process group, which <see cref="System.Diagnostics.Process"/> only offers as a kill. .NET-only: Node's
/// <c>process.kill(pid, signal)</c> is the upstream counterpart. The provider runs on macOS and Linux only.
/// </summary>
internal static class Posix
{
    public const int Sigint = 2;
    public const int Sigkill = 9;
    public const int Sigterm = 15;

    private const int Eperm = 1;

    /// <summary>Sends <paramref name="signal"/> to <paramref name="pid"/>, or to the group <c>-pid</c> when negative. False when there is no such process.</summary>
    public static bool Kill(int pid, int signal) => kill(pid, signal) == 0;

    /// <summary>True while <paramref name="pid"/> exists, whoever owns it (<c>EPERM</c>: another user's).</summary>
    public static bool Exists(int pid) => kill(pid, 0) == 0 || Marshal.GetLastPInvokeError() == Eperm;

    /// <summary>The effective user id of this process.</summary>
    public static uint Uid() => geteuid();

    [DllImport("libc")]
    private static extern uint geteuid();

    [DllImport("libc", SetLastError = true)]
    private static extern int kill(int pid, int signal);
}
