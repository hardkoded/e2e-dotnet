// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Session;

/// <summary>Ports <c>describe('ACP session errors')</c> of e2e-inc/e2e <c>packages/acp/tests/session.test.ts</c> (3d247e8).</summary>
public sealed class AcpSessionErrorsTests : SessionTestBase
{
    private const string SignInHint =
        "the agent is not signed in: sign in with the agent CLI or configure its credentials. See https://www.hardkoded.com/e2e-dotnet/features/acp/";

    [Theory]
    [InlineData("Please log in to use Devin. Use `/login` to authenticate again.", SignInHint)]
    [InlineData("The model is temporarily unavailable.", "The model is temporarily unavailable.")]
    public async Task Classifies_startup_error_without_inspecting_the_command(string startupError, string message)
    {
        var launch = new AgentLaunch(
            AgentExecutable,
            [],
            new Dictionary<string, string> { ["ACP_SESSION_ERROR"] = startupError }
        );

        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            AcpSession.StartAsync(launch, Tools, CancellationToken.None)
        );

        Assert.Equal(message, error.Message);
    }

    [Theory]
    [InlineData("Please log in to use Devin.")]
    [InlineData("The model is temporarily unavailable.")]
    public async Task Preserves_the_agent_error_at_prompt_time(string message)
    {
        var launch = new AgentLaunch(
            AgentExecutable,
            [],
            new Dictionary<string, string> { ["ACP_PROMPT_ERROR"] = message }
        );
        var session = Track(await AcpSession.StartAsync(launch, Tools, CancellationToken.None));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => session.PromptAsync("Read the screen."));

        Assert.Equal(message, error.Message);
    }

    [Fact]
    public async Task Treats_an_empty_session_model_as_unset()
    {
        var launch = new AgentLaunch(
            AgentExecutable,
            [],
            new Dictionary<string, string> { ["ACP_CURRENT_MODEL"] = "" }
        );
        var session = Track(await AcpSession.StartAsync(launch, Tools, CancellationToken.None));

        Assert.Null(session.ModelId);
    }

    [Fact]
    public async Task Sets_thought_level_after_model_and_selects_mode_from_updated_config_options()
    {
        var (env, logFile) = ScriptedAgent([]);
        env["ACP_SLOW_EFFORTS"] = "1";
        env["ACP_EFFORT_MODE"] = "1";
        var launch = new AgentLaunch(AgentExecutable, [], env, Model: "slow", Effort: "xhigh", Mode: "effort-mode");
        var session = Track(await AcpSession.StartAsync(launch, Tools, CancellationToken.None));

        var configs = Read(logFile)
            .Where(entry => entry.ContainsKey("config"))
            .Select(entry => entry["config"]!.ToJsonString());
        Assert.Equal(
            ["""{"model":"slow"}""", """{"reasoning_effort":"xhigh"}""", """{"mode":"effort-mode"}"""],
            configs
        );
    }

    [Fact]
    public async Task Partial_Rejects_an_unknown_reasoning_effort_with_offered_values()
    {
        var launch = new AgentLaunch(AgentExecutable, [], Effort: "ultra");

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            AcpSession.StartAsync(launch, Tools, CancellationToken.None)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("the agent does not offer reasoning effort ultra; it offers low, medium, high", error.Message);
    }

    [Theory]
    [InlineData(null, "high", "ACP_NO_EFFORT", "1")]
    [InlineData("slow", "high", "ACP_SLOW_EFFORTS", "none")]
    public async Task Rejects_reasoning_effort_when_no_thought_level_option_is_offered(
        string? model,
        string effort,
        string variable,
        string value
    )
    {
        var env = new Dictionary<string, string> { [variable] = value };
        var launch = new AgentLaunch(AgentExecutable, [], env, Model: model, Effort: effort);

        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            AcpSession.StartAsync(launch, Tools, CancellationToken.None)
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal("the agent does not offer reasoning effort high", error.Message);
    }
}
