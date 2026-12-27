// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// The permission checks a target's <c>app.permissions</c>, <c>context.openApp</c>, and <c>context.setPermission</c> share. Upstream's
/// <c>permissions.ts</c>; .NET-only holder name, as C# has no free functions.
/// </summary>
internal static class Permissions
{
    public static void AssertPermissions(
        string label,
        IReadOnlyDictionary<DevicePermission, PermissionState>? permissions,
        string code
    )
    {
        if (permissions is null)
        {
            return;
        }

        foreach (var (permission, state) in permissions)
        {
            AssertPermission(label, permission, state, code);
        }
    }

    public static void AssertPermissions(
        string label,
        IReadOnlyDictionary<string, AppPermissionState>? permissions,
        string code
    )
    {
        if (permissions is null)
        {
            return;
        }

        foreach (var (name, state) in permissions)
        {
            AssertPermission(label, name, state, code);
        }
    }

    public static void AssertPermission(string label, DevicePermission permission, PermissionState state, string code)
    {
        if (!Enum.IsDefined(permission))
        {
            var name = ((int)permission).ToString(CultureInfo.InvariantCulture);
            var hint = Suggestions.DidYouMean(name, DevicePermissions.WireNames);
            throw PermissionError(
                code,
                $"{label} has unknown key \"{name}\""
                    + (hint.Length == 0 ? "; expected one of " + string.Join(", ", DevicePermissions.WireNames) : hint)
            );
        }

        if (!Enum.IsDefined(state))
        {
            var states = Enum.GetValues<PermissionState>().Select(known => known.WireName());
            throw PermissionError(
                code,
                $"{label}.{permission.WireName()} must be one of {string.Join(", ", states)}, got {((int)state).ToString(CultureInfo.InvariantCulture)}"
            );
        }
    }

    public static void AssertPermission(string label, string name, AppPermissionState state, string code)
    {
        if (!DevicePermissions.WireNames.Contains(name, StringComparer.Ordinal))
        {
            var hint = Suggestions.DidYouMean(name, DevicePermissions.WireNames);
            throw PermissionError(
                code,
                $"{label} has unknown key \"{name}\""
                    + (hint.Length == 0 ? "; expected one of " + string.Join(", ", DevicePermissions.WireNames) : hint)
            );
        }

        if (!Enum.IsDefined(state))
        {
            var states = Enum.GetValues<PermissionState>().Select(known => known.WireName());
            throw PermissionError(
                code,
                $"{label}.{name} must be one of {string.Join(", ", states)}, got {((int)state).ToString(CultureInfo.InvariantCulture)}"
            );
        }
    }

    public static void AssertPermission(string label, string? name, string? state, string code)
    {
        if (name is null)
        {
            throw PermissionError(
                code,
                $"{label} permission must be one of {string.Join(", ", DevicePermissions.WireNames)}, got type undefined"
            );
        }

        if (!DevicePermissions.WireNames.Contains(name, StringComparer.Ordinal))
        {
            var hint = Suggestions.DidYouMean(name, DevicePermissions.WireNames);
            throw PermissionError(
                code,
                $"{label} has unknown key \"{name}\""
                    + (hint.Length == 0 ? "; expected one of " + string.Join(", ", DevicePermissions.WireNames) : hint)
            );
        }

        var stateNames = Enum.GetValues<PermissionState>().Select(known => known.WireName()).ToList();
        if (state is null || !stateNames.Contains(state, StringComparer.Ordinal))
        {
            throw PermissionError(
                code,
                $"{label}.{name} must be one of {string.Join(", ", stateNames)}, got {(state is null ? "undefined" : $"\"{state}\"")}"
            );
        }
    }

    private static Exception PermissionError(string code, string message) =>
        code == "INVALID_CONFIG" ? new ConfigurationException(code, message) : new TestException(code, message);
}
