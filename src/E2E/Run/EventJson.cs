// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.Reports;

/// <summary>
/// .NET-only: writes the <c>(File, Target, Tests)</c> tuples of <c>plan</c> and <c>collected</c> as upstream's <c>{ file, target, tests }</c>
/// objects. System.Text.Json writes a tuple as <c>{}</c>, since its members are fields.
/// </summary>
internal sealed class PlannedFilesJsonConverter : JsonConverter<IReadOnlyList<(string File, string Target, int Tests)>>
{
    public override IReadOnlyList<(string File, string Target, int Tests)> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        using var document = JsonDocument.ParseValue(ref reader);
        return
        [
            .. document
                .RootElement.EnumerateArray()
                .Select(file =>
                    (
                        EventJson.Member(file, "File", options).GetString()!,
                        EventJson.Member(file, "Target", options).GetString()!,
                        EventJson.Member(file, "Tests", options).GetInt32()
                    )
                ),
        ];
    }

    public override void Write(
        Utf8JsonWriter writer,
        IReadOnlyList<(string File, string Target, int Tests)> value,
        JsonSerializerOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(options);
        writer.WriteStartArray();
        foreach (var (file, target, tests) in value)
        {
            writer.WriteStartObject();
            writer.WriteString(EventJson.Name("File", options), file);
            writer.WriteString(EventJson.Name("Target", options), target);
            writer.WriteNumber(EventJson.Name("Tests", options), tests);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}

/// <summary>.NET-only: writes the <c>(Name, Platform)</c> tuple of a result's target as upstream's <c>{ name, platform }</c> object.</summary>
internal sealed class EventTargetJsonConverter : JsonConverter<(string Name, string Platform)>
{
    public override (string Name, string Platform) Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        using var document = JsonDocument.ParseValue(ref reader);
        return (
            EventJson.Member(document.RootElement, "Name", options).GetString()!,
            EventJson.Member(document.RootElement, "Platform", options).GetString()!
        );
    }

    public override void Write(
        Utf8JsonWriter writer,
        (string Name, string Platform) value,
        JsonSerializerOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(options);
        writer.WriteStartObject();
        writer.WriteString(EventJson.Name("Name", options), value.Name);
        writer.WriteString(EventJson.Name("Platform", options), value.Platform);
        writer.WriteEndObject();
    }
}

/// <summary>.NET-only: the member names the converters write, under the caller's naming policy.</summary>
internal static class EventJson
{
    public static string Name(string name, JsonSerializerOptions options) =>
        options.PropertyNamingPolicy?.ConvertName(name) ?? name;

    public static JsonElement Member(JsonElement element, string name, JsonSerializerOptions options) =>
        element.GetProperty(Name(name, options));
}
