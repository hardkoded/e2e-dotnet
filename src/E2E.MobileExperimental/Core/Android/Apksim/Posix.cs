// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// .NET-only: the calls of `libc` that upstream makes and .NET has no way to, and the JSON that `serde_json` writes.

[UnsupportedOSPlatform("windows")]
internal static class Posix
{
    public const int SigKill = 9;

    /// <summary>The owner and the inode of a file, following a link. Null when it cannot be looked at.</summary>
    public static (uint User, ulong Inode)? Stat(string path)
    {
        // `struct statx` of Linux is the same on every architecture, and `struct stat` with 64-bit inodes of macOS is too.
        var seen = new byte[256];
        if (OperatingSystem.IsMacOS())
        {
            var asked =
                RuntimeInformation.ProcessArchitecture == Architecture.X64
                    ? StatInode64(path, seen)
                    : StatArm64(path, seen);
            return asked == 0 ? (BitConverter.ToUInt32(seen, 16), BitConverter.ToUInt64(seen, 8)) : null;
        }

        const int FromHere = -100;
        const uint Basic = 0x7ff;
        return Statx(FromHere, path, 0, Basic, seen) == 0
            ? (BitConverter.ToUInt32(seen, 20), BitConverter.ToUInt64(seen, 32))
            : null;
    }

    /// <summary>A JSON string as <c>serde_json</c> writes it: all but quotes, backslashes, and controls stay as they are.</summary>
    public static string Json(string text)
    {
        var json = new StringBuilder("\"");
        foreach (var character in text)
        {
            _ = character switch
            {
                '"' => json.Append("\\\""),
                '\\' => json.Append(@"\\"),
                '\b' => json.Append(@"\b"),
                '\t' => json.Append(@"\t"),
                '\n' => json.Append(@"\n"),
                '\f' => json.Append(@"\f"),
                '\r' => json.Append(@"\r"),
                < ' ' => json.Append(@"\u").Append(((int)character).ToString("x4", null)),
                _ => json.Append(character),
            };
        }

        return json.Append('"').ToString();
    }

#pragma warning disable SYSLIB1054, CA2101 // Plain imports: LibraryImport would need unsafe blocks in the whole project.
    [DllImport("libc", EntryPoint = "geteuid")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static extern uint EffectiveUser();

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static extern int Kill(int process, int signal);

    [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static extern int Rename(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string from,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string to
    );

    [DllImport("libc", EntryPoint = "statx")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Statx(
        int directory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        int flags,
        uint mask,
        byte[] seen
    );

    [DllImport("libc", EntryPoint = "stat$INODE64")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int StatInode64([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] seen);

    [DllImport("libc", EntryPoint = "stat")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int StatArm64([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] seen);
#pragma warning restore SYSLIB1054, CA2101
}
