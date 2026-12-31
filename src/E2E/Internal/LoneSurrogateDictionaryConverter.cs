// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.Internal;

/// <summary>
/// .NET-only: reads a string-keyed dictionary whose keys may hold a lone surrogate. <c>System.Text.Json</c> takes a key with
/// <see cref="Utf8JsonReader.GetString"/>, which refuses one, whatever converter the key has. It only reads.
/// </summary>
internal sealed class LoneSurrogateDictionaryConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => ValueType(typeToConvert) is not null;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)
            Activator.CreateInstance(typeof(Reader<,>).MakeGenericType(typeToConvert, ValueType(typeToConvert)!))!;

    // The TValue of a string-keyed dictionary type the reader can build; null for any other type.
    private static Type? ValueType(Type type)
    {
        if (type.IsDefined(typeof(JsonConverterAttribute), inherit: false))
        {
            return null;
        }

        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            if (
                definition == typeof(IDictionary<,>)
                || definition == typeof(IReadOnlyDictionary<,>)
                || definition == typeof(IImmutableDictionary<,>)
                || definition == typeof(ImmutableDictionary<,>)
                || definition == typeof(ImmutableSortedDictionary<,>)
            )
            {
                return type.GetGenericArguments() is [var key, var value] && key == typeof(string) ? value : null;
            }
        }

        // Dictionary, SortedDictionary, ConcurrentDictionary and the like. JsonObject has no parameterless constructor.
        if (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) is null)
        {
            return null;
        }

        return type.GetInterfaces()
            .FirstOrDefault(candidate =>
                candidate.IsGenericType
                && candidate.GetGenericTypeDefinition() == typeof(IDictionary<,>)
                && candidate.GetGenericArguments()[0] == typeof(string)
            )
            ?.GetGenericArguments()[1];
    }

    private sealed class Reader<TDictionary, TValue> : JsonConverter<TDictionary>
    {
        public override TDictionary Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType is not JsonTokenType.StartObject)
            {
                throw new JsonException("The JSON value is not an object.");
            }

            var built =
                typeof(TDictionary).IsInterface
                || typeof(TDictionary).Namespace == typeof(ImmutableDictionary).Namespace
                    ? new Dictionary<string, TValue>(StringComparer.Ordinal)
                    : (IDictionary<string, TValue>)Activator.CreateInstance<TDictionary>()!;
            while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
            {
                var key = LoneSurrogateStringConverter.ReadString(ref reader);
                reader.Read();
                built[key] = JsonSerializer.Deserialize<TValue>(ref reader, options)!;
            }

            var definition = typeof(TDictionary).IsGenericType ? typeof(TDictionary).GetGenericTypeDefinition() : null;
            if (definition == typeof(ImmutableSortedDictionary<,>))
            {
                return (TDictionary)(object)built.ToImmutableSortedDictionary();
            }

            return definition == typeof(ImmutableDictionary<,>) || definition == typeof(IImmutableDictionary<,>)
                ? (TDictionary)(object)built.ToImmutableDictionary()
                : (TDictionary)built;
        }

        public override void Write(Utf8JsonWriter writer, TDictionary value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
