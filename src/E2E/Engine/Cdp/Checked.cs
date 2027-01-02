// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Engine.Cdp;

/// <summary>Port of upstream's <c>cdp/checked.ts</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class Checked
{
    /// <summary>
    /// Reads a node's checked state from Chromium's accessibility tree, which also knows a role and state set through
    /// <c>ElementInternals</c>. Returns <see langword="null"/> when the tree gives the node no checked state, and
    /// <see langword="false"/> for <c>mixed</c>.
    /// </summary>
    public static async Task<bool?> CheckedInAxTree(Session session, JsonElement node)
    {
        var parameters = new Dictionary<string, object>();
        foreach (var property in node.EnumerateObject())
        {
            parameters[property.Name] = property.Value.Clone();
        }

        parameters["fetchRelatives"] = false;
        return StateOf(await session.SendAsync("Accessibility.getPartialAXTree", parameters));
    }

    /// <summary>The checked state an <c>Accessibility.getPartialAXTree</c> answer gives its first node, for a caller with a session of another kind.</summary>
    internal static bool? StateOf(JsonElement result)
    {
        if (
            result.ValueKind != JsonValueKind.Object
            || !result.TryGetProperty("nodes", out var nodes)
            || nodes.ValueKind != JsonValueKind.Array
            || nodes.GetArrayLength() == 0
        )
        {
            return null;
        }

        if (
            nodes[0].ValueKind != JsonValueKind.Object
            || !nodes[0].TryGetProperty("properties", out var properties)
            || properties.ValueKind != JsonValueKind.Array
        )
        {
            return null;
        }

        foreach (var property in properties.EnumerateArray())
        {
            if (
                property.ValueKind != JsonValueKind.Object
                || !property.TryGetProperty("name", out var name)
                || name.ValueKind != JsonValueKind.String
                || name.GetString() != "checked"
            )
            {
                continue;
            }

            if (
                !property.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.Object
                || !value.TryGetProperty("value", out var checkedValue)
            )
            {
                return null;
            }

            return checkedValue.ValueKind == JsonValueKind.True
                || (checkedValue.ValueKind == JsonValueKind.String && checkedValue.GetString() == "true");
        }

        return null;
    }
}
