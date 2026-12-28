// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's `permissions.ts`.</summary>
internal static class Permissions
{
    public static void AssertPermissions(string label, LaunchPermissions permissions, string code)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (permissions.Named is not { } named)
        {
            return;
        }

        foreach (var (name, state) in named)
        {
            AssertPermission(label, name, state, code);
        }
    }

    public static void AssertPermission(string label, Permission name, PermissionState state, string code)
    {
        var names = MobileOptions.DevicePermissions.Select(WireName).ToList();
        if (!MobileOptions.DevicePermissions.Contains(name))
        {
            var key = Enum.IsDefined(name) ? WireName(name) : ((int)name).ToString(CultureInfo.InvariantCulture);
            var hint = Suggestions.DidYouMean(key, names);
            throw PermissionError(
                code,
                $"{label} has unknown key \"{key}\""
                    + (hint.Length == 0 ? "; expected one of " + string.Join(", ", names) : hint)
            );
        }

        if (!Enum.IsDefined(state))
        {
            var states = string.Join(", ", Enum.GetValues<PermissionState>().Select(StateName));
            throw PermissionError(
                code,
                $"{label}.{WireName(name)} must be one of {states}, got {((int)state).ToString(CultureInfo.InvariantCulture)}"
            );
        }
    }

    private static string WireName(Permission permission) =>
        JsonNamingPolicy.KebabCaseLower.ConvertName(permission.ToString());

    private static string StateName(PermissionState state) =>
        JsonNamingPolicy.KebabCaseLower.ConvertName(state.ToString());

    private static Exception PermissionError(string code, string message) =>
        code == "INVALID_CONFIG" ? new ConfigurationException(code, message) : new TestException(code, message);
}
