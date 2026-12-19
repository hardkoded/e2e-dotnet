// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.StepVerification;

/// <summary>Upstream's <c>describe('StepRecorder.lastVerifiedStepIndex')</c>: which steps may confirm a staged action trace, whatever their kind or api name.</summary>
public sealed class StepRecorderLastVerifiedStepIndexTests
{
    private static readonly Func<Task> Pass = () => Task.CompletedTask;

    [Fact]
    public async Task Is_minus_one_until_a_verification_step_passes()
    {
        var steps = new StepRecorder("attempt");
        Assert.Equal(-1, steps.LastVerifiedStepIndex);

        await steps.RunAsync(StepKind.Agent, "agent.act", "add an expense", Pass);
        await steps.RunAsync(StepKind.App, "app.open", "/", Pass);
        await steps.RunAsync(StepKind.Locator, "locator.click", "button \"Save\"", Pass);

        Assert.Equal(-1, steps.LastVerifiedStepIndex);
    }

    [Fact]
    public async Task Advances_to_each_passed_verification_step_whatever_its_kind()
    {
        var steps = new StepRecorder("attempt");
        await steps.RunAsync(StepKind.Agent, "agent.act", "add an expense", Pass);
        await steps.RunAsync(
            StepKind.Assertion,
            "expect.toBeVisible",
            "the new row",
            Pass,
            new StepRunOptions { Verifies = true }
        );
        Assert.Equal(1, steps.LastVerifiedStepIndex);

        await steps.RunAsync(StepKind.Agent, "agent.act", "approve it", Pass);
        await steps.RunAsync(
            StepKind.Agent,
            "agent.assert",
            "the row reads approved",
            Pass,
            new StepRunOptions { Verifies = true }
        );
        Assert.Equal(3, steps.LastVerifiedStepIndex);

        await steps.RunAsync(
            StepKind.Locator,
            "locator.waitFor",
            "toast → visible",
            Pass,
            new StepRunOptions { Verifies = true }
        );
        Assert.Equal(4, steps.LastVerifiedStepIndex);
    }

    [Fact]
    public async Task Keeps_counting_step_indexes_when_it_retains_only_the_newest_steps()
    {
        var steps = new StepRecorder("attempt", new StepRecorderOptions { RetainSteps = 2 });
        for (var index = 0; index < 5; index++)
        {
            await steps.RunAsync(StepKind.Locator, "locator.textContent", "row " + index, Pass);
        }

        await steps.RunAsync(
            StepKind.Locator,
            "locator.waitFor",
            "toast → visible",
            Pass,
            new StepRunOptions { Verifies = true }
        );

        Assert.Equal([4, 5], steps.All().Select(step => step.Index));
        Assert.Equal(5, steps.LastVerifiedStepIndex);
    }

    [Fact]
    public async Task Throws_a_failed_steps_error_classified_redacted_and_without_its_cause_when_asked_to()
    {
        static string Redact(string text) => text.Replace("hunter2", "[SECRET]", StringComparison.Ordinal);
        var thrown = new InvalidOperationException(
            "the page printed hunter2",
            new InvalidOperationException("driver saw hunter2")
        );
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true });

        var caught = await Assert.ThrowsAsync<TestException>(() =>
            steps.RunAsync(StepKind.App, "app.open", "/", () => Task.FromException(thrown))
        );

        Assert.Equal("ERROR", caught.Code);
        Assert.Contains("the page printed [SECRET]", caught.Message, StringComparison.Ordinal);
        Assert.Null(caught.InnerException);
        Assert.DoesNotContain("hunter2", caught.ToString(), StringComparison.Ordinal);
        // The test's own error is not rewritten.
        Assert.Contains("hunter2", thrown.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("INVALID_CONFIG", "configuration")]
    [InlineData("ENGINE_FAILURE", "infrastructure")]
    public async Task Replaces_a_custom_error_code_containing_a_secret(string code, string category)
    {
        const string secret = "private-driver-token";
        static string Redact(string text) => text.Replace(secret, "<secret:TOKEN>", StringComparison.Ordinal);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true });
        E2EException thrown =
            category == "configuration"
                ? new ConfigurationException($"DRIVER_{secret}", $"driver saw {secret}")
                : new EngineException($"DRIVER_{secret}", $"driver saw {secret}", false);

        var caught = await Assert.ThrowsAnyAsync<E2EException>(() =>
            steps.RunAsync(StepKind.App, "app.open", "/", () => Task.FromException(thrown))
        );

        Assert.Equal(code, caught.Code);
        Assert.Equal("driver saw <secret:TOKEN>", caught.Message);
        Assert.DoesNotContain(secret, caught.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_an_agent_errors_class_code_and_blocked_flag_but_not_its_cause()
    {
        static string Redact(string text) => text.Replace("hunter2", "[SECRET]", StringComparison.Ordinal);
        var mine = new InvalidOperationException("the test stopped the run with hunter2");
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true });
        var thrown = new AgentException("ACTION_FAILED", "hook failed: hunter2", true, mine);

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            steps.RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(thrown))
        );

        Assert.Equal("ACTION_FAILED", caught.Code);
        Assert.True(caught.Blocked);
        Assert.Equal("hook failed: [SECRET]", caught.Message);
        Assert.Equal("hook failed: [SECRET]", caught.Explanation);
        Assert.Null(caught.InnerException);
    }

    [Fact]
    public async Task Redacts_an_agent_errors_screenshot_path()
    {
        const string secret = "sk-fake-screenshot-61b0";
        static string Redact(string text) => text.Replace(secret, "<secret:k>", StringComparison.Ordinal);
        var thrown = new AgentException("ACTION_FAILED", "the step failed", false)
        {
            Screenshot = $"/artifacts/{secret}/failure.png",
        };

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true }).RunAsync(
                StepKind.Agent,
                "agent.act",
                "x",
                () => Task.FromException(thrown)
            )
        );

        Assert.Equal("ACTION_FAILED", caught.Code);
        Assert.Equal("/artifacts/<secret:k>/failure.png", caught.Screenshot);
    }

    [Fact]
    public async Task Does_not_advance_on_a_verification_step_that_failed()
    {
        var steps = new StepRecorder("attempt");
        await steps.RunAsync(
            StepKind.Assertion,
            "expect.toBeVisible",
            "the row",
            Pass,
            new StepRunOptions { Verifies = true }
        );

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            steps.RunAsync(
                StepKind.Assertion,
                "expect.toHaveText",
                "the row",
                () => throw new InvalidOperationException("mismatch"),
                new StepRunOptions { Verifies = true }
            )
        );

        Assert.Equal("mismatch", thrown.Message);
        Assert.Equal(0, steps.LastVerifiedStepIndex);
    }
}
