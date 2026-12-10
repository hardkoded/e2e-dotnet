// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp.Tests.Presets;

/// <summary>
/// .NET-only: upstream's config holds <c>claudeCode()</c> and <c>codex()</c>, which <c>e2e init --gateway claude-code|codex</c> writes. A JSON file
/// holds no code, so it names the preset (<c>"executor": "claude-code"</c>) and <c>AcpExecutorPresets</c> builds it. No upstream <c>it</c> covers it.
/// </summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class ConfigExecutorTests : PresetsTestBase
{
    [Theory]
    [InlineData("claude-code", "@agentclientprotocol/claude-agent-acp")]
    [InlineData("codex", "@agentclientprotocol/codex-acp")]
    public void Builds_the_preset_a_config_names_from_the_adapter_the_project_installed(string preset, string adapter)
    {
        var directory = Project(adapter);
        var config = E2EConfig.Parse($$"""{ "agents": { "default": { "executor": "{{preset}}" } } }""", directory);

        var executor = InProject(directory, () => config.Agent.Executor);

        Assert.Equal(preset, executor!.Name);
    }

    [Fact]
    public void Names_the_adapter_to_install_when_the_project_lacks_it()
    {
        var directory = Project();
        var config = E2EConfig.Parse("""{ "agents": { "default": { "executor": "codex" } } }""", directory);

        var error = Assert.Throws<ConfigurationException>(() => InProject(directory, () => config.Agent.Executor));

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains("npm install -D @agentclientprotocol/codex-acp", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_system_prompt_beside_the_executor_a_config_names()
    {
        var error = Assert.Throws<ConfigurationException>(() =>
            E2EConfig.Parse(
                """{ "agents": { "default": { "executor": "claude-code", "system": "be thorough" } } }""",
                Path.GetTempPath()
            )
        );

        Assert.Contains(
            "agents.default.system is an option of the built-in agent",
            error.Message,
            StringComparison.Ordinal
        );
    }
}
