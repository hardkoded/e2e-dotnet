// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace E2E.Internal;

/// <summary>
/// .NET-only: writes a parsed <see cref="JsonNode"/> that holds a lone surrogate, in a string or in a property name, which
/// <c>System.Text.Json</c> refuses to write. Its JSON text is copied where it can only be read as parsed, as upstream's
/// <c>JSON.stringify</c> passes such a string through. Needs <see cref="LoneSurrogateJavaScriptEncoder"/> for the C# strings of the node.
/// </summary>
internal sealed class LoneSurrogateJsonNodeConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeof(JsonNode).IsAssignableFrom(typeToConvert);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    /// <summary>
    /// The element a parsed object still reads from, or null once its members have been read. No public member gives it, and an
    /// object with a lone surrogate in a property name cannot read its members. Call it only for a node that failed to be read or
    /// written, so a runtime that renames the field breaks no other node.
    /// </summary>
    public static JsonElement? BackingElement(JsonObject node) => ElementField(node);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_jsonElement")]
    private static extern ref JsonElement? ElementField(JsonObject node);

    private static void WriteParts(Utf8JsonWriter writer, JsonNode? node, JsonSerializerOptions options)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject parsed when BackingElement(parsed) is { } element:
                // The text comes from a parsed document, so it is valid JSON.
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            case JsonObject members:
                writer.WriteStartObject();
                foreach (var (name, member) in members)
                {
                    writer.WritePropertyName(name);
                    WriteParts(writer, member, options);
                }

                writer.WriteEndObject();
                break;
            case JsonArray items:
                writer.WriteStartArray();
                foreach (var item in items)
                {
                    WriteParts(writer, item, options);
                }

                writer.WriteEndArray();
                break;
            case JsonValue value when TryGetString(value, out var text):
                writer.WriteStringValue(text);
                break;
            case JsonValue value when value.TryGetValue<JsonElement>(out var element):
                writer.WriteRawValue(element.GetRawText(), skipInputValidation: true);
                break;
            default:
                node.WriteTo(writer, options);
                break;
        }
    }

    private static bool TryGetString(JsonValue value, out string? text)
    {
        try
        {
            return value.TryGetValue(out text);
        }
        catch (InvalidOperationException)
        {
            // A parsed string with a lone surrogate, which only its JSON text holds.
            text = null;
            return false;
        }
    }

    private sealed class Converter<T> : JsonConverter<T>
        where T : JsonNode
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            // Written aside first: a failure midway would leave half a node in the writer.
            var buffer = new ArrayBufferWriter<byte>();
            try
            {
                using var aside = new Utf8JsonWriter(buffer, writer.Options);
                value.WriteTo(aside, options);
            }
            catch (InvalidOperationException)
            {
                WriteParts(writer, value, options);
                return;
            }

            writer.WriteRawValue(buffer.WrittenSpan, skipInputValidation: true);
        }
    }
}
