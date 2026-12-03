// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>Ports <c>describe('a key only the agent is given')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class AKeyOnlyTheAgentIsGivenTests : PresetsTestBase
{
    [Fact]
    public void Is_redacted_from_the_moment_the_executor_is_built_before_a_steps_text_exists()
    {
        const string key = "sk-test-agent-env-only-5a9c2e7f1b";
        Stub("OPENAI_API_KEY", null);
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));

        AcpExecutor.Create(
            AgentExecutable,
            [],
            new AcpOptions { Env = new Dictionary<string, string> { ["OPENAI_API_KEY"] = key } }
        );

        Assert.Equal("<secret:OPENAI_API_KEY>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Reaches_the_agent_as_its_marker_in_the_system_text()
    {
        const string key = "sk-test-agent-system-8c3f1a6d2e9b";
        Stub("OPENAI_API_KEY", null);
        var agent = Scripted(
            Project(),
            new[] { Pass },
            new AcpOptions { System = $"Sign in with {key} when asked." },
            new Dictionary<string, string> { ["OPENAI_API_KEY"] = key }
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        var prompt = Assert.Single(agent.Prompts());
        Assert.Contains("Sign in with <secret:OPENAI_API_KEY> when asked.", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(key[^12..], prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reaches_the_agent_as_its_marker_when_it_became_known_only_after_the_executor_was_built()
    {
        const string key = "sk-test-agent-late-3f8b1d6a9e2c";
        Stub("OPENAI_API_KEY", null);
        var agent = Scripted(Project(), new[] { Pass }, new AcpOptions { System = $"Sign in with {key} when asked." });
        await using var session = await StartAsync(agent.Executor, new TodoPage().World());
        // Set after the executor was built and the step was made: the agent's start registers it.
        Stub("OPENAI_API_KEY", key);

        await session.Agent.ActAsync($"type {key} into the key field");

        var prompt = Assert.Single(agent.Prompts());
        Assert.Contains("Sign in with <secret:OPENAI_API_KEY> when asked.", prompt, StringComparison.Ordinal);
        Assert.Contains("type <secret:OPENAI_API_KEY> into the key field", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(key[^12..], prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reaches_the_agent_with_a_run_secret_in_its_system_text_as_the_marker_the_steps_redactor_gives()
    {
        var agent = Scripted(
            Project(),
            new[] { Pass },
            new AcpOptions { System = "Log in with fake-app-password-0001 when asked." }
        );
        // The run's secrets: what core's redactor for the step replaces.
        var config = ResolvedConfig.Resolve(
            E2EConfig.Parse("""{ "secrets": { "appPassword": "fake-app-password-0001" } }""", Path.GetTempPath(), _ =>
                null
            )
        );
        await using var session = await StartAsync(agent.Executor, new TodoPage().World(), config: config);

        await session.Agent.ActAsync("add a todo");

        Assert.Contains(
            "Log in with <secret:appPassword> when asked.",
            Assert.Single(agent.Prompts()),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Is_redacted_when_it_is_the_token_Claude_Code_signs_in_with_which_a_failed_start_quotes()
    {
        const string token = "sk-ant-oat01-test-claude-code-4d9a1f7c2e6b";
        Stub("CLAUDE_CODE_OAUTH_TOKEN", null);
        var directory = Project("@agentclientprotocol/claude-agent-acp");
        var executor = InProject(directory, () => AcpExecutor.ClaudeCode(
                new AcpAgentOptions
                {
                    Env = new Dictionary<string, string>
                    {
                        ["CLAUDE_CODE_OAUTH_TOKEN"] = token,
                        ["ACP_STARTUP_STDERR"] = $"fatal: invalid token {token}\n",
                    },
                }
            ));

        var failure = await StepFailureAsync(executor, Path.Combine(directory, "agent.jsonl"));

        Assert.Contains(
            "the agent exited (code 3): fatal: invalid token <secret:CLAUDE_CODE_OAUTH_TOKEN>",
            failure,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(token[^12..], failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Builds_an_executor_with_no_env_of_its_own() =>
        Assert.Equal("acp", AcpExecutor.Create(AgentExecutable, []).Name);

    [Fact]
    public async Task Names_a_Codex_executor_codex_or_as_the_config_names_it_and_looks_for_its_saved_login_with_no_env_of_its_own()
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        Stub("CODEX_PATH", null);
        Assert.Equal(
            "reviewer",
            InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Name = "reviewer" })).Name
        );
        var executor = InProject(directory, () => AcpExecutor.Codex());
        Assert.Equal("codex", executor.Name);

        // The stand-in adapter ships no Codex to list MCP servers with, so the step fails there, past the saved login.
        Assert.Contains(
            "@openai/codex is not installed",
            await StepFailureAsync(executor, Path.Combine(directory, "agent.jsonl")),
            StringComparison.Ordinal
        );
    }
}
