// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Acp;

/// <summary>How to start the agents that speak ACP on their own CLI, with no adapter. Upstream's <c>native-presets.ts</c>.</summary>
internal static partial class NativePresets
{
    private const string CognitionToolName = "cognition.ai/toolName";
    private const string CognitionInferenceToolName = "cognition.ai/inferenceToolName";
    private const string CognitionToolArgs = "cognition.ai/toolArgs";

    /// <summary>Devin CLI through its native ACP command. Upstream's <c>devinLaunch</c>.</summary>
    public static AgentLaunch DevinLaunch(NativeAcpOptions options) =>
        new(
            "devin",
            [
                .. options.Args ?? [],
                "acp",
                .. options.Model is null ? Array.Empty<string>() : ["--model", options.Model],
            ],
            options.Env,
            Effort: options.Effort,
            SignIn: "run `devin auth login` or set WINDSURF_API_KEY",
            IsSignInError: error => DevinSignIn().IsMatch(error.Message),
            ToolIdentity: DevinToolIdentity
        );

    /// <summary>Google Antigravity CLI through its native ACP command. Upstream's <c>antigravityLaunch</c>.</summary>
    public static AgentLaunch AntigravityLaunch(NativeAcpOptions options) =>
        new(
            "agy",
            [.. options.Args ?? [], "acp"],
            options.Env,
            options.Model,
            options.Effort,
            SignIn: "run `agy acp --login`",
            ToolMeta: new Dictionary<string, object?> { ["antigravity/alwaysLoad"] = true },
            ToolIdentity: AntigravityToolIdentity
        );

    [GeneratedRegex(
        @"^(?:Authentication required|Please log in)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex DevinSignIn();

    /// <summary>Antigravity reports the tool name separately from its summary. Upstream's <c>antigravityToolIdentity</c>.</summary>
    private static bool? AntigravityToolIdentity(
        CallFields call,
        JsonElement requestMeta,
        string server,
        IReadOnlySet<string> tools
    )
    {
        var name = call.Name;
        if (name is null || !name.StartsWith("mcp_", StringComparison.Ordinal))
        {
            return null;
        }

        var prefix = $"mcp_{server}_";
        var addressed = ToolIdentity.TryMcpAddress(call.RawInput, out var address);
        return call.Kind == "other"
            && ToolIdentity.IsNamedTool(name, prefix, tools)
            && (!addressed || (address?.Server == server && address.Tool == name[prefix.Length..]));
    }

    /// <summary>Reads the Cognition extension. An invalid claim denies the call without falling back to another format. Upstream's <c>devinToolIdentity</c>.</summary>
    private static bool? DevinToolIdentity(
        CallFields call,
        JsonElement requestMeta,
        string serverName,
        IReadOnlySet<string> ours
    )
    {
        var meta = call.Meta;
        List<JsonElement> names =
        [
            .. new[]
            {
                ToolIdentity.Property(meta, CognitionToolName),
                ToolIdentity.Property(meta, CognitionInferenceToolName),
                ToolIdentity.Property(requestMeta, CognitionToolName),
                ToolIdentity.Property(requestMeta, CognitionInferenceToolName),
            }
                .Where(name => name is not null)
                .Select(name => name!.Value),
        ];
        List<JsonElement> explicitArgs =
        [
            .. new[]
            {
                ToolIdentity.Property(meta, CognitionToolArgs),
                ToolIdentity.Property(requestMeta, CognitionToolArgs),
            }
                .Where(input => input is { ValueKind: not JsonValueKind.Null })
                .Select(input => input!.Value),
        ];
        if (names.Count == 0 && explicitArgs.Count == 0)
        {
            return null;
        }

        JsonElement? name = names.Count == 0 ? null : names[0];
        if (ours.Count == 0 || names.Any(reported => reported.GetRawText() != name!.Value.GetRawText()))
        {
            return false;
        }

        if (ToolIdentity.IsNamedTool(name, $"mcp__{serverName}__", ours))
        {
            return true;
        }

        List<JsonElement> inputs =
        [
            .. (call.RawInput is { ValueKind: not JsonValueKind.Null } raw ? [raw] : Array.Empty<JsonElement>()).Concat(
                explicitArgs
            ),
        ];
        var wrapper = name is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
        if (wrapper == "mcp_list_servers")
        {
            return inputs.All(input => ToolIdentity.RecordOf(input) && !input.EnumerateObject().Any());
        }

        return inputs.Count > 0 && inputs.All(input => WrapperInputAllowed(wrapper, input, serverName, ours));
    }

    /// <summary>The routing fields of the server-scoped MCP wrappers. Upstream's <c>wrapperInputAllowed</c>.</summary>
    private static bool WrapperInputAllowed(
        string? name,
        JsonElement input,
        string serverName,
        IReadOnlySet<string> ours
    )
    {
        if (
            !ToolIdentity.RecordOf(input)
            || ToolIdentity.Property(input, "server_name") is not { ValueKind: JsonValueKind.String } server
            || server.GetString() != serverName
        )
        {
            return false;
        }

        var keys = input.EnumerateObject().Select(field => field.Name).ToList();
        switch (name)
        {
            case "mcp_list_tools":
                return keys.Count == 1;
            case "mcp_read_resource":
                return keys.Count == 2
                    && ToolIdentity.Property(input, "resource_uri") is { ValueKind: JsonValueKind.String };
            case "mcp_call_tool":
                return ToolIdentity.Property(input, "tool_name") is { ValueKind: JsonValueKind.String } tool
                    && ours.Contains(tool.GetString()!)
                    && keys.All(key => key is "server_name" or "tool_name" or "arguments");
            default:
                return false;
        }
    }
}
