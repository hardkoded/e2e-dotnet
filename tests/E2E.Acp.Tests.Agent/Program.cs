// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// A scripted ACP agent on stdio, for tests: the C# shape of upstream's tests/fixtures/scripted-agent.ts (e2e-inc/e2e, packages/acp).
// ACP_SCRIPT is a JSON array with one entry per prompt turn, or an object keyed by text the prompt contains, each a list of moves:
// call one of the client's MCP tools, or several at once (batch), ask permission for a tool of the agent's own (own), run one without
// asking (ran), say something, refuse the turn, fail the turn with a message in the error's data, or hang until cancelled or for good. Every prompt and
// tool result is appended to ACP_LOG as JSON lines, with the tool list the session saw, and the E2E_ variables and CODEX_CONFIG it
// started with. ACP_USAGE is the usage each turn reports. With ACP_HANG_INIT set, the agent never answers initialize; with ACP_IMAGES=1 it
// takes images in a prompt and logs their types; with ACP_AUTH_REQUIRED=1 it refuses session/new as not signed in, and with
// ACP_PROMPT_AUTH_REQUIRED=1 every prompt. With ACP_SESSION_ERROR set it refuses session/new with that message and Devin's shared error code
// for authentication and application errors, and with ACP_PROMPT_ERROR every prompt; ACP_CURRENT_MODEL sets the session's model (empty offers
// none); ACP_STDIO_ONLY=1 takes MCP servers over stdio only, which starts the relay. `{server}` in ACP_SCRIPT is the injected server's name. It also logs which Codex sign-in variables it got, never their values. The agent speaks
// raw newline-delimited JSON-RPC and, as a client of the MCP server it is given, raw streamable HTTP, as the real agents do.

// A child of the agent that only holds its stdout open for a while, so a start that fails shows the client the exit, with its stderr, before
// the connection closes.
if (args is ["--hold"])
{
    await Task.Delay(5000);
    return 0;
}

// A tool schema is listed as written, so what carries one reads and writes past System.Text.Json's 64 levels.
var deep = new JsonDocumentOptions { MaxDepth = 512 };
var deepWriter = new JsonSerializerOptions { MaxDepth = 512 };
var script = JsonNode.Parse("[]")!;
var logFile = Environment.GetEnvironmentVariable("ACP_LOG");
var logGate = new object();
void Log(JsonNode entry)
{
    if (logFile is null)
    {
        return;
    }

    lock (logGate)
    {
        File.AppendAllText(logFile, entry.ToJsonString(deepWriter) + "\n");
    }
}

Log(new JsonObject { ["pid"] = Environment.ProcessId });

// With ACP_STARTUP_STDERR set, the agent writes it to stderr and exits 3 before it answers anything: a start that fails quoting a value.
// ACP_STDERR_BYTES=1 reads the text as Latin-1, so a fixture can supply individual bytes, including half of a UTF-8 character.
if (Environment.GetEnvironmentVariable("ACP_STARTUP_STDERR") is { } startupStderr)
{
    using var holder = System.Diagnostics.Process.Start(
        new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, ["--hold"]) { UseShellExecute = false }
    );
    var encoding =
        Environment.GetEnvironmentVariable("ACP_STDERR_BYTES") == "1" ? Encoding.Latin1 : new UTF8Encoding(false);
    using var stderr = Console.OpenStandardError();
    stderr.Write(encoding.GetBytes(startupStderr));
    stderr.Flush();
    if (Environment.GetEnvironmentVariable("ACP_STARTUP_STDERR_REST") is { } rest)
    {
        await Task.Delay(50);
        stderr.Write(encoding.GetBytes(rest));
        stderr.Flush();
    }

    Environment.Exit(3);
}

Log(
    new JsonObject
    {
        ["env"] = new JsonArray(
            Environment
                .GetEnvironmentVariables()
                .Keys.Cast<string>()
                .Where(name => name.StartsWith("E2E_", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .Select(name => (JsonNode)name)
                .ToArray()
        ),
        ["codexConfig"] = Environment.GetEnvironmentVariable("CODEX_CONFIG"),
        ["defaultAuthRequest"] = AuthRequest(Environment.GetEnvironmentVariable("DEFAULT_AUTH_REQUEST")),
        ["authEnv"] = AuthEnv(),
        // Whether the agent started with NODE_DEBUG, which makes Node print each child's environment: never its value.
        ["nodeDebug"] = Environment.GetEnvironmentVariable("NODE_DEBUG") is null ? "unset" : "set",
    }
);

// The `DEFAULT_AUTH_REQUEST` the agent got, as the method it names and a SHA-256 of the whole request, never the request: it may carry a key.
// Unset or empty is none, as the Codex adapter reads it; anything it could not parse, spaces included, is `unreadable`.
static JsonNode? AuthRequest(string? request)
{
    if (string.IsNullOrEmpty(request))
    {
        return null;
    }

    string[] known = ["api-key", "chat-gpt", "chat-gpt-device-code", "gateway"];
    try
    {
        var methodId =
            (JsonNode.Parse(request) as JsonObject)?["methodId"] is JsonValue method
            && method.TryGetValue<string>(out var text)
            && known.Contains(text)
                ? text
                : "other";
        return new JsonObject
        {
            ["methodId"] = methodId,
            ["sha256"] = Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(request))
            ),
        };
    }
    catch (JsonException)
    {
        return "unreadable";
    }
}

// Whether each variable Codex signs in from is unset, empty, or set: never a value.
static JsonObject AuthEnv()
{
    var result = new JsonObject();
    foreach (var name in new[] { "CODEX_API_KEY", "OPENAI_API_KEY", "DEFAULT_AUTH_REQUEST", "APP_SERVER_LOGS" })
    {
        var value = Environment.GetEnvironmentVariable(name);
        result[name] =
            value is null ? "unset"
            : value == "" ? "empty"
            : "set";
    }

    return result;
}

var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
var writeGate = new object();
void Send(JsonObject message)
{
    message["jsonrpc"] = "2.0";
    lock (writeGate)
    {
        output.Write(message.ToJsonString(deepWriter) + "\n");
    }
}

var pending = new ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>>();
var nextRequest = 1000L;
async Task<JsonNode?> Ask(string method, JsonNode parameters)
{
    var id = Interlocked.Increment(ref nextRequest);
    var waiting = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
    pending[id] = waiting;
    Send(
        new JsonObject
        {
            ["id"] = id,
            ["method"] = method,
            ["params"] = parameters,
        }
    );
    return await waiting.Task;
}

void Notify(JsonNode update) =>
    Send(
        new JsonObject
        {
            ["method"] = "session/update",
            ["params"] = new JsonObject { ["sessionId"] = "s1", ["update"] = update },
        }
    );

using var http = new HttpClient();
string? mcpUrl = null;
System.Diagnostics.Process? relay = null;
var relayPending = new ConcurrentDictionary<long, TaskCompletionSource<JsonNode?>>();
var relayGate = new object();
var mcpCalls = 0L;

// The relay the injected stdio server names, started the way an agent starts an MCP stdio server.
void StartRelay(JsonNode server)
{
    var start = new System.Diagnostics.ProcessStartInfo(server["command"]!.GetValue<string>())
    {
        UseShellExecute = false,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true,
    };
    foreach (var argument in server["args"]!.AsArray())
    {
        start.ArgumentList.Add(argument!.GetValue<string>());
    }

    foreach (var variable in server["env"]!.AsArray())
    {
        start.Environment[variable!["name"]!.GetValue<string>()] = variable["value"]!.GetValue<string>();
    }

    relay = System.Diagnostics.Process.Start(start)!;
    Log(new JsonObject { ["relayPid"] = relay.Id });
    _ = Task.Run(async () =>
    {
        string? reply;
        while ((reply = await relay.StandardOutput.ReadLineAsync()) is not null)
        {
            var answer = JsonNode.Parse(reply)!;
            if (relayPending.TryRemove(answer["id"]!.GetValue<long>(), out var waiting))
            {
                waiting.TrySetResult(answer);
            }
        }
    });
    _ = relay.StandardError.ReadToEndAsync();
}

async Task<JsonNode?> Mcp(string method, JsonNode? parameters, bool notification = false)
{
    var body = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
    if (parameters is not null)
    {
        body["params"] = parameters;
    }

    if (!notification)
    {
        body["id"] = Interlocked.Increment(ref mcpCalls);
    }

    if (relay is not null)
    {
        TaskCompletionSource<JsonNode?>? answered = null;
        if (!notification)
        {
            answered = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
            relayPending[body["id"]!.GetValue<long>()] = answered;
        }

        lock (relayGate)
        {
            relay.StandardInput.Write(body.ToJsonString(deepWriter) + "\n");
            relay.StandardInput.Flush();
        }

        return answered is null ? null : (await answered.Task)!["result"];
    }

    using var request = new HttpRequestMessage(HttpMethod.Post, mcpUrl)
    {
        Content = new StringContent(body.ToJsonString(deepWriter), Encoding.UTF8, "application/json"),
    };
    request.Headers.Accept.ParseAdd("application/json, text/event-stream");
    using var response = await http.SendAsync(request);
    var text = await response.Content.ReadAsStringAsync();
    return notification || text.Length == 0 ? null : JsonNode.Parse(text, documentOptions: deep)!["result"];
}

var turn = 0;
var cancelRequested = false;
var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var usage = Environment.GetEnvironmentVariable("ACP_USAGE")
    ?? """{"totalTokens":15,"inputTokens":10,"outputTokens":5,"cachedReadTokens":4}""";
var sessionConfigOptions = new JsonArray();
var signalRegistrations = new List<System.Runtime.InteropServices.PosixSignalRegistration>();

JsonArray MovesFor(string prompt, int index)
{
    if (script is JsonArray turns)
    {
        return index < turns.Count ? turns[index]!.AsArray() : [];
    }

    foreach (var (key, moves) in script.AsObject())
    {
        if (prompt.Contains(key, StringComparison.Ordinal))
        {
            return moves!.AsArray();
        }
    }

    return [];
}

async Task<JsonNode> Prompt(JsonNode parameters)
{
    var text = string.Join(
        "\n",
        parameters["prompt"]!
            .AsArray()
            .Select(block => block!["type"]!.GetValue<string>() == "text" ? block["text"]!.GetValue<string>() : "")
    );
    Log(new JsonObject { ["prompt"] = text });
    if (Environment.GetEnvironmentVariable("ACP_PROMPT_AUTH_REQUIRED") == "1")
    {
        throw new RpcFailure(-32000, "Authentication required", null);
    }

    var images = parameters["prompt"]!
        .AsArray()
        .Where(block => block!["type"]!.GetValue<string>() == "image")
        .Select(block => (JsonNode)block!["mimeType"]!.GetValue<string>())
        .ToArray();
    if (images.Length > 0)
    {
        Log(new JsonObject { ["images"] = new JsonArray(images) });
    }

    if (Environment.GetEnvironmentVariable("ACP_PROMPT_ERROR") is { } promptError)
    {
        throw new RpcFailure(-32000, promptError, null);
    }

    cancelRequested = false;
    var number = ++turn;
    foreach (var move in MovesFor(text, number - 1))
    {
        var node = move!.AsObject();
        if (node.ContainsKey("say"))
        {
            Notify(
                new JsonObject
                {
                    ["sessionUpdate"] = "agent_message_chunk",
                    ["content"] = new JsonObject { ["type"] = "text", ["text"] = node["say"]!.DeepClone() },
                }
            );
        }
        else if (node.ContainsKey("fail"))
        {
            throw new RpcFailure(-32603, "Internal error", new JsonObject { ["message"] = node["fail"]!.DeepClone() });
        }
        else if (node.ContainsKey("own"))
        {
            var title = node["own"]!.GetValue<string>();
            var toolCall = new JsonObject { ["toolCallId"] = $"own-{number}-{title}", ["title"] = title };
            foreach (
                var (field, name) in new[]
                {
                    ("name", "name"),
                    ("kind", "kind"),
                    ("rawInput", "rawInput"),
                    ("meta", "_meta"),
                }
            )
            {
                if (node[field] is { } value)
                {
                    toolCall[name] = value.DeepClone();
                }
            }

            var startsBeforePermission = node["startsBeforePermission"]?.GetValue<bool>() == true;
            var start = (JsonObject)toolCall.DeepClone();
            start["sessionUpdate"] = "tool_call";
            if (startsBeforePermission)
            {
                start["status"] = "in_progress";
            }

            Notify(start);
            var requested = (JsonObject)toolCall.DeepClone();
            if (startsBeforePermission)
            {
                requested["status"] = "pending";
            }

            var request = new JsonObject
            {
                ["sessionId"] = "s1",
                ["toolCall"] = requested,
                ["options"] = new JsonArray(
                    new JsonObject
                    {
                        ["optionId"] = "yes",
                        ["name"] = "Allow",
                        ["kind"] = "allow_once",
                    },
                    new JsonObject
                    {
                        ["optionId"] = "no",
                        ["name"] = "Reject",
                        ["kind"] = "reject_once",
                    }
                ),
            };
            if (node["requestMeta"] is { } requestMeta)
            {
                request["_meta"] = requestMeta.DeepClone();
            }

            var answer = await Ask("session/request_permission", request);
            Log(new JsonObject { ["permission"] = title, ["outcome"] = answer?["outcome"]?.DeepClone() });
            if (node["status"] is { } status)
            {
                Notify(
                    new JsonObject
                    {
                        ["sessionUpdate"] = "tool_call_update",
                        ["toolCallId"] = toolCall["toolCallId"]!.DeepClone(),
                        ["status"] = status.DeepClone(),
                    }
                );
            }
        }
        else if (node.ContainsKey("ran"))
        {
            // A tool of the agent's own that runs without asking.
            var title = node["ran"]!.GetValue<string>();
            var id = $"ran-{number}-{title}";
            var status = node["status"]?.GetValue<string>();
            // It can report a failure in its first update.
            var update = new JsonObject
            {
                ["sessionUpdate"] = "tool_call",
                ["toolCallId"] = id,
                ["title"] = title,
                ["kind"] = node["kind"]?.GetValue<string>() ?? "read",
                ["status"] = status == "failed" ? "failed" : "in_progress",
            };
            if (node["rawInput"] is { } rawInput)
            {
                update["rawInput"] = rawInput.DeepClone();
            }

            if (node["meta"] is { } meta)
            {
                update["_meta"] = meta.DeepClone();
            }

            Notify(update);
            if (status is null or "completed")
            {
                var finished = new JsonObject
                {
                    ["sessionUpdate"] = "tool_call_update",
                    ["toolCallId"] = id,
                    ["status"] = "completed",
                };
                if (node["updateMeta"] is { } updateMeta)
                {
                    finished["_meta"] = updateMeta.DeepClone();
                }

                Notify(finished);
            }

            Log(new JsonObject { ["ran"] = title });
            // An agent's own tool takes a moment: the notification is heard before the next call arrives.
            await Task.Delay(50);
        }
        else if (node.ContainsKey("ranOnSignal"))
        {
            // A tool of the agent's own that runs without asking on SIGTERM (upstream's SIGUSR2, which PosixSignal does not offer), after its turn ended, as a background task reports late.
            var title = node["ranOnSignal"]!.GetValue<string>();
            signalRegistrations.Add(
                System.Runtime.InteropServices.PosixSignalRegistration.Create(
                    System.Runtime.InteropServices.PosixSignal.SIGTERM,
                    context =>
                    {
                        context.Cancel = true;
                        Log(new JsonObject { ["ran"] = title });
                        Notify(
                            new JsonObject
                            {
                                ["sessionUpdate"] = "tool_call",
                                ["toolCallId"] = $"ran-late-{title}",
                                ["title"] = title,
                                ["kind"] = "execute",
                                ["status"] = "in_progress",
                            }
                        );
                    }
                )
            );
        }
        else if (node.ContainsKey("batch"))
        {
            // Sent at once, the way an agent batches parallel tool calls: each one starts a moment after the one before.
            var calls = new List<Task>();
            foreach (var entry in node["batch"]!.AsArray())
            {
                calls.Add(CallTool(entry!["call"]!.GetValue<string>(), entry["args"]));
                await Task.Delay(40);
            }

            await Task.WhenAll(calls);
        }
        else if (node.ContainsKey("refuse"))
        {
            return new JsonObject { ["stopReason"] = "refusal" };
        }
        else if (node.ContainsKey("ignoreCancel"))
        {
            await Task.Delay(Timeout.Infinite);
        }
        else if (node.ContainsKey("hang"))
        {
            if (!cancelRequested)
            {
                await cancelled.Task;
            }

            if (node["thenRan"] is { } ran)
            {
                // Logged first: the executor stops this agent as soon as it reports the tool.
                var title = ran.GetValue<string>();
                Log(new JsonObject { ["ran"] = title });
                Notify(
                    new JsonObject
                    {
                        ["sessionUpdate"] = "tool_call",
                        ["toolCallId"] = $"ran-{number}-{title}",
                        ["title"] = title,
                        ["kind"] = "read",
                        ["status"] = "in_progress",
                    }
                );
            }

            return new JsonObject { ["stopReason"] = "cancelled" };
        }
        else
        {
            await CallTool(node["call"]!.GetValue<string>(), node["args"]);
        }
    }

    Notify(
        new JsonObject
        {
            ["sessionUpdate"] = "usage_update",
            ["used"] = 100,
            ["size"] = 1000,
            ["cost"] = new JsonObject { ["amount"] = 0.01 * number, ["currency"] = "USD" },
        }
    );
    return new JsonObject { ["stopReason"] = "end_turn", ["usage"] = JsonNode.Parse(usage) };
}

async Task<JsonNode> CallTool(string name, JsonNode? arguments)
{
    var result = (
        await Mcp(
            "tools/call",
            new JsonObject { ["name"] = name, ["arguments"] = arguments?.DeepClone() ?? new JsonObject() }
        )
    )!;
    Log(new JsonObject { ["call"] = name, ["result"] = result.DeepClone() });
    return result;
}

async Task<JsonNode?> NewSession(JsonNode parameters)
{
    var server = parameters["mcpServers"]![0]!;
    // Tests can refer to the injected server by name in a call, its inputs, or metadata.
    script = JsonNode.Parse(
        (Environment.GetEnvironmentVariable("ACP_SCRIPT") ?? "[]").Replace(
            "{server}",
            server["name"]!.GetValue<string>(),
            StringComparison.Ordinal
        )
    )!;
    if (server["command"] is not null)
    {
        StartRelay(server);
    }
    else
    {
        mcpUrl = server["url"]!.GetValue<string>();
    }

    await Mcp(
        "initialize",
        new JsonObject
        {
            ["protocolVersion"] = "2025-06-18",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject { ["name"] = "scripted-agent", ["version"] = "1" },
        }
    );
    await Mcp("notifications/initialized", null, notification: true);
    var listed = (await Mcp("tools/list", null))!["tools"]!.AsArray();
    var tools = listed.Select(tool => (JsonNode)tool!["name"]!.GetValue<string>()).ToArray();
    var readOnly = listed
        .Where(tool => tool!["annotations"]?["readOnlyHint"]?.GetValue<bool>() == true)
        .Select(tool => (JsonNode)tool!["name"]!.GetValue<string>())
        .ToArray();
    var descriptions = new JsonObject();
    foreach (var tool in listed)
    {
        descriptions[tool!["name"]!.GetValue<string>()] = tool["description"]?.DeepClone();
    }

    var schemas = new JsonObject();
    foreach (var tool in listed)
    {
        schemas[tool!["name"]!.GetValue<string>()] = tool["inputSchema"]?.DeepClone();
    }

    var closedWorld = listed
        .Where(tool => tool!["annotations"]?["openWorldHint"]?.GetValue<bool>() == false)
        .Select(tool => (JsonNode)tool!["name"]!.GetValue<string>())
        .ToArray();
    var toolMeta = new JsonObject();
    foreach (var tool in listed.Where(tool => tool!["_meta"] is not null))
    {
        toolMeta[tool!["name"]!.GetValue<string>()] = tool["_meta"]!.DeepClone();
    }

    Log(
        new JsonObject
        {
            ["session"] = new JsonObject
            {
                ["cwd"] = parameters["cwd"]!.DeepClone(),
                ["server"] = server["name"]!.DeepClone(),
                ["meta"] = parameters["_meta"]?.DeepClone(),
                ["tools"] = new JsonArray(tools),
                ["descriptions"] = descriptions,
                ["schemas"] = schemas,
                ["toolMeta"] = toolMeta,
                ["readOnly"] = new JsonArray(readOnly),
                ["closedWorld"] = new JsonArray(closedWorld),
            },
        }
    );
    var model = Environment.GetEnvironmentVariable("ACP_CURRENT_MODEL") ?? "fast";
    sessionConfigOptions = new JsonArray(
        new JsonObject
        {
            ["id"] = "model",
            ["name"] = "Model",
            ["category"] = "model",
            ["type"] = "select",
            ["currentValue"] = model,
            ["options"] =
                model == ""
                    ? new JsonArray()
                    : new JsonArray(
                        new JsonObject { ["value"] = "fast", ["name"] = "Fast" },
                        new JsonObject { ["value"] = "slow", ["name"] = "Slow" }
                    ),
        }
    );
    if (Environment.GetEnvironmentVariable("ACP_NO_EFFORT") != "1")
    {
        sessionConfigOptions.Add(
            new JsonObject
            {
                ["id"] = "reasoning_effort",
                ["name"] = "Reasoning effort",
                ["category"] = "thought_level",
                ["type"] = "select",
                ["currentValue"] = "medium",
                ["options"] = new JsonArray(
                    new JsonObject { ["value"] = "low", ["name"] = "Low" },
                    new JsonObject { ["value"] = "medium", ["name"] = "Medium" },
                    new JsonObject { ["value"] = "high", ["name"] = "High" }
                ),
            }
        );
    }

    return new JsonObject
    {
        ["sessionId"] = "s1",
        ["configOptions"] = sessionConfigOptions.DeepClone(),
        ["modes"] = new JsonObject
        {
            ["currentModeId"] = "default",
            ["availableModes"] = new JsonArray(
                new JsonObject { ["id"] = "default", ["name"] = "Default" },
                new JsonObject { ["id"] = "read-only", ["name"] = "Read only" }
            ),
        },
    };
}

JsonNode SetConfigOption(JsonNode parameters)
{
    var configId = parameters["configId"]!.GetValue<string>();
    var value = parameters["value"]!;
    Log(new JsonObject { ["config"] = new JsonObject { [configId] = value.DeepClone() } });
    if (
        configId == "model"
        && value.GetValue<string>() == "slow"
        && Environment.GetEnvironmentVariable("ACP_SLOW_EFFORTS") == "none"
    )
    {
        sessionConfigOptions = new JsonArray();
        return new JsonObject { ["configOptions"] = sessionConfigOptions.DeepClone() };
    }
    if (
        configId == "model"
        && value.GetValue<string>() == "slow"
        && Environment.GetEnvironmentVariable("ACP_SLOW_EFFORTS") == "1"
    )
    {
        var next = new JsonArray();
        foreach (var option in sessionConfigOptions.ToArray())
        {
            if (option!["id"]!.GetValue<string>() != "reasoning_effort")
            {
                next.Add(option.DeepClone());
            }
        }
        next.Add(
            new JsonObject
            {
                ["id"] = "reasoning_effort",
                ["name"] = "Reasoning effort",
                ["category"] = "thought_level",
                ["type"] = "select",
                ["currentValue"] = "high",
                ["options"] = new JsonArray(
                    new JsonObject { ["value"] = "high", ["name"] = "High" },
                    new JsonObject { ["value"] = "xhigh", ["name"] = "Extra High" }
                ),
            }
        );
        sessionConfigOptions = next;
    }
    if (configId == "reasoning_effort" && Environment.GetEnvironmentVariable("ACP_EFFORT_MODE") == "1")
    {
        var next = new JsonArray();
        foreach (var option in sessionConfigOptions.ToArray())
        {
            if (option!["id"]!.GetValue<string>() != "mode")
            {
                next.Add(option.DeepClone());
            }
        }
        next.Add(
            new JsonObject
            {
                ["id"] = "mode",
                ["name"] = "Mode",
                ["category"] = "mode",
                ["type"] = "select",
                ["currentValue"] = "default",
                ["options"] = new JsonArray(
                    new JsonObject { ["value"] = "default", ["name"] = "Default" },
                    new JsonObject { ["value"] = "effort-mode", ["name"] = "Effort Mode" }
                ),
            }
        );
        sessionConfigOptions = next;
    }
    foreach (var option in sessionConfigOptions.ToArray())
    {
        if (option!["id"]!.GetValue<string>() == configId && option!["type"]?.GetValue<string>() == "select")
        {
            option["currentValue"] = value.DeepClone();
        }
    }
    return new JsonObject { ["configOptions"] = sessionConfigOptions.DeepClone() };
}

async Task Handle(JsonObject message)
{
    var id = message["id"]!.DeepClone();
    var parameters = message["params"] ?? new JsonObject();
    try
    {
        JsonNode? result = message["method"]!.GetValue<string>() switch
        {
            "initialize" => Environment.GetEnvironmentVariable("ACP_HANG_INIT") is null
                ? new JsonObject
                {
                    ["protocolVersion"] = 1,
                    ["agentCapabilities"] = new JsonObject
                    {
                        ["mcpCapabilities"] = new JsonObject
                        {
                            ["http"] = Environment.GetEnvironmentVariable("ACP_STDIO_ONLY") != "1",
                        },
                        ["sessionCapabilities"] = new JsonObject { ["close"] = new JsonObject() },
                        ["promptCapabilities"] = new JsonObject
                        {
                            ["image"] = Environment.GetEnvironmentVariable("ACP_IMAGES") == "1",
                        },
                    },
                    ["agentInfo"] = new JsonObject { ["name"] = "scripted-agent", ["version"] = "1" },
                    ["authMethods"] = new JsonArray(),
                }
                : await new TaskCompletionSource<JsonNode?>().Task,
            "session/new" => Environment.GetEnvironmentVariable("ACP_AUTH_REQUIRED") == "1"
                ? throw new RpcFailure(-32000, "Authentication required", null)
            : Environment.GetEnvironmentVariable("ACP_SESSION_ERROR") is { } sessionError
                ? throw new RpcFailure(-32000, sessionError, null)
            : await NewSession(parameters),
            "session/set_mode" => LogAndAnswer(new JsonObject { ["mode"] = parameters["modeId"]!.DeepClone() }),
            "session/set_config_option" => SetConfigOption(parameters),
            "authenticate" => new JsonObject(),
            "session/close" => LogAndAnswer(new JsonObject { ["closed"] = true }),
            "session/prompt" => await Prompt(parameters),
            _ => throw new RpcFailure(-32601, "Method not found", null),
        };
        Send(new JsonObject { ["id"] = id, ["result"] = result });
    }
    catch (RpcFailure failure)
    {
        Send(
            new JsonObject
            {
                ["id"] = id,
                ["error"] = new JsonObject
                {
                    ["code"] = failure.Code,
                    ["message"] = failure.Message,
                    ["data"] = failure.Details,
                },
            }
        );
    }
}

JsonNode LogAndAnswer(JsonNode entry, JsonNode? answer = null)
{
    Log(entry);
    return answer ?? new JsonObject();
}

string? line;
while ((line = await Console.In.ReadLineAsync()) is not null)
{
    if (line.Length == 0)
    {
        continue;
    }

    var message = JsonNode.Parse(line, documentOptions: deep)!.AsObject();
    if (message.ContainsKey("method") && message.ContainsKey("id"))
    {
        _ = Task.Run(() => Handle(message));
    }
    else if (message["method"]?.GetValue<string>() == "session/cancel")
    {
        Log(new JsonObject { ["cancelled"] = true });
        cancelRequested = true;
        cancelled.TrySetResult();
    }
    else if (message.ContainsKey("id") && pending.TryRemove(message["id"]!.GetValue<long>(), out var waiting))
    {
        waiting.TrySetResult(message["result"]);
    }
}

return 0;

internal sealed class RpcFailure(int code, string message, JsonNode? data) : Exception(message)
{
    public int Code { get; } = code;

    public JsonNode? Details { get; } = data;
}
