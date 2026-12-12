// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Launch;

/// <summary>Whether a path names a browser this process can start. Port of upstream's <c>packages/bidi/src/launch/executable.ts</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class Executable
{
    /// <summary>
    /// Whether a path names a file this process may run: on Windows, a file that opens with the <c>MZ</c> signature of an executable,
    /// which a shortcut or a script does not. Upstream's <c>isExecutableFile</c>.
    /// </summary>
    public static bool IsExecutableFile(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return false;
            }

            if (!OperatingSystem.IsWindows())
            {
                return (
                        File.GetUnixFileMode(file)
                        & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)
                    ) != 0;
            }

            using var stream = File.OpenRead(file);
            Span<byte> signature = stackalloc byte[2];
            return stream.Read(signature) == 2 && signature[0] == (byte)'M' && signature[1] == (byte)'Z';
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
