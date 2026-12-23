// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Session;
using E2E.Cli.SessionTools;
using ModelContextProtocol.Protocol;

namespace E2E.Cli.Mcp;

/// <summary>
/// The four fixed MCP tools (<c>open_session</c>, <c>tools</c>, <c>call</c>, <c>close_session</c>) backed by a shared
/// <see cref="SessionHost"/>, each redacting what it returns. Upstream's <c>mcp/tools.ts</c>.
/// </summary>
internal static class McpTools
{
    /// <summary>The <c>session</c> argument of every tool that takes one.</summary>
    private const string SessionArgument = "Session ID from open_session; optional while one session is open";

    private static readonly JsonElement CatalogSchema = Parse(
        """
        {
          "type": "object",
          "properties": {
            "tool": { "type": "string", "minLength": 1, "description": "A catalog tool name, for its full contract" },
            "session": { "type": "string", "minLength": 1, "description": "Session ID from open_session; optional while one session is open" }
          },
          "additionalProperties": false
        }
        """
    );

    private static readonly JsonElement CallSchema = Parse(
        """
        {
          "type": "object",
          "properties": {
            "tool": { "type": "string", "minLength": 1, "description": "A catalog tool name, e.g. \"observe\", \"tap\", \"locate\", \"screenshot\"" },
            "args": { "type": "object", "propertyNames": { "type": "string" }, "additionalProperties": {}, "description": "The tool's arguments; omit for a tool without any" },
            "session": { "type": "string", "minLength": 1, "description": "Session ID from open_session; optional while one session is open" }
          },
          "required": ["tool"],
          "additionalProperties": {}
        }
        """
    );

    private static readonly JsonElement CloseSchema = Parse(
        """
        {
          "type": "object",
          "properties": {
            "session": { "type": "string", "minLength": 1, "description": "Session ID from open_session; optional while one session is open" }
          },
          "additionalProperties": false
        }
        """
    );

    /// <summary>Builds the four fixed MCP tool specs bound to <paramref name="host"/>, each redacting its output.</summary>
    public static IReadOnlyList<McpToolSpec> McpToolSpecs(SessionHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return
        [
            Redacting(host, OpenSpec(host)),
            Redacting(host, CatalogSpec(host)),
            Redacting(host, CallSpec(host)),
            Redacting(host, CloseSpec(host)),
        ];
    }

    private static McpToolSpec OpenSpec(SessionHost host)
    {
        return new McpToolSpec
        {
            Name = "open_session",
            Description =
                "Open a live session on one target of an e2e project, or on an app with no project. The reply has the session ID and its tools. The target's config decides the engine, the app URL or pinned app, and the services it starts. In a project without an e2e config file, pass engine and app: {engine: \"@e2e-dev/web\", app: {url: \"http://localhost:3000\"}}, or, for a desktop app on this computer, {engine: {package: \"@e2e-dev/desktop\", options: {platform: \"macos\"}}, app: {bundleId: \"<app>\"}} (platform \"windows\" on Windows). Pass path to open on one page of the app URL. Pass test to run one test first; the session opens on the screen where it passed or failed, and a failure and its line lead the reply.",
            InputSchema = OpenSessionSchema.ArgsSchema,
            ReadOnly = false,
            OpenWorld = true,
            Call = async (args, token) =>
                Tools.TextResult(
                    (
                        await host.OpenAsync(
                                new E2E.Cli.Session.OpenSessionOptions
                                {
                                    Target = String(args, "target"),
                                    Config = String(args, "config"),
                                    Headed = args.TryGetProperty("headed", out var headed) ? headed.GetBoolean() : null,
                                    Test = String(args, "test"),
                                    Path = String(args, "path"),
                                    Engine = ReadEngine(args),
                                    App = args.TryGetProperty("app", out var app) ? app.Clone() : null,
                                },
                                token
                            )
                            .ConfigureAwait(false)
                    ).Text
                ),
        };
    }

    private static McpToolSpec CatalogSpec(SessionHost host)
    {
        return new McpToolSpec
        {
            Name = "tools",
            Description =
                "List the tools a session runs through call, one line each. With tool, shows that tool's full description and the JSON Schema of its arguments.",
            InputSchema = CatalogSchema,
            ReadOnly = true,
            OpenWorld = false,
            Call = (args, _) =>
                Task.FromResult(Tools.TextResult(host.Catalog(String(args, "session"), String(args, "tool")).Text)),
        };
    }

    private static McpToolSpec CallSpec(SessionHost host)
    {
        return new McpToolSpec
        {
            Name = "call",
            Description =
                "Run one tool of a session by name, with its arguments as an object: call {tool: \"tap\", args: {target: \"n42\"}, session: \"<id>\"}. The arguments may also sit beside tool: call {tool: \"tap\", target: \"n42\"}. open_session and tools name the tools and their arguments.",
            InputSchema = CallSchema,
            ReadOnly = false,
            OpenWorld = true,
            Call = async (args, token) =>
            {
                var tool = String(args, "tool")!;
                var hasArgs = args.TryGetProperty("args", out var given);
                var beside = new JsonObject();
                foreach (var property in args.EnumerateObject())
                {
                    if (property.Name is "tool" or "args" or "session")
                    {
                        continue;
                    }

                    beside[property.Name] = JsonNode.Parse(property.Value.GetRawText());
                }

                if (hasArgs && beside.Count > 0)
                {
                    throw new ConfigurationException(
                        "INVALID_ARGUMENT",
                        "call "
                            + tool
                            + ": pass the tool's arguments in args or beside tool, not both ("
                            + string.Join(", ", beside.Select(pair => pair.Key))
                            + ")"
                    );
                }

                var arguments =
                    hasArgs ? given.Clone()
                    : beside.Count > 0 ? JsonSerializer.SerializeToElement(beside)
                    : (JsonElement?)null;
                return (
                    await host.CallAsync(String(args, "session"), tool, arguments, token).ConfigureAwait(false)
                ).Result;
            },
        };
    }

    private static McpToolSpec CloseSpec(SessionHost host)
    {
        return new McpToolSpec
        {
            Name = "close_session",
            Description =
                "Close a session: saves a running recording and stops the engine and the services started for it.",
            InputSchema = CloseSchema,
            ReadOnly = false,
            OpenWorld = true,
            Call = async (args, _) =>
                Tools.TextResult(
                    (await host.CloseAsync("closed by the agent", String(args, "session")).ConfigureAwait(false)).Text
                ),
        };
    }

    private static McpToolSpec Redacting(SessionHost host, McpToolSpec spec)
    {
        return new McpToolSpec
        {
            Name = spec.Name,
            Description = spec.Description,
            InputSchema = spec.InputSchema,
            ReadOnly = spec.ReadOnly,
            OpenWorld = spec.OpenWorld,
            Call = async (args, token) =>
            {
                CallToolResult result;
                try
                {
                    result = await spec.Call(args, token).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // A failure becomes a result the agent can react to, never a protocol error, and is redacted the same way.
                catch (Exception cause)
#pragma warning restore CA1031
                {
                    result = Tools.ErrorResult(cause);
                }

                return Tools.RedactResult(result, host.Redact);
            },
        };
    }

    private static EngineRef? ReadEngine(JsonElement args)
    {
        if (!args.TryGetProperty("engine", out var engine))
        {
            return null;
        }

        if (engine.ValueKind == JsonValueKind.String)
        {
            return new EngineRef(engine.GetString()!);
        }

        return new EngineRef(
            engine.GetProperty("package").GetString()!,
            String(engine, "export"),
            engine.TryGetProperty("options", out var options) ? options.Clone() : null
        );
    }

    private static string? String(JsonElement args, string name) =>
        args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
