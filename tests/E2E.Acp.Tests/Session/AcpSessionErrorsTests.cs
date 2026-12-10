// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Session;

/// <summary>Ports <c>describe('ACP session errors')</c> of tester-army/e2e <c>packages/acp/tests/session.test.ts</c> (3d247e8).</summary>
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
}
