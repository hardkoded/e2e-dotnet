// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentExecutorJudgment;

/// <summary>
/// Upstream's "judgments on a custom executor" describe (agent-executor-judgment.test.ts, e2e-inc/e2e#2441): <c>WaitFor</c> and
/// <c>Extract</c> on a custom executor that answers judgment questions itself, with no model configured. Upstream runs a test file
/// against its fixture app through the CLI; the port runs the same calls in a session over the in-memory document engine, whose
/// late arrival is a timer. The executor answers an extraction with the <c>agent-extract-2</c> envelope.
/// </summary>
public sealed class JudgmentsOnACustomExecutorTests : IAsyncLifetime
{
    private readonly List<ExecutorQuestion> _questions = [];
    private readonly List<string> _stepAttempts = [];
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "e2e-executor-judgment-" + Guid.NewGuid().ToString("N")
    );
    private IReadOnlyList<E2E.Reports.ReportStep> _steps = [];
    private Exception? _error;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        var executor = new TestExecutor("house-brain", (context, _) =>
        {
            _stepAttempts.Add(context.Attempt.AttemptId);
            return Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "looked"));
        })
        {
            Version = "3",
            Answer = (question, _) =>
            {
                lock (_questions)
                {
                    _questions.Add(question);
                }

                if (question.Prompt.Contains("Late arrival button exists", StringComparison.Ordinal))
                {
                    // Judged from the evidence, not the instruction: the button arrives after the page loads.
                    var met = Observed(question).Contains("Late arrival", StringComparison.Ordinal);
                    return Task.FromResult(
                        new ExecutorAnswer
                        {
                            Text = ModelResponses
                                .Judgment(
                                    met ? "holds" : "fails",
                                    met ? "The button is listed." : "No such button yet."
                                )
                                .Content!,
                            ModelId = "house-1",
                            InputTokens = 7,
                            OutputTokens = 3,
                        }
                    );
                }

                // The first answer to the second test's question is prose; the runner asks again with the rejection.
                bool repairing;
                lock (_questions)
                {
                    repairing =
                        question.Prompt.Contains("once more", StringComparison.Ordinal)
                        && _questions.Count(asked => asked.Prompt.Contains("once more", StringComparison.Ordinal)) == 1;
                }

                return Task.FromResult(
                    new ExecutorAnswer
                    {
                        Text = repairing
                            ? "The counter reads 0."
                            : ModelResponses.Extraction(new { counter = "0" }).Content!,
                        ModelId = "house-1",
                    }
                );
            },
        };
        try
        {
            await using var first = await StartAsync(executor);
            await first.Agent.ActAsync("look at the screen");
            await first.Agent.WaitForAsync(
                "the Late arrival button exists",
                new WaitForOptions { Interval = TimeSpan.FromMilliseconds(100) }
            );
            var data = await first.Agent.ExtractAsync<CounterReading>("the counter value");
            Assert.Equal("0", data.Counter);
            first.Complete();
            _steps = first.Steps();

            await using var second = await StartAsync(executor);
            var again = await second.Agent.ExtractAsync<CounterReading>("the counter value, once more");
            Assert.Equal("0", again.Counter);
            second.Complete();
        }
        catch (Exception error)
        {
            _error = error;
        }
    }

    public Task DisposeAsync()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // The attempt may still hold a file.
            return Task.CompletedTask;
        }

        return Task.CompletedTask;
    }

    [Fact]
    public void Passes_with_no_model_configured()
    {
        Assert.Null(_error);
    }

    [Fact]
    public void Asks_in_the_attempt_the_steps_run_in_with_the_evidence_and_the_response_grammar_in_the_text()
    {
        Assert.Null(_error);
        var waited = _questions.Last(question =>
            question.Prompt.Contains("Late arrival button exists", StringComparison.Ordinal)
        );

        Assert.Contains("Late arrival", Observed(waited), StringComparison.Ordinal);
        Assert.Equal(_stepAttempts[0], waited.Attempt.AttemptId);
        Assert.Contains("agent-judgment-2", waited.Prompt, StringComparison.Ordinal);
        Assert.Contains("Response schema (JSON Schema):", waited.Prompt, StringComparison.Ordinal);
        Assert.Empty(waited.Images);
    }

    [Fact]
    public void Asks_again_with_the_rejection_when_an_answer_is_not_valid()
    {
        Assert.Null(_error);
        var again = _questions
            .Where(question => question.Prompt.Contains("once more", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(2, again.Count);
        Assert.Contains("The counter reads 0.", again[1].Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_the_judgment_steps_with_the_model_the_executor_named_and_the_usage_it_reported()
    {
        Assert.Null(_error);
        var waited = _steps.First(step => step.Api == "agent.waitFor");

        Assert.Equal("passed", waited.Status.ToString().ToLowerInvariant());
        Assert.Equal("house-brain", waited.Model?.Provider);
        Assert.Equal("house-1", waited.Model?.Model);
        Assert.Equal("local", waited.Model?.Endpoint);
        Assert.Equal("executor/3", waited.Model?.AdapterVersion);
        Assert.Equal("policy-0.3", waited.Model?.PolicyVersion);
        Assert.True(waited.Model?.Calls > 0);
        Assert.Equal(TokenAccounting.Provider, waited.Model?.TokenAccounting);
        var extracted = _steps.First(step => step.Api == "agent.extract");
        Assert.Equal("house-brain", extracted.Model?.Provider);
        Assert.Equal("house-1", extracted.Model?.Model);
        Assert.Equal("executor/3", extracted.Model?.AdapterVersion);
        Assert.Equal("policy-0.3", extracted.Model?.PolicyVersion);
        Assert.Equal(TokenAccounting.AdapterUpperBound, extracted.Model?.TokenAccounting);
    }

    private async Task<E2ESession> StartAsync(IStepExecutor executor)
    {
        var late = new DocumentElement();
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(new DocumentWorld().Map("/", page =>
                    {
                        var count = 0;
                        page.Status("Counter").Text = "0";
                        page.Button("Increment", () => Interlocked.Increment(ref count));
                        late = page.Button("Late arrival");
                        late.Hidden = true;
                        _ = Task.Delay(400).ContinueWith(_ => late.Hidden = false, TaskScheduler.Default);
                    })),
                AgentExecutor = executor,
                BaseUrl = "https://counter.test",
                ProjectRoot = _root,
                TestTitle = "judges on the executor",
                CacheEnabled = false,
            }
        );
        await session.Screen.NavigateAsync("/");
        return session;
    }

    /// <summary>The screen a question carries.</summary>
    private static string Observed(ExecutorQuestion question)
    {
        var start = question.Prompt.IndexOf("button \"Increment\"", StringComparison.Ordinal);
        return start < 0 ? "" : question.Prompt[start..];
    }

    private sealed class CounterReading
    {
        public string Counter { get; set; } = "";
    }
}
