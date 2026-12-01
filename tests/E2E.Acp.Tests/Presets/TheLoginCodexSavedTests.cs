// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>
/// Ports <c>describe('the login Codex saved')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c>. The step runs on a real
/// page; upstream's mocked context lets a test observe in the middle of a step.
/// </summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class TheLoginCodexSavedTests : PresetsTestBase
{
    private const string Key = "sk-saved-0f3a9c5e7b1d2468";
    private const string Id = "id-token-5c1e8a3f7d9b0246";
    private const string Access = "access-token-9d2b6f4a8c0e1357";
    private const string Refresh = "refresh-token-3e7a1c9f5b8d0246";

    [Fact]
    public async Task Is_redacted_once_a_session_starts_the_key_and_each_token_from_the_CODEX_HOME_of_the_config()
    {
        Stub("CODEX_HOME", "/nonexistent/codex-home");
        var all = $"{Key} {Id} {Access} {Refresh}";
        Assert.Equal(all, ProviderKeys.RedactSecrets(all));
        var (executor, log) = CodexWith(
            Login(
                new
                {
                    OPENAI_API_KEY = Key,
                    tokens = new
                    {
                        id_token = Id,
                        access_token = Access,
                        refresh_token = Refresh,
                        account_id = "acct",
                    },
                }
            ),
            home => new() { ["CODEX_HOME"] = home }
        );

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal(
            "<secret:codex.api-key> <secret:codex.id-token> <secret:codex.access-token> <secret:codex.refresh-token>",
            ProviderKeys.RedactSecrets(all)
        );
    }

    // Core builds the first step's text with the ledger as it stands, so the login must be known before then.
    [Fact]
    public void Is_known_as_soon_as_the_executor_is_built_before_any_step()
    {
        const string key = "sk-saved-first-step-2d7b9e4a1c6f";
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));

        CodexWith(Login(new { OPENAI_API_KEY = key }), home => new() { ["CODEX_HOME"] = home });

        Assert.Equal("<secret:codex.api-key>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Is_read_from_the_CODEX_HOME_of_the_environment_when_the_config_names_none()
    {
        const string key = "sk-saved-env-home-6b2d8f0a4c1e";
        var (executor, log) = CodexWith(Login(new { OPENAI_API_KEY = key }), _ => []);
        Stub("CODEX_HOME", Path.Combine(Path.GetDirectoryName(log)!, "home", ".codex"));

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal("<secret:codex.api-key>", ProviderKeys.RedactSecrets(key));
    }

    [Theory]
    [InlineData("no CODEX_HOME is set", null, "sk-saved-default-home-1a7c3e9b5d")]
    [InlineData("CODEX_HOME is empty", "", "sk-saved-default-home-8f2b6d0c4e")]
    public async Task Is_read_from_the_codex_folder_of_the_home_when(string label, string? value, string key)
    {
        Assert.NotEmpty(label);
        var (executor, log) = CodexWith(Login(new { OPENAI_API_KEY = key }), _ => []);
        var home = Path.Combine(Path.GetDirectoryName(log)!, "home");
        Stub("CODEX_HOME", value);
        Stub("HOME", home);
        Stub("USERPROFILE", home);

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal("<secret:codex.api-key>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Is_read_from_the_home_the_config_gives_the_agent_not_the_runners()
    {
        const string agents = "sk-saved-agent-home-2c8e4a6f0b1d";
        const string runners = "sk-saved-runner-home-7f3b9d5a1c0e";
        var (executor, log) = CodexWith(
            Login(new { OPENAI_API_KEY = agents }),
            home => new() { ["HOME"] = Path.GetDirectoryName(home)! }
        );
        var runnerHome = Path.Combine(Path.GetDirectoryName(log)!, "runner");
        Directory.CreateDirectory(Path.Combine(runnerHome, ".codex"));
        File.WriteAllText(
            Path.Combine(runnerHome, ".codex", "auth.json"),
            Login(new { OPENAI_API_KEY = runners })
        );
        Stub("CODEX_HOME", null);
        Stub("HOME", runnerHome);

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal($"<secret:codex.api-key> {runners}", ProviderKeys.RedactSecrets($"{agents} {runners}"));
    }

    [Fact]
    public async Task Is_read_again_when_the_agent_fails_to_start_since_signing_in_is_when_Codex_writes_one()
    {
        const string key = "sk-saved-at-startup-6f0c3a9e2d7b";
        var directory = Project("@agentclientprotocol/codex-acp");
        var home = Path.Combine(directory, ".codex");
        Directory.CreateDirectory(home);
        // Stands in for a Codex that saves a login while the session starts, after the step's first look.
        // The login is a file the script copies: its text never becomes part of the script.
        var loginToSave = Path.Combine(directory, "login-to-save.json");
        File.WriteAllText(loginToSave, Login(new { OPENAI_API_KEY = key }));
        var codexBin = CodexStub(
            directory,
            "cat \"$CODEX_LOGIN_TO_SAVE\" > \"$CODEX_HOME/auth.json\"\necho '[]'",
            "copy /y \"%CODEX_LOGIN_TO_SAVE%\" \"%CODEX_HOME%\\auth.json\" >nul\r\necho []"
        );
        var log = Path.Combine(directory, "agent.jsonl");
        var env = Script(log);
        env["CODEX_PATH"] = codexBin;
        env["CODEX_HOME"] = home;
        env["CODEX_LOGIN_TO_SAVE"] = loginToSave;
        env["ACP_AUTH_REQUIRED"] = "1";
        var executor = InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Env = env }));
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));

        Assert.Contains("the agent is not signed in", await StepFailureAsync(executor, log), StringComparison.Ordinal);

        Assert.Equal("<secret:codex.api-key>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Starts_the_session_with_a_token_in_the_login_far_longer_than_any_token_and_redacts_the_rest_of_it()
    {
        const string access = "access-token-beside-huge-3b7e1d9a5c";
        var huge = "eyJ" + string.Concat(Enumerable.Repeat("hugetoken", 2300));
        var (executor, log) = CodexWith(
            Login(new { tokens = new { id_token = huge, access_token = access } }),
            home => new() { ["CODEX_HOME"] = home }
        );

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal(
            $"<secret:codex.access-token> {huge[..40]}",
            ProviderKeys.RedactSecrets($"{access} {huge[..40]}")
        );
    }

    [Fact]
    public async Task Takes_the_fields_it_can_read_of_a_login_in_another_shape_and_starts_the_session()
    {
        const string access = "access-token-partial-4f8b2d6a0c";
        var (executor, log) = CodexWith(
            Login(
                new
                {
                    OPENAI_API_KEY = (string?)null,
                    tokens = new { id_token = new { raw = "object-id-token-7e1c5a9d3b" }, access_token = access },
                }
            ),
            home => new() { ["CODEX_HOME"] = home }
        );

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal(
            "<secret:codex.access-token> object-id-token-7e1c5a9d3b",
            ProviderKeys.RedactSecrets($"{access} object-id-token-7e1c5a9d3b")
        );
    }

    [Theory]
    [InlineData("no saved login", null)]
    [InlineData("a login that is not JSON", "{not json")]
    [InlineData("a login with no tokens", """{"auth_mode":"chatgpt","tokens":null}""")]
    public async Task Starts_the_session_with(string label, string? auth)
    {
        Assert.NotEmpty(label);
        var (executor, log) = CodexWith(auth, home => new() { ["CODEX_HOME"] = home });

        await RunStepAsync(executor, new ScriptedAgent(executor, log));
    }

    [Fact]
    public async Task Starts_the_session_and_reads_nothing_when_auth_json_is_no_file()
    {
        var (executor, log) = CodexWith(null, home => new() { ["CODEX_HOME"] = home });
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(log)!, "home", ".codex", "auth.json"));

        await RunStepAsync(executor, new ScriptedAgent(executor, log));
    }

    [Fact]
    public async Task Reads_a_login_of_exactly_the_largest_size_it_takes_and_nothing_larger()
    {
        const string fits = "sk-saved-largest-login-4d0a7e2c9b";
        const string over = "sk-saved-too-large-login-8b3f6a1d5e";
        static string Sized(string key, int bytes)
        {
            var start = $"{{\"OPENAI_API_KEY\":\"{key}\",\"pad\":\"";
            return $"{start}{new string('p', bytes - start.Length - 2)}\"}}";
        }

        var first = CodexWith(Sized(fits, 1_048_576), home => new() { ["CODEX_HOME"] = home });
        await RunStepAsync(first.Executor, new ScriptedAgent(first.Executor, first.Log));
        var second = CodexWith(Sized(over, 1_048_577), home => new() { ["CODEX_HOME"] = home });
        await RunStepAsync(second.Executor, new ScriptedAgent(second.Executor, second.Log));

        Assert.Equal($"<secret:codex.api-key> {over}", ProviderKeys.RedactSecrets($"{fits} {over}"));
    }

    /// <summary>A Codex home holding <paramref name="auth"/>, and a Codex executor on the scripted agent whose config names <paramref name="env"/>.</summary>
    private (IStepExecutor Executor, string Log) CodexWith(
        string? auth,
        Func<string, Dictionary<string, string>> env
    )
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        var home = Path.Combine(directory, "home", ".codex");
        Directory.CreateDirectory(home);
        if (auth is not null)
        {
            File.WriteAllText(Path.Combine(home, "auth.json"), auth);
        }

        var log = Path.Combine(directory, "agent.jsonl");
        var variables = Script(log);
        variables["CODEX_PATH"] = CodexStub(directory);
        foreach (var (name, value) in env(home))
        {
            variables[name] = value;
        }

        return (InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Env = variables })), log);
    }

    private static string Login(object fields)
    {
        var login = new JsonObject { ["auth_mode"] = "apikey" };
        foreach (var (name, value) in JsonSerializer.SerializeToNode(fields)!.AsObject())
        {
            login[name] = value?.DeepClone();
        }

        return login.ToJsonString();
    }
}
