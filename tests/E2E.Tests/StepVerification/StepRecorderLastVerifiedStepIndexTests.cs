// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.StepVerification;

/// <summary>
/// Upstream's <c>describe('StepRecorder.lastVerifiedStepIndex')</c>: which steps may confirm a staged action trace, whatever their kind or api
/// name, and the redaction of the errors its steps throw.
/// </summary>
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

    [Fact]
    public async Task Omits_private_request_causes_from_the_step_record_and_the_redacted_error_copy()
    {
        var reason = new InvalidOperationException("the caller stopped at hunter2");
        var thrown = ErrorSerializer.WithCallerCause(
            new TestException("ACTION_FAILED", "GET /x printed hunter2", reason),
            reason
        );
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions
            {
                Redact = text => text.Replace("hunter2", "[SECRET]", StringComparison.Ordinal),
                RedactThrown = true,
            }
        );

        var caught = await Assert.ThrowsAsync<TestException>(() =>
            steps.RunAsync(StepKind.Resource, "request.get", "GET /x", () => Task.FromException(thrown))
        );

        Assert.NotSame(thrown, caught);
        Assert.Null(caught.InnerException);
        Assert.Equal("GET /x printed [SECRET]", caught.Message);
        Assert.Same(reason, thrown.InnerException);
        Assert.Equal("the caller stopped at hunter2", reason.Message);
        var recorded = JsonSerializer.Serialize(steps.All());
        Assert.Contains("GET /x printed [SECRET]", recorded, StringComparison.Ordinal);
        Assert.DoesNotContain("the caller stopped", recorded + (caught.StackTrace ?? ""), StringComparison.Ordinal);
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

    [Theory]
    [InlineData("MODEL_PROVIDER_FAILED", false)]
    [InlineData("MODEL_PROVIDER_FAILED", true)]
    [InlineData("ACTION_FAILED", true)]
    public async Task Redacts_an_agent_errors_screenshot_path(string code, bool redactThrown)
    {
        const string secret = "sk-fake-screenshot-61b0";
        static string Redact(string text) => text.Replace(secret, "<secret:k>", StringComparison.Ordinal);
        // A failed model call is rebuilt whether or not the recorder redacts what it throws; any other agent error only when it does.
        var thrown = new AgentException(code, "the step failed", false)
        {
            Screenshot = $"/artifacts/{secret}/failure.png",
        };

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            new StepRecorder(
                "attempt",
                new StepRecorderOptions { Redact = Redact, RedactThrown = redactThrown }
            ).RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(thrown))
        );

        Assert.Equal(code, caught.Code);
        Assert.Equal("/artifacts/<secret:k>/failure.png", caught.Screenshot);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_Rebuilds_a_failed_model_call_from_this_copy_as_its_own_agent_error_with_its_text_redacted_and_no_cause(
        bool redactThrown
    )
    {
        // Partial: the port has one copy of the assembly and no foreign agent error brand; only this copy's AgentException applies.
        const string secret = "sk-fake-step-7d2e";
        static string Redact(string text) => text.Replace(secret, "<secret:k>", StringComparison.Ordinal);
        var thrown = new AgentException(
            "MODEL_PROVIDER_FAILED",
            $"provider said {secret}",
            false,
            new InvalidOperationException($"{{\"responseBody\":\"{secret}\"}}")
        );
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions { Redact = Redact, RedactThrown = redactThrown }
        );

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            steps.RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(thrown))
        );

        Assert.NotSame(thrown, caught);
        Assert.Equal("MODEL_PROVIDER_FAILED", caught.Code);
        Assert.Equal("provider said <secret:k>", caught.Message);
        Assert.Equal("provider said <secret:k>", caught.Explanation);
        Assert.Null(caught.InnerException);
        Assert.DoesNotContain(secret, caught.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_Keeps_a_stackless_failed_model_call_stackless_so_no_unredacted_workspace_path_reaches_the_caller()
    {
        // Partial: a .NET exception gets its stack from the runtime when thrown, so the rebuild is checked directly with no foreign copy.
        var workspace = AppContext.BaseDirectory;
        string Redact(string text) => text.Replace(workspace, "<secret:workspace>", StringComparison.Ordinal);
        var stackless = new AgentException("MODEL_PROVIDER_FAILED", "the provider went away", false);
        Assert.Null(stackless.StackTrace);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = false });

        var copy = Assert.IsType<AgentException>(steps.ModelFailure(stackless));

        Assert.Equal("MODEL_PROVIDER_FAILED", copy.Code);
        Assert.Equal("the provider went away", copy.Message);
        Assert.Null(copy.StackTrace);
        Assert.Null(copy.InnerException);
        Assert.DoesNotContain(workspace, copy.ToString(), StringComparison.Ordinal);

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            steps.RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(stackless))
        );

        Assert.NotSame(stackless, caught);
        Assert.Equal("MODEL_PROVIDER_FAILED", caught.Code);
        Assert.Equal("the provider went away", caught.Message);
        Assert.Null(caught.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_Redacts_the_stack_of_a_failed_model_call_that_its_phase_deadline_cut(bool stackless)
    {
        var workspace = AppContext.BaseDirectory;
        string Redact(string text) => text.Replace(workspace, "<secret:workspace>", StringComparison.Ordinal);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true });
        using var timedBy = steps.TimedBy(new DueTimeout());
        var thrown = new AgentException(
            "MODEL_PROVIDER_FAILED",
            "the provider went away",
            false,
            new InvalidOperationException(workspace)
        );
        // .NET captures a stack only when an exception is thrown, so both cases start stackless.
        _ = stackless;

        var caught = await Assert.ThrowsAnyAsync<E2EException>(() =>
            steps.RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(thrown))
        );

        Assert.Equal("CANCELLED", caught.Code);
        Assert.Equal("infrastructure", ErrorSerializer.Classify(caught).Category);
        Assert.Null(caught.InnerException);
        Assert.DoesNotContain(workspace, caught.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CONTEXT_OVERFLOW", false)]
    [InlineData("CONTEXT_OVERFLOW", true)]
    [InlineData("MODEL_OUTPUT_INVALID", false)]
    [InlineData("MODEL_OUTPUT_INVALID", true)]
    public async Task Drops_the_raw_cause_from_CONTEXT_OVERFLOW_and_MODEL_OUTPUT_INVALID(string code, bool redactThrown)
    {
        const string key = "sk-fake-model-error-29c8";
        static string Redact(string text) => text.Replace(key, "<secret:k>", StringComparison.Ordinal);
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions { Redact = Redact, RedactThrown = redactThrown }
        );
        var thrown = new AgentException(
            code,
            $"provider said {key}",
            false,
            new InvalidOperationException($"{{\"responseBody\":\"{key}\"}}")
        );

        var caught = await Assert.ThrowsAsync<AgentException>(() =>
            steps.RunAsync(StepKind.Agent, "agent.act", "x", () => Task.FromException(thrown))
        );

        Assert.Equal(code, caught.Code);
        Assert.Equal("provider said <secret:k>", caught.Message);
        Assert.Equal("provider said <secret:k>", caught.Explanation);
        Assert.Null(caught.InnerException);
    }

    [Fact]
    public async Task Sanitizes_a_provider_error_after_the_caller_leaves_the_step_running()
    {
        const string key = "sk-fake-late-model-4775";
        static string Redact(string text) => text.Replace(key, "<secret:k>", StringComparison.Ordinal);
        var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact });
        var gate = new Gate();
        var work = steps.RunAsync(StepKind.Agent, "agent.act", "x", async () =>
        {
            await gate.Task;
            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                $"provider said {key}",
                false,
                new InvalidOperationException(key)
            );
        });

        Assert.Equal("STEP_NOT_AWAITED", steps.AbandonRunning()?.Code);
        gate.Open();

        var caught = await Assert.ThrowsAsync<AgentException>(() => work);

        Assert.Equal("MODEL_PROVIDER_FAILED", caught.Code);
        Assert.Equal("provider said <secret:k>", caught.Message);
        Assert.Null(caught.InnerException);
        Assert.Equal("STEP_NOT_AWAITED", steps.All()[0].Error?.Code);
    }

    [Fact]
    public async Task Partial_Keeps_no_raw_data_from_a_thrown_error_that_cannot_be_redacted_in_place()
    {
        // Partial: .NET has no arbitrary properties on an exception and cannot freeze one; its Data and inner cause stand in.
        const string secret = "sk-fake-thrown-4d1c";
        static string Redact(string text) => text.Replace(secret, "<secret:k>", StringComparison.Ordinal);
        var withProperty = new InvalidOperationException("request failed");
        withProperty.Data["response"] = new Dictionary<string, string> { ["body"] = secret };
        var withRecordCause = new InvalidOperationException(
            "request failed",
            new InvalidOperationException("token " + secret)
        );
        var aggregate = new AggregateException(
            new Exception($"inner {secret}"),
            new InvalidOperationException("member") { Data = { ["token"] = secret } }
        );
        var agentWithCause = new AgentException(
            "ACTION_FAILED",
            $"agent saw {secret}",
            false,
            new InvalidOperationException(secret)
        );

        foreach (var thrown in new Exception[] { withProperty, withRecordCause, aggregate, agentWithCause })
        {
            var steps = new StepRecorder("attempt", new StepRecorderOptions { Redact = Redact, RedactThrown = true });

            var caught = await Assert.ThrowsAnyAsync<Exception>(() =>
                steps.RunAsync(StepKind.App, "app.open", "/", () => Task.FromException(thrown))
            );

            var error = Assert.IsAssignableFrom<E2EException>(caught);
            Assert.False(string.IsNullOrEmpty(error.Code));
            Assert.False(string.IsNullOrEmpty(ErrorSerializer.Classify(error).Category));
            Assert.Null(error.InnerException);
            Assert.Empty(error.Data);
            Assert.DoesNotContain(secret, caught.ToString(), StringComparison.Ordinal);
        }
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

    private sealed class DueTimeout : IPhaseTimeout
    {
        public bool TimeOutIfDue() => true;
    }
}
