// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Internal;

/// <summary>
/// Reads <c>app.launchArguments</c> from <c>e2e.config.json</c> into the typed form of <see cref="AppConfig"/>. .NET-only: upstream's core hands
/// the declaration to the engine as it is written, and the engine's own <c>checkLaunchArguments</c> (<c>E2E.Desktop</c>, <c>E2E.Mobile</c>) checks
/// it. C# types the declaration, so a JSON value that no typed form holds is refused here with upstream's message. Argument names, NUL
/// characters, and number ranges stay the engine's check.
/// </summary>
internal static class LaunchArgumentsJson
{
    private const string Shape =
        "an array of strings or an object of argument name to string, number, boolean, or array of strings";

    /// <summary>The declared list or object, with the other null; both null when nothing is declared.</summary>
    public static (IReadOnlyList<string>? List, IReadOnlyDictionary<string, LaunchArgumentValue?>? Values) Read(
        string label,
        JsonElement? declared
    )
    {
        ArgumentNullException.ThrowIfNull(label);
        if (declared is not { } element)
        {
            return (null, null);
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Array:
                var list = new List<string>();
                foreach (var argument in element.EnumerateArray())
                {
                    if (argument.ValueKind != JsonValueKind.String)
                    {
                        throw Fail($"{label} must be {Shape}; item {list.Count} is {Describe(argument)}");
                    }

                    list.Add(argument.GetString()!);
                }

                return (list, null);
            case JsonValueKind.Object:
                var values = new Dictionary<string, LaunchArgumentValue?>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    values[property.Name] = ReadValue(label, property.Name, property.Value);
                }

                return (null, values);
            default:
                throw Fail($"{label} must be {Shape}, got {Describe(element)}");
        }
    }

    /// <summary>The values with the entries a null value left out dropped, or null for none declared. The form an engine receives.</summary>
    public static IReadOnlyDictionary<string, LaunchArgumentValue>? WithoutNulls(
        IReadOnlyDictionary<string, LaunchArgumentValue?>? values
    ) =>
        values is null
            ? null
            : values
                .Where(pair => pair.Value is not null)
                .ToDictionary(pair => pair.Key, pair => pair.Value!.Value, StringComparer.Ordinal);

    private static LaunchArgumentValue ReadValue(string label, string name, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Array:
                var items = new List<string>();
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String)
                    {
                        throw Fail(
                            $"{label}.{name} must be a string, number, boolean, or array of strings; item {items.Count} is {Describe(item)}"
                        );
                    }

                    items.Add(item.GetString()!);
                }

                return items;
            case JsonValueKind.String:
                return value.GetString()!;
            case JsonValueKind.True or JsonValueKind.False:
                return value.GetBoolean();
            case JsonValueKind.Number:
                return value.GetDouble();
            default:
                throw Fail(
                    $"{label}.{name} must be a string, number, boolean, or array of strings, got {Describe(value)}"
                );
        }
    }

    private static string Describe(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => "null",
            JsonValueKind.Array => "an array",
            JsonValueKind.Object => "an object",
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            _ => "a boolean",
        };

    private static ConfigurationException Fail(string message) => new("INVALID_CONFIG", message);
}
