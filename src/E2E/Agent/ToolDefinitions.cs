// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E;

/// <summary>
/// The descriptions in the tool definitions of a model request, with registered secret values masked like the rest of the model's
/// input. Upstream's <c>agent/tool-definitions.ts</c>.
/// <para>
/// Only text the model reads and never repeats is rewritten: a tool's description, and each <c>description</c>, <c>title</c> and
/// <c>$comment</c> inside its input schema. A tool's name, its schema's field names and values, and its provider options are its
/// contract, and go out as written: masking them would change how the tool is called. Nothing here refuses a tool.
/// </para>
/// <para>
/// A schema is JSON, so every node of it is plain data and there is no getter, proxy or <c>toJSON</c> to pass on (upstream's
/// <c>holdsPlainData</c>). A node is copied only where a description in it changed; a definition with nothing to mask is returned as
/// the object it was. The same walk masks the response schema of a judgment (<c>agent.extract</c>'s caller schema). A schema nested
/// deeper than <see cref="MaxDepth"/> fails the step with <c>POLICY_DENIED</c>, naming the schema, before any request.
/// </para>
/// </summary>
internal static class ToolDefinitions
{
    /// <summary>How many levels of JSON the walk reads. Upstream stops where its recursion overflows; a .NET stack overflow cannot be caught, so the limit is a number.</summary>
    internal const int MaxDepth = 512;

    /// <summary>The JSON Schema keywords whose value is one schema or a list of schemas (upstream's <c>SCHEMA_APPLICATORS</c>).</summary>
    private static readonly HashSet<string> SchemaApplicators = new(StringComparer.Ordinal)
    {
        "additionalItems",
        "additionalProperties",
        "allOf",
        "anyOf",
        "contains",
        "contentSchema",
        "else",
        "if",
        "items",
        "not",
        "oneOf",
        "prefixItems",
        "propertyNames",
        "then",
        "unevaluatedItems",
        "unevaluatedProperties",
    };

    /// <summary>
    /// The JSON Schema keywords whose value maps the author's names to schemas. Draft 7's <c>dependencies</c> maps a name to a schema or to
    /// a list of names, and a list of names has nothing to mask (upstream's <c>SCHEMA_NAME_MAPS</c>).
    /// </summary>
    private static readonly HashSet<string> SchemaNameMaps = new(StringComparer.Ordinal)
    {
        "$defs",
        "definitions",
        "dependencies",
        "dependentSchemas",
        "patternProperties",
        "properties",
    };

    /// <summary>The JSON Schema keywords that only describe: the model reads them and never repeats them (upstream's <c>SCHEMA_ANNOTATIONS</c>).</summary>
    private static readonly HashSet<string> SchemaAnnotations = new(StringComparer.Ordinal)
    {
        "$comment",
        "description",
        "title",
    };

    private static readonly JsonDocumentOptions DocumentOptions = new() { MaxDepth = MaxDepth + 8 };

    // The marker's angle brackets stay as written: the schema is read back as text by a provider that parses it anyway.
    private static readonly JsonSerializerOptions WriterOptions = new()
    {
        MaxDepth = MaxDepth + 8,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// The request's tools with each tool's description, and its schema's descriptions, masked. A tool with nothing to mask is the same
    /// object as before. Upstream's <c>maskToolDescriptions</c>.
    /// </summary>
    public static IReadOnlyList<ModelTool> MaskToolDescriptions(
        IReadOnlyList<ModelTool> tools,
        Func<string, string> redact
    )
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(redact);
        var masked = new List<ModelTool>(tools.Count);
        foreach (var tool in tools)
        {
            var description = redact(tool.Description);
            var inputSchema = MaskSchemaDescriptions(
                tool.Parameters,
                redact,
                $"the input schema of tool {JsonSerializer.Serialize(tool.Name)}"
            );
            masked.Add(
                description == tool.Description && inputSchema.Equals(tool.Parameters)
                    ? tool
                    : new ModelTool
                    {
                        Name = tool.Name,
                        Description = description,
                        Parameters = inputSchema,
                    }
            );
        }

        return masked;
    }

    /// <summary>
    /// <paramref name="schema"/> with its <c>description</c>, <c>title</c> and <c>$comment</c> masked wherever it holds a schema; the same
    /// value when nothing changed. A schema nested too deep for the walk fails with <c>POLICY_DENIED</c> naming <paramref name="subject"/>,
    /// since what it holds cannot be shown to be masked. Upstream's <c>maskSchemaDescriptions</c>.
    /// </summary>
    public static JsonElement MaskSchemaDescriptions(JsonElement schema, Func<string, string> redact, string subject)
    {
        ArgumentNullException.ThrowIfNull(redact);
        try
        {
            var masked = MaskAnnotations(schema, redact, 1);
            if (masked is null)
            {
                return schema;
            }

            using var document = JsonDocument.Parse(masked.ToJsonString(WriterOptions), DocumentOptions);
            return document.RootElement.Clone();
        }
        catch (Exception error) when (error is TooDeepException or JsonException)
        {
            // Data the walk does not read (a default) can still be nested past what the copy and the serializer take: it cannot be shown to be masked either.
            throw TooDeep(subject);
        }
    }

    /// <summary>
    /// A tool's input schema (a <see cref="JsonObject"/>) as the JSON the walk reads. A schema nested deeper than <see cref="MaxDepth"/>
    /// fails with <c>POLICY_DENIED</c> naming <paramref name="subject"/>, as the walk does, instead of a serializer error.
    /// </summary>
    public static JsonElement SchemaOf(JsonObject schema, string subject)
    {
        ArgumentNullException.ThrowIfNull(schema);
        try
        {
            return JsonSerializer.SerializeToElement(schema, WriterOptions);
        }
        catch (JsonException)
        {
            throw TooDeep(subject);
        }
    }

    private static AgentException TooDeep(string subject) =>
        new(
            "POLICY_DENIED",
            $"{subject} is nested too deep to mask the secret values in its descriptions, so it was not sent: flatten it, or move the nested part into $defs"
        );

    /// <summary>
    /// A schema with its describing keywords masked, wherever the specification puts a schema; null when nothing in it changed. Data (a
    /// default, an allowed value), and keys the specification does not define, are left as written: what sits there is not a
    /// description, whatever it is called (upstream's <c>maskAnnotations</c>).
    /// </summary>
    private static JsonNode? MaskAnnotations(JsonElement node, Func<string, string> redact, int depth)
    {
        if (node.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
        {
            return null;
        }

        if (depth > MaxDepth)
        {
            throw new TooDeepException();
        }

        return node.ValueKind == JsonValueKind.Array
            ? Rewritten(node.EnumerateArray().Select(item => ((string?)null, item)), isList: true, (_, item) =>
                MaskAnnotations(item, redact, depth + 1)
            )
            : Rewritten(
                node.EnumerateObject().Select(property => ((string?)property.Name, property.Value)),
                isList: false,
                (key, value) => MaskedValue(key!, value, redact, depth + 1)
            );
    }

    /// <summary>What one keyword of a schema holds after masking; null when nothing in it changed (upstream's <c>maskedValue</c>).</summary>
    private static JsonNode? MaskedValue(string key, JsonElement value, Func<string, string> redact, int depth)
    {
        if (SchemaAnnotations.Contains(key))
        {
            return
                value.ValueKind == JsonValueKind.String
                && value.GetString() is { } text
                && redact(text) is var masked
                && masked != text
                ? JsonValue.Create(masked)
                : null;
        }

        if (SchemaApplicators.Contains(key))
        {
            return MaskAnnotations(value, redact, depth);
        }

        if (SchemaNameMaps.Contains(key) && value.ValueKind == JsonValueKind.Object)
        {
            if (depth > MaxDepth)
            {
                throw new TooDeepException();
            }

            return Rewritten(
                value.EnumerateObject().Select(property => ((string?)property.Name, property.Value)),
                isList: false,
                (_, schema) => MaskAnnotations(schema, redact, depth + 1)
            );
        }

        return null;
    }

    /// <summary>
    /// A copy of a node with each value replaced by what <paramref name="change"/> returns for it; null when it returned null for every
    /// one. A value that did not change is copied as it was (upstream's <c>rewritten</c>).
    /// </summary>
    private static JsonNode? Rewritten(
        IEnumerable<(string? Key, JsonElement Value)> entries,
        bool isList,
        Func<string?, JsonElement, JsonNode?> change
    )
    {
        var results = new List<(string? Key, JsonElement Value, JsonNode? Next)>();
        var changed = false;
        foreach (var (key, value) in entries)
        {
            var next = change(key, value);
            changed |= next is not null;
            results.Add((key, value, next));
        }

        if (!changed)
        {
            return null;
        }

        if (isList)
        {
            return new JsonArray([.. results.Select(result => result.Next ?? Copy(result.Value))]);
        }

        var copy = new JsonObject();
        foreach (var (key, value, next) in results)
        {
            copy[key!] = next ?? Copy(value);
        }

        return copy;
    }

    private static JsonNode? Copy(JsonElement value) =>
        JsonNode.Parse(value.GetRawText(), nodeOptions: null, DocumentOptions);

    private sealed class TooDeepException : Exception;
}
