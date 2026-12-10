// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>
/// Ports <c>describe('agent presets')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c> (0410fc9c). Upstream installs its scripted
/// agent under an adapter's package name; here the adapter is a one-line Node script that starts the scripted agent, since the presets run an
/// adapter with <c>node</c>. The tests change the working directory, as a config loaded from a project does.
/// </summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AgentPresetsTests : PresetsTestBase
{
    [Fact]
    public void Refuses_a_preset_whose_adapter_the_project_has_not_installed()
    {
        var directory = Project();

        var claude = Assert.Throws<ConfigurationException>(() => InProject(directory, () => AcpExecutor.ClaudeCode()));
        var codex = Assert.Throws<ConfigurationException>(() => InProject(directory, () => AcpExecutor.Codex()));

        Assert.Equal("INVALID_CONFIG", claude.Code);
        Assert.Contains(
            "npm install -D @agentclientprotocol/claude-agent-acp",
            claude.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("npm install -D @agentclientprotocol/codex-acp", codex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Finds_the_adapter_where_Yarn_Plug_n_Play_keeps_it_with_no_node_modules_to_walk()
    {
        const string name = "@agentclientprotocol/claude-agent-acp";
        var store = Path.Combine(Project(name), "node_modules", name);
        var directory = Project();
        File.WriteAllText(
            Path.Combine(directory, ".pnp.cjs"),
            $$"""
            require('node:module').findPnpApi = (from) => ({
              resolveToUnqualified: (request, issuer) => {
                if (request === {{JsonSerializer.Serialize(
                name
            )}} && issuer === from && from.startsWith({{JsonSerializer.Serialize(
                directory
            )}})) return {{JsonSerializer.Serialize(store)}};
                throw new Error(`${request} is not a dependency of ${issuer}`);
              },
            });
            """
        );
        var log = Path.Combine(directory, "agent.jsonl");

        var executor = InProject(directory, () => AcpExecutor.ClaudeCode(new AcpAgentOptions { Env = Script(log) }));
        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        var codex = Assert.Throws<ConfigurationException>(() => InProject(directory, () => AcpExecutor.Codex()));
        Assert.Contains("npm install -D @agentclientprotocol/codex-acp", codex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Starts_Claude_Codes_installed_adapter_with_its_own_tools_settings_and_saved_sessions_off()
    {
        var directory = Project("@agentclientprotocol/claude-agent-acp");
        var log = Path.Combine(directory, "agent.jsonl");
        var executor = InProject(directory, () =>
            AcpExecutor.ClaudeCode(new AcpAgentOptions { Model = "slow", Env = Script(log) })
        );
        Assert.Equal("claude-code", executor.Name);

        var entries = await RunStepAsync(executor, new ScriptedAgent(executor, log));

        var session = Assert.Single(entries, entry => entry.ContainsKey("session"))["session"]!;
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    """{"claudeCode":{"options":{"tools":[],"settingSources":[],"strictMcpConfig":true,"persistSession":false,"allowDangerouslySkipPermissions":false}}}"""
                ),
                session["meta"]
            )
        );
        Assert.Contains(entries, entry => entry["config"]?["model"]?.GetValue<string>() == "slow");
    }

    [Fact]
    public async Task Starts_Codex_read_only_with_its_own_tools_and_the_users_MCP_servers_off()
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        var log = Path.Combine(directory, "agent.jsonl");

        // Stands in for the Codex the adapter runs, which lists the user's MCP servers, and none when it gets a secret.
        var codexBin = OperatingSystem.IsWindows()
            ? Path.Combine(directory, "codex.cmd")
            : Path.Combine(directory, "codex");
        const string servers = """[{"name":"playwright"},{"name":"executor"}]""";
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(
                codexBin,
                $"@echo off\r\nif \"%1 %2 %3\"==\"mcp list --json\" if \"%E2E_SECRET_KEY%\"==\"\" echo {servers}\r\n"
            );
        }
        else
        {
            File.WriteAllText(
                codexBin,
                $"#!/bin/sh\n[ \"$1 $2 $3\" = \"mcp list --json\" ] && [ -z \"$E2E_SECRET_KEY\" ] && echo '{servers}'\n"
            );
            File.SetUnixFileMode(codexBin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var env = Script(log);
        env["CODEX_PATH"] = codexBin;
        env["E2E_SECRET_KEY"] = "sk_test_value";
        var executor = InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Env = env }));

        var entries = await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Contains(entries, entry => entry["mode"]?.GetValue<string>() == "read-only");
        var config = JsonNode.Parse(
            Assert.Single(entries, entry => entry.ContainsKey("codexConfig"))["codexConfig"]!.GetValue<string>()
        )!;
        Assert.Equal("disabled", config["web_search"]!.GetValue<string>());
        string[] off =
        [
            "apps",
            "browser_use",
            "browser_use_external",
            "computer_use",
            "goals",
            "image_generation",
            "multi_agent",
            "multi_agent_v2",
            "plugins",
            "shell_snapshot",
            "shell_snapshot_v2",
            "shell_tool",
            "skill_search",
            "tool_suggest",
            "unified_exec",
            "view_image",
        ];
        var features = config["features"]!.AsObject();
        Assert.Equal(off, features.Select(feature => feature.Key));
        Assert.All(features, feature => Assert.False(feature.Value!.GetValue<bool>(), feature.Key));

        var mcpServers = config["mcp_servers"]!.AsObject();
        Assert.Equal(["playwright", "executor"], mcpServers.Select(server => server.Key));
        Assert.All(mcpServers, server => Assert.False(server.Value!["enabled"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Disables_CODEX_FEATURES_OFF_when_listing_Codex_MCP_servers_so_plugin_servers_are_omitted()
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        var fakeCodex = Path.Combine(directory, "node_modules", "@openai", "codex");
        Directory.CreateDirectory(Path.Combine(fakeCodex, "bin"));
        File.WriteAllText(
            Path.Combine(fakeCodex, "package.json"),
            JsonSerializer.Serialize(new { name = "@openai/codex", type = "module" })
        );
        var argsLog = Path.Combine(directory, "codex-args.json");

        // Mimics Codex's `--disable <feature>` filtering: `codex_app` only exists when `plugins` stays enabled.
        File.WriteAllText(
            Path.Combine(fakeCodex, "bin", "codex.js"),
            $$"""
            import { writeFileSync } from 'node:fs';
            const args = process.argv.slice(2);
            writeFileSync({{JsonSerializer.Serialize(argsLog)}}, JSON.stringify(args));
            const disabled = new Set();
            for (let i = 0; i < args.length; i += 1) {
              if (args[i] === '--disable' && args[i + 1] !== undefined) disabled.add(args[i + 1]);
            }
            const servers = [{ name: 'playwright' }];
            if (!disabled.has('plugins')) servers.push({ name: 'codex_app' });
            process.stdout.write(JSON.stringify(servers));
            """.Replace("args.Length", "args.length", StringComparison.Ordinal)
        );

        var previous = Environment.GetEnvironmentVariable("CODEX_PATH");
        Environment.SetEnvironmentVariable("CODEX_PATH", null);
        try
        {
            var launch = await InProject(directory, () => E2E.Acp.Presets.CodexLaunch(new AcpAgentOptions()))(
                CancellationToken.None
            );

            var config = JsonNode.Parse(launch.Env!["CODEX_CONFIG"])!;
            var recordedArgs = JsonSerializer.Deserialize<string[]>(File.ReadAllText(argsLog))!;
            Assert.Equal(["mcp", "list", "--json"], recordedArgs.Take(3));
            foreach (var feature in config["features"]!.AsObject().Select(entry => entry.Key))
            {
                var flagIndex = Array.IndexOf(recordedArgs, feature);
                Assert.True(flagIndex > 2, feature);
                Assert.Equal("--disable", recordedArgs[flagIndex - 1]);
            }

            var mcpServers = config["mcp_servers"]!.AsObject();
            Assert.Equal(["playwright"], mcpServers.Select(server => server.Key));
            Assert.All(mcpServers, server => Assert.False(server.Value!["enabled"]!.GetValue<bool>()));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CODEX_PATH", previous);
        }
    }

    /// <summary>A Codex executor on the scripted agent, with a stand-in <c>codex</c> that lists no MCP servers, and the log it writes.</summary>
    private (IStepExecutor Executor, string Log) CodexProject(Dictionary<string, string>? env = null)
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        var log = Path.Combine(directory, "agent.jsonl");
        var variables = Script(log);
        variables["CODEX_PATH"] = CodexStub(directory);
        foreach (var (name, value) in env ?? [])
        {
            variables[name] = value;
        }

        return (InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Env = variables })), log);
    }

    /// <summary>What the fixture logs of the <c>DEFAULT_AUTH_REQUEST</c> each Codex session started with, in order.</summary>
    private static List<JsonNode?> AuthRequests(IReadOnlyList<JsonObject> entries) =>
        [
            .. entries
                .Where(entry => entry.ContainsKey("defaultAuthRequest"))
                .Select(entry => entry["defaultAuthRequest"]),
        ];

    /// <summary>How the fixture logs <paramref name="request"/>: its method and a SHA-256 of the exact text, so a test can compare without the fixture logging it.</summary>
    private static JsonNode Logged(string request) =>
        new JsonObject
        {
            ["methodId"] = (JsonNode.Parse(request) as JsonObject)?["methodId"]?.DeepClone(),
            ["sha256"] = Convert.ToHexStringLower(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request))
            ),
        };

    /// <summary>The <c>DEFAULT_AUTH_REQUEST</c> one Codex step started with, as the fixture logs it, given the variables in <paramref name="env"/>.</summary>
    private async Task<JsonNode?> CodexAuthRequestAsync(Dictionary<string, string> env)
    {
        var (executor, log) = CodexProject(env);
        return AuthRequests(await RunStepAsync(executor, new ScriptedAgent(executor, log)))[^1];
    }

    private static bool Same(JsonNode? expected, JsonNode? actual) => JsonNode.DeepEquals(expected, actual);

    /// <summary>No key, auth request, or adapter log from the developer's shell.</summary>
    private void CleanAuthEnv()
    {
        foreach (var name in new[] { "CODEX_API_KEY", "OPENAI_API_KEY", "DEFAULT_AUTH_REQUEST", "APP_SERVER_LOGS" })
        {
            Stub(name, null);
        }
    }

    /// <summary>The request the preset sends: the method alone, never the key.</summary>
    private static JsonNode ApiKeyLogin => Logged("""{"methodId":"api-key"}""");

    [Fact]
    public async Task Registers_the_key_from_a_custom_Codex_API_key_request_while_preserving_its_exact_text()
    {
        CleanAuthEnv();
        var key = Guid.NewGuid().ToString();
        var request = JsonSerializer.Serialize(
            new { methodId = "api-key", _meta = new Dictionary<string, object> { ["api-key"] = new { apiKey = key } } },
            new JsonSerializerOptions { WriteIndented = true }
        );
        Stub("DEFAULT_AUTH_REQUEST", request);

        Assert.True(Same(Logged(request), await CodexAuthRequestAsync([])));
        Assert.Equal("<secret:codex.api-key>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Leaves_validation_of_malformed_authentication_JSON_to_the_Codex_adapter()
    {
        CleanAuthEnv();
        var (_, log) = CodexProject();
        var directory = Path.GetDirectoryName(log)!;
        const string request = "{";

        var launch = await InProject(directory, () => E2E.Acp.Presets.CodexLaunch(
                new AcpAgentOptions
                {
                    Env = new Dictionary<string, string>
                    {
                        ["CODEX_PATH"] = CodexStub(directory),
                        ["DEFAULT_AUTH_REQUEST"] = request,
                    },
                }
            ))(CancellationToken.None);

        Assert.Equal(request, launch.Env!["DEFAULT_AUTH_REQUEST"]);
    }

    [Fact]
    public async Task Names_the_effective_Codex_sign_in_setting_after_adapter_logging_is_disabled()
    {
        CleanAuthEnv();
        var (_, log) = CodexProject();
        var directory = Path.GetDirectoryName(log)!;
        var env = new Dictionary<string, string>
        {
            ["CODEX_PATH"] = CodexStub(directory),
            ["APP_SERVER_LOGS"] = "/tmp/codex-logs",
            ["CODEX_API_KEY"] = "fixture-codex",
            ["OPENAI_API_KEY"] = "fixture-openai",
        };

        var withKey = await InProject(directory, () => E2E.Acp.Presets.CodexLaunch(new AcpAgentOptions { Env = env }))(
            CancellationToken.None
        );
        var withRequest = await InProject(directory, () =>
            E2E.Acp.Presets.CodexLaunch(
                new AcpAgentOptions
                {
                    Env = new Dictionary<string, string>(env)
                    {
                        ["DEFAULT_AUTH_REQUEST"] = """{"methodId":"chat-gpt"}""",
                    },
                }
            )
        )(CancellationToken.None);

        Assert.Contains(
            "unset APP_SERVER_LOGS and set a working CODEX_API_KEY",
            withKey.LoginRefused,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "unset APP_SERVER_LOGS and fix DEFAULT_AUTH_REQUEST",
            withRequest.LoginRefused,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Signs_Codex_in_with_an_API_key_from_its_env_or_the_process_environment_sending_the_method_alone()
    {
        CleanAuthEnv();

        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync(new() { ["CODEX_API_KEY"] = "sk-test-codex" })));
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync(new() { ["OPENAI_API_KEY"] = "sk-test-openai" })));
        Stub("OPENAI_API_KEY", "sk-test-process");
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync([])));
    }

    [Fact]
    public async Task Leaves_Codex_to_its_own_login_without_a_key_and_reads_a_blank_auth_request_as_none()
    {
        CleanAuthEnv();

        Assert.Null(await CodexAuthRequestAsync([]));
        Stub("OPENAI_API_KEY", " ");
        Assert.Null(await CodexAuthRequestAsync(new() { ["CODEX_API_KEY"] = "" }));
        // The adapter cannot parse a request of spaces and exits, so it gets none.
        Stub("DEFAULT_AUTH_REQUEST", "   ");
        Assert.Null(await CodexAuthRequestAsync([]));
        Assert.Null(await CodexAuthRequestAsync(new() { ["DEFAULT_AUTH_REQUEST"] = " " }));
        Stub("OPENAI_API_KEY", "sk-test-process");
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync([])));
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync(new() { ["DEFAULT_AUTH_REQUEST"] = "" })));
    }

    [Fact]
    public async Task Passes_an_auth_request_from_the_config_else_the_environment_unchanged_over_a_key()
    {
        CleanAuthEnv();
        const string fromConfig = """{"methodId":"api-key","_meta":{"api-key":{"apiKey":"sk-test-config-meta"}}}""";
        const string fromProcess = """{"methodId":"chat-gpt","_meta":{"source":"process"}}""";
        Stub("OPENAI_API_KEY", "sk-test-process");
        Stub("DEFAULT_AUTH_REQUEST", fromProcess);

        Assert.True(
            Same(
                Logged(fromConfig),
                await CodexAuthRequestAsync(
                    new() { ["CODEX_API_KEY"] = "sk-test-codex", ["DEFAULT_AUTH_REQUEST"] = fromConfig }
                )
            )
        );
        Assert.True(
            Same(Logged(fromProcess), await CodexAuthRequestAsync(new() { ["CODEX_API_KEY"] = "sk-test-codex" }))
        );
        // The config's own values replace the environment's, blank ones too, so a config can keep a key or request from Codex.
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync(new() { ["DEFAULT_AUTH_REQUEST"] = "" })));
        Assert.Null(await CodexAuthRequestAsync(new() { ["DEFAULT_AUTH_REQUEST"] = "  ", ["OPENAI_API_KEY"] = "" }));
        Stub("DEFAULT_AUTH_REQUEST", null);
        Assert.Null(await CodexAuthRequestAsync(new() { ["OPENAI_API_KEY"] = " " }));
    }

    [Fact]
    public async Task Reads_the_auth_request_again_for_each_session_of_one_executor()
    {
        CleanAuthEnv();
        Stub("OPENAI_API_KEY", "sk-test-process");
        var (executor, log) = CodexProject();
        await RunStepAsync(executor, new ScriptedAgent(executor, log));
        const string gateway = """{"methodId":"gateway"}""";
        Stub("DEFAULT_AUTH_REQUEST", gateway);

        var requests = AuthRequests(await RunStepAsync(executor, new ScriptedAgent(executor, log)));

        Assert.Equal(2, requests.Count);
        Assert.True(Same(ApiKeyLogin, requests[0]));
        Assert.True(Same(Logged(gateway), requests[1]));
    }

    [Fact]
    public async Task Passes_Codex_no_sign_in_request_its_own_or_an_explicit_one_while_the_adapter_log_which_would_record_it_is_on()
    {
        CleanAuthEnv();
        Stub("OPENAI_API_KEY", "sk-test-process");
        Stub("APP_SERVER_LOGS", "/tmp/codex-logs");

        Assert.Null(await CodexAuthRequestAsync([]));
        Assert.Null(
            await CodexAuthRequestAsync(new() { ["CODEX_API_KEY"] = "sk-test-codex", ["APP_SERVER_LOGS"] = " " })
        );
        Assert.Null(
            await CodexAuthRequestAsync(
                new()
                {
                    ["DEFAULT_AUTH_REQUEST"] =
                        """{"methodId":"api-key","_meta":{"api-key":{"apiKey":"sk-test-meta"}}}""",
                }
            )
        );
        Stub("OPENAI_API_KEY", null);
        Assert.Null(await CodexAuthRequestAsync(new() { ["DEFAULT_AUTH_REQUEST"] = """{"methodId":"gateway"}""" }));
        Stub("OPENAI_API_KEY", "sk-test-process");
        var (executor, log) = CodexProject(new() { ["ACP_AUTH_REQUIRED"] = "1" });
        Assert.Contains(
            "so e2e passes it no sign-in request: unset APP_SERVER_LOGS, or run `codex login`",
            await StepFailureAsync(executor, log),
            StringComparison.Ordinal
        );
        // The adapter keeps an empty one off, so the key signs in.
        Assert.True(Same(ApiKeyLogin, await CodexAuthRequestAsync(new() { ["APP_SERVER_LOGS"] = "" })));
    }

    [Fact]
    public async Task Starts_Codex_with_every_sign_in_variable_pinned_unset_ones_empty()
    {
        CleanAuthEnv();

        async Task<JsonNode?> AuthEnv(Dictionary<string, string> env)
        {
            var (executor, log) = CodexProject(env);
            return (await RunStepAsync(executor, new ScriptedAgent(executor, log))).First(entry =>
                entry.ContainsKey("authEnv")
            )["authEnv"];
        }

        static JsonNode Expect(string key, string openAi, string request, string logs) =>
            new JsonObject
            {
                ["CODEX_API_KEY"] = key,
                ["OPENAI_API_KEY"] = openAi,
                ["DEFAULT_AUTH_REQUEST"] = request,
                ["APP_SERVER_LOGS"] = logs,
            };

        Assert.True(Same(Expect("empty", "empty", "empty", "empty"), await AuthEnv([])));
        Assert.True(
            Same(Expect("set", "empty", "set", "empty"), await AuthEnv(new() { ["CODEX_API_KEY"] = "sk-test-codex" }))
        );
        Assert.True(
            Same(
                Expect("empty", "set", "empty", "set"),
                await AuthEnv(new() { ["OPENAI_API_KEY"] = "sk-test-openai", ["APP_SERVER_LOGS"] = "/tmp/codex-logs" })
            )
        );
        Assert.True(
            Same(
                Expect("empty", "empty", "set", "empty"),
                await AuthEnv(new() { ["DEFAULT_AUTH_REQUEST"] = """{"methodId":"chat-gpt"}""" })
            )
        );
    }

    [Fact]
    public async Task Keeps_what_one_Codex_launch_decided_when_the_environment_changes_before_the_agent_starts()
    {
        CleanAuthEnv();
        var (_, log) = CodexProject();
        var directory = Path.GetDirectoryName(log)!;
        const string request = """{"methodId":"chat-gpt"}""";
        Stub("DEFAULT_AUTH_REQUEST", request);
        var launch = await InProject(directory, () =>
            E2E.Acp.Presets.CodexLaunch(
                new AcpAgentOptions { Env = new Dictionary<string, string> { ["CODEX_PATH"] = CodexStub(directory) } }
            )
        )(CancellationToken.None);
        Stub("DEFAULT_AUTH_REQUEST", """{"methodId":"gateway"}""");
        Stub("APP_SERVER_LOGS", "/tmp/codex-logs");
        Stub("OPENAI_API_KEY", "sk-test-late");

        Assert.Equal(request, launch.Env!["DEFAULT_AUTH_REQUEST"]);
        Assert.Equal("", launch.Env["APP_SERVER_LOGS"]);
        Assert.Equal("", launch.Env["OPENAI_API_KEY"]);
        Assert.Equal("", launch.Env["CODEX_API_KEY"]);
    }

    [Fact]
    public async Task Signs_Codex_in_from_the_environment_when_the_preset_gets_no_env_at_all()
    {
        CleanAuthEnv();
        var (_, log) = CodexProject();
        var directory = Path.GetDirectoryName(log)!;
        Stub("CODEX_PATH", CodexStub(directory));
        Stub("OPENAI_API_KEY", "sk-test-process");
        Stub("APP_SERVER_LOGS", "");

        var launch = await InProject(directory, () => E2E.Acp.Presets.CodexLaunch(new AcpAgentOptions()))(
            CancellationToken.None
        );
        Assert.Equal("""{"methodId":"api-key"}""", launch.Env!["DEFAULT_AUTH_REQUEST"]);
        Assert.Equal("", launch.Env["APP_SERVER_LOGS"]);

        Stub("APP_SERVER_LOGS", "/tmp/codex-logs");
        var logged = await InProject(directory, () => E2E.Acp.Presets.CodexLaunch(new AcpAgentOptions()))(
            CancellationToken.None
        );
        Assert.Equal("", logged.Env!["DEFAULT_AUTH_REQUEST"]);
        Assert.Equal("/tmp/codex-logs", logged.Env["APP_SERVER_LOGS"]);
    }

    [Fact]
    public async Task Tells_a_Codex_user_whose_saved_login_is_refused_at_a_prompt_to_log_out_naming_the_key_a_new_sign_in_would_use()
    {
        CleanAuthEnv();
        var (executor, log) = CodexProject(new() { ["ACP_PROMPT_AUTH_REQUIRED"] = "1" });

        var refused = await StepFailureAsync(executor, log);

        Assert.Contains(
            "the agent's credentials were refused: the model provider refused Codex's credentials. If Codex signed in with a saved login or key, run `codex logout` first, then `codex login` or set a working OPENAI_API_KEY. If they come from a custom model provider's key, fix that key",
            refused,
            StringComparison.Ordinal
        );
        // The hint names what a fresh sign-in would use: CODEX_API_KEY first, the user's request, or nothing while the adapter log is on.
        var withKey = CodexProject(new() { ["ACP_PROMPT_AUTH_REQUIRED"] = "1", ["CODEX_API_KEY"] = "sk-test-codex" });
        Assert.Contains(
            "first, then `codex login` or set a working CODEX_API_KEY.",
            await StepFailureAsync(withKey.Executor, withKey.Log),
            StringComparison.Ordinal
        );
        var withRequest = CodexProject(
            new() { ["ACP_PROMPT_AUTH_REQUIRED"] = "1", ["DEFAULT_AUTH_REQUEST"] = """{"methodId":"chat-gpt"}""" }
        );
        Assert.Contains(
            "first, then `codex login`, or fix DEFAULT_AUTH_REQUEST.",
            await StepFailureAsync(withRequest.Executor, withRequest.Log),
            StringComparison.Ordinal
        );
        var withLogs = CodexProject(
            new() { ["ACP_PROMPT_AUTH_REQUIRED"] = "1", ["APP_SERVER_LOGS"] = "/tmp/codex-logs" }
        );
        Assert.Contains(
            "first, then `codex login`, or unset APP_SERVER_LOGS and set a working OPENAI_API_KEY.",
            await StepFailureAsync(withLogs.Executor, withLogs.Log),
            StringComparison.Ordinal
        );
        Assert.Contains("Authentication required", refused, StringComparison.Ordinal);

        // Any other failed turn keeps its own error.
        var failing = CodexProject(
            new()
            {
                ["ACP_SCRIPT"] = JsonSerializer.Serialize(new[] { new object[] { new { fail = "quota exceeded" } } }),
            }
        );
        var other = await StepFailureAsync(failing.Executor, failing.Log);
        Assert.Contains("quota exceeded", other, StringComparison.Ordinal);
        Assert.DoesNotContain("credentials were refused", other, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Says_the_agent_is_not_signed_in_with_its_hint_when_it_has_one_and_keeps_the_refusal_as_the_cause()
    {
        var claude = Project("@agentclientprotocol/claude-agent-acp");
        var claudeLog = Path.Combine(claude, "agent.jsonl");
        var env = Script(claudeLog);
        env["ACP_AUTH_REQUIRED"] = "1";
        var refused = await StepFailureAsync(
            InProject(claude, () => AcpExecutor.ClaudeCode(new AcpAgentOptions { Env = env })),
            claudeLog
        );
        Assert.Contains(
            "the agent is not signed in: run `claude` and log in, or set ANTHROPIC_API_KEY\nAuthentication required",
            refused,
            StringComparison.Ordinal
        );

        var genericLog = Path.Combine(claude, "generic.jsonl");
        var generic = await StepFailureAsync(
            AcpExecutor.Create(
                AgentExecutable,
                options: new AcpOptions
                {
                    Env = new Dictionary<string, string> { ["ACP_AUTH_REQUIRED"] = "1", ["ACP_LOG"] = genericLog },
                }
            ),
            genericLog
        );
        Assert.Contains("the agent is not signed in: sign in with the agent CLI", generic, StringComparison.Ordinal);
        Assert.Contains("\nAuthentication required", generic, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_plain_refusal_for_an_agent_with_no_saved_login_hint()
    {
        var directory = Project("@agentclientprotocol/claude-agent-acp");
        var log = Path.Combine(directory, "agent.jsonl");
        var env = Script(log);
        env["ACP_PROMPT_AUTH_REQUIRED"] = "1";
        var executor = InProject(directory, () => AcpExecutor.ClaudeCode(new AcpAgentOptions { Env = env }));

        var refused = await StepFailureAsync(executor, log);

        Assert.Contains("Authentication required", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("credentials were refused", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_the_Codex_MCP_servers_once_for_every_session_of_one_executor()
    {
        var (executor, log) = CodexProject();
        var codexBin = CodexStub(
            Path.GetDirectoryName(log)!,
            "echo x >> \"$0.calls\"\necho '[]'",
            "echo x>> \"%~f0.calls\"\r\necho []"
        );
        var agent = new ScriptedAgent(executor, log);
        await RunStepAsync(executor, agent);
        await RunStepAsync(executor, agent);

        Assert.Single(File.ReadAllText($"{codexBin}.calls").Trim().Split('\n'));
    }

    [Fact]
    public async Task Lists_the_Codex_MCP_servers_again_after_a_failed_listing()
    {
        var (executor, log) = CodexProject();
        // Fails the first listing only, as a Codex that cannot start yet would.
        CodexStub(
            Path.GetDirectoryName(log)!,
            "[ -f \"$0.ran\" ] && echo '[]' && exit 0\ntouch \"$0.ran\"\nexit 1",
            "if exist \"%~f0.ran\" (\r\necho []\r\nexit /b 0\r\n)\r\necho x>\"%~f0.ran\"\r\nexit /b 1"
        );

        Assert.Contains(
            "could not list your Codex MCP servers",
            await StepFailureAsync(executor, log),
            StringComparison.Ordinal
        );
        Assert.Single(AuthRequests(await RunStepAsync(executor, new ScriptedAgent(executor, log))));
    }

    [Fact]
    public async Task Tells_a_Codex_user_who_is_not_signed_in_to_log_in_or_set_OPENAI_API_KEY()
    {
        CleanAuthEnv();
        var plain = CodexProject(new() { ["ACP_AUTH_REQUIRED"] = "1" });
        Assert.Contains(
            "the agent is not signed in: run `codex login`, or set OPENAI_API_KEY",
            await StepFailureAsync(plain.Executor, plain.Log),
            StringComparison.Ordinal
        );
        var bothKeys = CodexProject(
            new()
            {
                ["ACP_AUTH_REQUIRED"] = "1",
                ["CODEX_API_KEY"] = "fixture-codex",
                ["OPENAI_API_KEY"] = "fixture-openai",
            }
        );
        Assert.Contains(
            "the agent is not signed in: run `codex login`, or set CODEX_API_KEY",
            await StepFailureAsync(bothKeys.Executor, bothKeys.Log),
            StringComparison.Ordinal
        );
        var request = CodexProject(
            new()
            {
                ["ACP_AUTH_REQUIRED"] = "1",
                ["OPENAI_API_KEY"] = "sk-test-codex",
                ["DEFAULT_AUTH_REQUEST"] = "{}",
            }
        );
        Assert.Contains(
            "the DEFAULT_AUTH_REQUEST you set did not sign Codex in",
            await StepFailureAsync(request.Executor, request.Log),
            StringComparison.Ordinal
        );
        // With the log on, a key would not be used, so the hint says to turn the log off first.
        Stub("APP_SERVER_LOGS", "/tmp/codex-logs");
        var logOn = CodexProject(new() { ["ACP_AUTH_REQUIRED"] = "1" });
        Assert.Contains(
            "the agent is not signed in: run `codex login`, or unset APP_SERVER_LOGS and set OPENAI_API_KEY",
            await StepFailureAsync(logOn.Executor, logOn.Log),
            StringComparison.Ordinal
        );
    }
}
