// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ScreenPolicy;

/// <summary>Upstream's <c>describe('an engine that blocks its screen')</c> (<c>screen-policy.test.ts</c>).</summary>
public sealed class AnEngineThatBlocksItsScreenTests : IAsyncLifetime
{
    private const string Blocked = "the app hides this screen from automation";

    private ScreenPolicyRun _run = null!;
    private FixtureProject _project = null!;

    public async Task InitializeAsync() =>
        (_run, _project) = await ScreenPolicyRun.RunOnAsync(
            observeFailure: new ConfigurationException("POLICY_DENIED", Blocked)
        );

    public Task DisposeAsync()
    {
        _project.Cleanup();
        return Task.CompletedTask;
    }

    [Fact]
    public void Refuses_the_agent_before_any_model_call()
    {
        var error = _run.FirstAttempt("the agent acts").Error!;
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains(Blocked, error.Message, StringComparison.Ordinal);
        Assert.Empty(_run.ImageParts);
    }

    [Fact]
    public void Keeps_the_screen_out_of_the_trace_and_the_failure_evidence()
    {
        foreach (var result in _run.Outcome.Report.Run.Results)
        {
            foreach (var attempt in result.Attempts)
            {
                Assert.DoesNotContain(attempt.Steps, step => step.Screen is not null);
            }
        }

        var failed = _run.FirstAttempt("a failure");
        Assert.Contains("failed on purpose", failed.Error!.Message, StringComparison.Ordinal);
        Assert.Null(failed.Failure?.Screen);
        Assert.Null(failed.Failure?.Nodes);
        Assert.Null(failed.Failure?.Screenshot);
    }
}
