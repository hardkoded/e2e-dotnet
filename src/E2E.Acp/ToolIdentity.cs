// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Acp;

/// <summary>What a tool call is known by so far: a call's updates add to what its start said. Upstream's <c>Partial&lt;ToolCallUpdate&gt;</c>.</summary>
internal sealed record CallFields(
    string? Kind,
    string? Status,
    string? RawTitle,
    JsonElement? RawInput,
    JsonElement? Meta,
    string? Name = null
)
{
    public string Title => RawTitle ?? Kind ?? "tool";

    public static CallFields From(JsonElement call) => new CallFields(null, null, null, null, null).Merged(call);

    /// <summary>Tool-call updates can report metadata one field at a time. Upstream's <c>mergeCall</c>.</summary>
    public CallFields Merged(JsonElement call)
    {
        var meta = Set(call, "_meta");
        if (Meta is { ValueKind: JsonValueKind.Object } before && meta is { ValueKind: JsonValueKind.Object } after)
        {
            var merged = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in before.EnumerateObject())
            {
                merged[property.Name] = property.Value;
            }

            foreach (var property in after.EnumerateObject())
            {
                merged[property.Name] = property.Value;
            }

            meta = JsonSerializer.SerializeToElement(merged);
        }

        return new(
            ToolIdentity.Text(call, "kind") ?? Kind,
            ToolIdentity.Text(call, "status") ?? Status,
            ToolIdentity.Text(call, "title") ?? RawTitle,
            Set(call, "rawInput") ?? RawInput,
            meta ?? Meta,
            ToolIdentity.Text(call, "name") ?? Name
        );
    }

    private static JsonElement? Set(JsonElement call, string name) =>
        call.ValueKind == JsonValueKind.Object
        && call.TryGetProperty(name, out var value)
        && value.ValueKind != JsonValueKind.Null
            ? value
            : null;
}

/// <summary>An MCP server and tool a call's raw input names. Upstream's <c>{ server, tool }</c> of <c>mcpAddressOf</c>.</summary>
internal sealed record McpAddress(string Server, string Tool);

/// <summary>
/// Whether a tool call is one of ours, as one agent reports it: true or false when the preset's format is there, null when it is absent, so
/// the default check decides. Upstream's <c>ToolIdentity</c> (<c>tool-identity.ts</c>).
/// </summary>
internal delegate bool? ToolIdentityReader(
    CallFields call,
    JsonElement requestMeta,
    string server,
    IReadOnlySet<string> tools
);

/// <summary>
/// Whether a tool call is one of ours. ACP has no standard field for the MCP server behind a call. Agents report it in extension metadata, a
/// namespaced tool name, or a structured input envelope. Upstream's <c>tool-identity.ts</c>.
/// </summary>
internal static class ToolIdentity
{
    /// <summary>Tool kinds that need an explicit MCP marker.</summary>
    private static readonly HashSet<string> BuiltInKinds = new(
        ["read", "edit", "delete", "move", "search", "execute", "fetch", "think", "switch_mode"],
        StringComparer.Ordinal
    );

    /// <summary>The fields of an MCP call's raw input as adapters report it.</summary>
    private static readonly HashSet<string> McpCallFields = new(
        ["server", "serverName", "server_name", "tool", "toolName", "tool_name", "arguments", "args", "input"],
        StringComparer.Ordinal
    );

    /// <summary>
    /// The default check: the Claude adapter's <c>_meta.claudeCode.toolName</c>; the server and tool of a call the Codex adapter marks as an
    /// MCP call; and otherwise, for a call of no built-in kind, a raw input that is just a server, a tool, and its arguments. Upstream's
    /// <c>allowsStepTool</c>.
    /// </summary>
    public static bool AllowsStepTool(
        CallFields toolCall,
        JsonElement requestMeta,
        string serverName,
        IReadOnlySet<string> ours
    )
    {
        var meta = toolCall.Meta ?? default;
        if (Property(meta, "claudeCode") is { } claudeCode)
        {
            return RecordOf(claudeCode) && IsNamedTool(Property(claudeCode, "toolName"), $"mcp__{serverName}__", ours);
        }

        var addressed =
            TryMcpAddress(toolCall.RawInput, out var address)
            && address is not null
            && address.Server == serverName
            && ours.Contains(address.Tool)
            && toolCall.RawInput is { } input
            && RecordOf(input)
            && input.EnumerateObject().All(field => McpCallFields.Contains(field.Name));
        if (
            Property(meta, "is_mcp_tool_call") is { ValueKind: JsonValueKind.True }
            || Property(requestMeta, "is_mcp_tool_approval") is { ValueKind: JsonValueKind.True }
        )
        {
            return addressed;
        }

        if (toolCall.Kind is { } kind && BuiltInKinds.Contains(kind))
        {
            return false;
        }

        return addressed;
    }

    /// <summary>Checks a programmatic MCP name against the injected server and tool catalog. Upstream's <c>isNamedTool</c>.</summary>
    public static bool IsNamedTool(JsonElement? name, string prefix, IReadOnlySet<string> ours) =>
        name is { ValueKind: JsonValueKind.String } text && IsNamedTool(text.GetString(), prefix, ours);

    /// <summary>Checks a programmatic MCP name against the injected server and tool catalog. Upstream's <c>isNamedTool</c>.</summary>
    public static bool IsNamedTool(string? name, string prefix, IReadOnlySet<string> ours) =>
        name is not null && name.StartsWith(prefix, StringComparison.Ordinal) && ours.Contains(name[prefix.Length..]);

    /// <summary>Whether a protocol field is a JSON object. Upstream's <c>recordOf</c>.</summary>
    public static bool RecordOf(JsonElement? input) => input is { ValueKind: JsonValueKind.Object };

    /// <summary>
    /// Reads the server and tool a raw input addresses. False when there are no routing fields; true with a null <paramref name="address"/>
    /// for an invalid one. Upstream's <c>mcpAddressOf</c>, which returns undefined for the first and null for the second.
    /// </summary>
    public static bool TryMcpAddress(JsonElement? input, out McpAddress? address)
    {
        address = null;
        if (!RecordOf(input))
        {
            return false;
        }

        var fields = input!.Value;
        var servers = Present(fields, "server", "serverName", "server_name");
        var tools = Present(fields, "tool", "toolName", "tool_name");
        if (servers.Count == 0 && tools.Count == 0)
        {
            return false;
        }

        if (
            servers.Count > 0
            && tools.Count > 0
            && servers[0].ValueKind == JsonValueKind.String
            && tools[0].ValueKind == JsonValueKind.String
            && servers.All(value =>
                value.ValueKind == JsonValueKind.String && value.GetString() == servers[0].GetString()
            )
            && tools.All(value => value.ValueKind == JsonValueKind.String && value.GetString() == tools[0].GetString())
        )
        {
            address = new McpAddress(servers[0].GetString()!, tools[0].GetString()!);
        }

        return true;
    }

    /// <summary>A string property of a JSON object, or null.</summary>
    public static string? Text(JsonElement value, string name) =>
        Property(value, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    /// <summary>A property of a JSON object, or null when the value is no object or lacks it.</summary>
    public static JsonElement? Property(JsonElement? value, string name) =>
        value is { ValueKind: JsonValueKind.Object } fields && fields.TryGetProperty(name, out var found)
            ? found
            : null;

    private static List<JsonElement> Present(JsonElement fields, params string[] names) =>
        [
            .. names
                .Select(name => Property(fields, name))
                .Where(value => value is not null)
                .Select(value => value!.Value),
        ];
}
