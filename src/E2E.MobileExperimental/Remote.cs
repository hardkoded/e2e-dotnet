// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>remote.ts</c>.</summary>
internal static class Remote
{
    /// <summary>The wire names of the remote keys, in upstream's order. Upstream's <c>REMOTE_KEYS</c>.</summary>
    private static readonly string[] s_keys =
    [
        "up",
        "down",
        "left",
        "right",
        "select",
        "back",
        "menu",
        "home",
        "play",
        "pause",
        "play-pause",
        "stop",
        "rewind",
        "fast-forward",
        "next",
        "previous",
    ];

    /// <summary>The wire names of every remote key, in upstream's order.</summary>
    public static IReadOnlyList<string> Keys => s_keys;

    /// <summary>
    /// Throws <c>INVALID_ARGUMENT</c> unless <paramref name="key"/> is one of the remote keys. Upstream's <c>requireRemoteKey</c>:
    /// a C# enum holds no unknown string, so an undefined value names its number where upstream shows what the caller gave.
    /// </summary>
    public static void RequireRemoteKey(RemoteKey key)
    {
        if (Enum.IsDefined(key))
        {
            return;
        }

        var given = ((int)key).ToString(CultureInfo.InvariantCulture);
        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.pressRemote({given}): not a remote key; press one of {string.Join(", ", s_keys)}"
        );
    }
}
