// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>
/// .NET-only: the console locks of the runtime, which Node has none of. On Unix every console write locks <see cref="Console.Out"/>, and setting
/// <see cref="Console.OutputEncoding"/> (Playwright does as it starts) holds the Console lock while it flushes the default error writer, so a
/// write of <see cref="Console.Error"/> at that moment deadlocks both.
/// </summary>
internal static class ConsoleLocks
{
    private static readonly Lazy<bool> Kept = new(() =>
    {
        if (OperatingSystem.IsWindows())
        {
            return false;
        }

        // A writer that was set is not flushed there. It is the same writer, which from here on keeps its encoding.
        Console.SetError(Console.Error);
        return true;
    });

    /// <summary>Sets <see cref="Console.Error"/> to itself, once, so a change of the output encoding leaves it alone.</summary>
    public static void KeepErrorWriter() => _ = Kept.Value;
}
