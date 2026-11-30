// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>Reading the process environment: presence, and boolean flags the way <c>CI</c> is read (upstream's <c>internal/env.ts</c>).</summary>
internal static class Env
{
    /// <summary>The variable's value when it is set and not blank; null otherwise (upstream's <c>envValue</c>).</summary>
    public static string? Value(Func<string, string?> env, string name)
    {
        ArgumentNullException.ThrowIfNull(env);
        var value = env(name);
        return value is not null && value.Trim().Length != 0 ? value : null;
    }

    /// <summary>True for a set variable that is not blank, <c>0</c>, or <c>false</c> (upstream's <c>envFlag</c>).</summary>
    public static bool Flag(Func<string, string?> env, string name)
    {
        var value = Value(env, name)?.Trim().ToLowerInvariant();
        return value is not null && value != "0" && value != "false";
    }
}
