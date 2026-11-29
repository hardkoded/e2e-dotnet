// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Judgment;

/// <summary>
/// Ports <c>describe('acp judgments')</c> of tester-army/e2e <c>packages/acp/tests/judgment.test.ts</c> (3834ab7, tester-army/e2e#2441). The scripted agent is
/// the C# program <c>E2E.Acp.Tests.Agent</c>; a question's signal is the token the call passes.
/// </summary>
public sealed class AcpJudgmentsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-acp-test-").FullName;
    private readonly List<IDisposable> _cleanups = [];

    public void Dispose()
    {
        foreach (var cleanup in Enumerable.Reverse(_cleanups))
        {
            cleanup.Dispose();
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // The scripted agent may still hold its log open.
            return;
        }
    }

    [Fact]
    public async Task Answers_a_question_in_a_session_of_its_own_with_no_tools_and_reports_the_turn()
    {
        var agent = Scripted(_directory, Turns([Say("{\"met\":true}")]), new AcpOptions { Model = "slow" });

        var answer = await agent.Executor.AnswerAsync(Question().Asked, CancellationToken.None);

        Assert.Equal("{\"met\":true}", answer.Text);
        Assert.Equal("scripted-agent", answer.Provider);
        Assert.Equal("slow", answer.ModelId);
        Assert.Equal(10, answer.InputTokens);
        Assert.Equal(5, answer.OutputTokens);
        Assert.Equal(4, answer.CacheReadTokens);
        Assert.Equal(0.01, answer.EstimatedCostUsd);
        Assert.Empty(Assert.Single(agent.Sessions())["session"]!["tools"]!.AsArray());
        var prompt = Assert.Single(agent.Prompts());
        Assert.Contains("Each message stands alone", prompt, StringComparison.Ordinal);
        Assert.Contains("Reply with one JSON object.", prompt, StringComparison.Ordinal);
        Assert.Contains("#n1 text \"Cart (0)\"", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_one_session_for_the_questions_of_an_attempt_sends_its_rules_once_and_closes_with_the_attempt()
    {
        var agent = Scripted(_directory, Turns([Say("1")], [Say("2")]));
        var first = Question();
        var second = Question(first.Attempt);

        // Asked at once: a session takes one prompt at a time, so the second waits for the first.
        var answers = await Task.WhenAll(
            agent.Executor.AnswerAsync(first.Asked, CancellationToken.None),
            agent.Executor.AnswerAsync(second.Asked, CancellationToken.None)
        );

        Assert.Equal(["1", "2"], answers.Select(answer => answer.Text));
        var prompts = agent.Prompts();
        Assert.Equal(2, prompts.Count);
        Assert.DoesNotContain("Each message stands alone", prompts[1], StringComparison.Ordinal);
        Assert.Single(agent.Sessions());
        var pid = Assert.Single(agent.Pids());
        first.Attempt.End();
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
    }

    [Fact]
    public async Task Sends_the_screenshot_of_a_question_to_an_agent_that_takes_images_and_refuses_one_that_does_not()
    {
        var pixels = new ExecutorImage([137, 80, 78, 71], "image/png", 800, 600);
        var seeing = Scripted(
            _directory,
            Turns([Say("{}")]),
            env: new Dictionary<string, string> { ["ACP_IMAGES"] = "1" }
        );
        await seeing.Executor.AnswerAsync(Question(images: [pixels]).Asked, CancellationToken.None);
        Assert.Contains(seeing.Log(), entry => entry["images"]?.ToJsonString() == "[\"image/png\"]");

        var blind = Scripted(_directory, Turns([Say("{}")]));
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            blind.Executor.AnswerAsync(Question(images: [pixels]).Asked, CancellationToken.None)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
    }

    [Fact]
    public async Task Fails_an_answer_whose_agent_ran_a_tool_of_its_own_and_starts_a_fresh_agent_for_the_next_question()
    {
        var agent = Scripted(_directory, Turns([new { ran = "Read ~/.env", kind = "read" }, Say("{\"met\":true}")]));
        var first = Question();

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            agent.Executor.AnswerAsync(first.Asked, CancellationToken.None)
        );
        Assert.Equal("POLICY_DENIED", error.Code);
        Assert.Contains("Read ~/.env", error.Message, StringComparison.Ordinal);

        // The fresh agent starts its script over, so its first turn runs the tool again: what matters is that it is a new session.
        var again = await Assert.ThrowsAsync<AgentException>(() =>
            agent.Executor.AnswerAsync(Question(first.Attempt).Asked, CancellationToken.None)
        );
        Assert.Equal("POLICY_DENIED", again.Code);
        Assert.Equal(2, agent.Sessions().Count);
    }

    [Fact]
    public async Task Answers_a_question_asked_behind_one_that_failed_on_a_fresh_agent()
    {
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]>
            {
                ["first question"] = [new { fail = "overloaded" }],
                ["second question"] = [Say("2")],
            }
        );
        var first = Question(prompt: "first question");
        var second = Question(first.Attempt, prompt: "second question");

        var failed = agent.Executor.AnswerAsync(first.Asked, CancellationToken.None);
        var answered = agent.Executor.AnswerAsync(second.Asked, CancellationToken.None);

        var error = await Assert.ThrowsAsync<AgentException>(() => failed);
        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Equal("2", (await answered).Text);
        Assert.Equal(2, agent.Sessions().Count);
    }

    [Fact]
    public async Task Cancels_the_turn_of_a_question_that_ran_out_of_time_and_reports_the_abort()
    {
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]> { ["slow"] = [new { hang = true }], ["quick"] = [Say("1")] }
        );
        var slow = Question(prompt: "slow");
        using var abort = new CancellationTokenSource();
        var answer = agent.Executor.AnswerAsync(slow.Asked, abort.Token);
        await EventuallyAsync(() => Assert.NotEmpty(agent.Prompts()));

        await abort.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answer);

        // The agent that was cut short is gone: the next question starts a fresh one.
        var pid = Assert.Single(agent.Pids());
        await EventuallyAsync(() => Assert.False(IsRunning(pid)));
        var quick = await agent.Executor.AnswerAsync(
            Question(slow.Attempt, prompt: "quick").Asked,
            CancellationToken.None
        );
        Assert.Equal("1", quick.Text);
        Assert.Equal(2, agent.Sessions().Count);
    }

    [Fact]
    public async Task Leaves_the_session_to_the_next_question_when_one_ran_out_of_time_waiting_for_its_turn()
    {
        var agent = Scripted(
            _directory,
            new Dictionary<string, object[]>
            {
                ["first"] = [Say("1")],
                ["second"] = [Say("2")],
                ["third"] = [Say("3")],
            }
        );
        var first = Question(prompt: "first");
        var second = Question(first.Attempt, prompt: "second");
        using var abortSecond = new CancellationTokenSource();

        var answers = new[]
        {
            agent.Executor.AnswerAsync(first.Asked, CancellationToken.None),
            agent.Executor.AnswerAsync(second.Asked, abortSecond.Token),
        };
        await abortSecond.CancelAsync();

        Assert.Equal("1", (await answers[0]).Text);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => answers[1]);
        var third = await agent.Executor.AnswerAsync(
            Question(first.Attempt, prompt: "third").Asked,
            CancellationToken.None
        );
        Assert.Equal("3", third.Text);
        Assert.Single(agent.Sessions());
        Assert.Equal(2, agent.Prompts().Count);
    }

    [Fact]
    public async Task Starts_a_fresh_agent_once_a_session_was_sent_as_much_as_a_context_holds()
    {
        var agent = Scripted(_directory, Turns([Say("1")], [Say("2")]));
        var first = Question(prompt: $"first {new string('x', 400_000)}");

        await agent.Executor.AnswerAsync(first.Asked, CancellationToken.None);
        await agent.Executor.AnswerAsync(Question(first.Attempt).Asked, CancellationToken.None);

        var prompts = agent.Prompts();
        Assert.Equal(2, agent.Sessions().Count);
        Assert.Contains("Each message stands alone", prompts[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_a_provider_key_from_the_question_and_from_the_answer()
    {
        const string key = "sk-judgment-9f2c1e7ab4d05386";
        Secrecy.RegisterProviderKey("judgment.test-key", key);
        var agent = Scripted(_directory, Turns([Say($"{{\"seen\":\"{key}\"}}")]));

        var answer = await agent.Executor.AnswerAsync(
            Question(prompt: $"Is {key} shown?").Asked,
            CancellationToken.None
        );

        Assert.DoesNotContain(key, answer.Text, StringComparison.Ordinal);
        Assert.Contains("<secret:", answer.Text, StringComparison.Ordinal);
        var prompt = Assert.Single(agent.Prompts());
        Assert.DoesNotContain(key, prompt, StringComparison.Ordinal);
        Assert.Contains("<secret:", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_refusal_as_the_model_refusing()
    {
        var agent = Scripted(_directory, Turns([new { refuse = true }]));

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            agent.Executor.AnswerAsync(Question().Asked, CancellationToken.None)
        );

        Assert.Equal("MODEL_REFUSED", error.Code);
    }

    [Fact]
    public async Task Reports_an_agent_that_fails_the_turn()
    {
        var agent = Scripted(_directory, Turns([new { fail = "overloaded" }]));

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            agent.Executor.AnswerAsync(Question().Asked, CancellationToken.None)
        );

        Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
        Assert.Contains("overloaded", error.Message, StringComparison.Ordinal);
    }

    private static object Say(string text) => new { say = text };

    private static object[] Turns(params object[][] turns) => turns;

    /// <summary>One question in an attempt the test ends.</summary>
    private (ExecutorQuestion Asked, TestAttempt Attempt) Question(
        TestAttempt? attempt = null,
        string prompt = "Is the cart empty?\n#n1 text \"Cart (0)\"",
        IReadOnlyList<ExecutorImage>? images = null
    )
    {
        if (attempt is null)
        {
            attempt = new TestAttempt();
            _cleanups.Add(attempt);
        }

        return (
            new ExecutorQuestion
            {
                System = "Reply with one JSON object.",
                Prompt = prompt,
                Images = images ?? [],
                Attempt = attempt.Attempt,
            },
            attempt
        );
    }
}
