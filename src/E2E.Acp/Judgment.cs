// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp;

/// <summary>
/// <c>WaitFor</c> and <c>Extract</c> on the agent (upstream's <c>judgment.ts</c>): one more session per test attempt, with no tools,
/// started by the attempt's first question and closed when the attempt ends. Apart from the step session, so a judgment never reads what
/// a step did and can never act. The runner sends the evidence in each question and validates the reply.
/// </summary>
internal static class Judgment
{
    private const string Rules =
        "This conversation answers questions about the screens of a real application under an end-to-end test, one question per message.\n"
        + "Each message stands alone: answer from the evidence in that message only, never from an earlier one.\n"
        + "You have no tools and need none. Reply with exactly the JSON value the message asks for and nothing else.";

    /// <summary>
    /// How much one session is sent before the next question starts a fresh agent. Every question carries a whole screen and none reads an
    /// earlier one, so a long <c>WaitFor</c> would otherwise fill the agent's context with screens nothing looks at again.
    /// </summary>
    private const int SessionBytes = 400_000;

    /// <summary><see cref="IStepExecutor.AnswerAsync"/> for one executor. Upstream's <c>createAnswer</c>.</summary>
    public static Func<ExecutorQuestion, CancellationToken, Task<ExecutorAnswer>> CreateAnswer(
        Func<CancellationToken, Task<AgentLaunch>> launch,
        Action registerLogin
    )
    {
        var memoryKey = "E2E.Acp.judgment." + Guid.NewGuid().ToString("N");
        return (question, token) =>
        {
            var judging = JudgingOf(question.Attempt.Memory, memoryKey);

            // A session takes one prompt at a time, so each question waits for the one before it.
            var turn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var previous = Interlocked.Exchange(ref judging.Last, turn.Task);
            return AnswerAfterAsync(judging, previous, turn, question, launch, registerLogin, token);
        };
    }

    private static async Task<ExecutorAnswer> AnswerAfterAsync(
        Judging judging,
        Task previous,
        TaskCompletionSource turn,
        ExecutorQuestion question,
        Func<CancellationToken, Task<AgentLaunch>> launch,
        Action registerLogin,
        CancellationToken token
    )
    {
        try
        {
            await previous.ConfigureAwait(false);

            // A question that ran out of time while it waited leaves the session to the next one.
            token.ThrowIfCancellationRequested();
            return await AskAsync(
                    judging,
                    Hold(judging, question, launch, registerLogin, token),
                    question,
                    registerLogin,
                    token
                )
                .ConfigureAwait(false);
        }
        finally
        {
            turn.TrySetResult();
        }
    }

    private static Judging JudgingOf(IDictionary<string, object?> memory, string key)
    {
        lock (memory)
        {
            if (memory.TryGetValue(key, out var existing) && existing is Judging kept)
            {
                return kept;
            }

            var judging = new Judging();
            memory[key] = judging;
            return judging;
        }
    }

    /// <summary>The attempt's judgment session, started on its first question and again after one that closed it.</summary>
    private static HeldSession Hold(
        Judging judging,
        ExecutorQuestion question,
        Func<CancellationToken, Task<AgentLaunch>> launch,
        Action registerLogin,
        CancellationToken token
    )
    {
        if (judging.Held is { Closed: false } existing)
        {
            return existing;
        }

        HeldSession? held = null;
        held = HeldSession.Hold(
            new HoldSpec(
                launch,
                [],
                question.Attempt,
                token,
                // A tool of the agent's own ends the turn, and the answer then fails on what the turn reports. One run after a turn ended has no answer to fail, so no later question gets this conversation.
                title =>
                {
                    if (Volatile.Read(ref judging.Asking) == 1)
                    {
                        _ = held?.Cancel();
                    }
                    else
                    {
                        held?.Close();
                    }
                },
                registerLogin
            )
        );
        judging.Held = held;
        judging.Sent = 0;
        return held;
    }

    private static async Task<ExecutorAnswer> AskAsync(
        Judging judging,
        HeldSession held,
        ExecutorQuestion question,
        Action registerLogin,
        CancellationToken token
    )
    {
        var session = await held.StartedAsync(token, Secrecy.RedactProviderKeys).ConfigureAwait(false);
        if (question.Images.Count > 0 && !session.AcceptsImages)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "the ACP agent takes no images in a prompt, so it cannot answer from a screenshot: turn vision off"
            );
        }

        // The runner redacted the evidence; only a key the agent's start made known since is left to catch.
        var text = Secrecy.RedactProviderKeys(
            string.Join(
                "\n\n",
                new[] { held.Introduced ? null : Rules, question.System, question.Prompt }.Where(part =>
                    part is not null
                )
            )
        );
        held.Introduced = true;
        var encoded = question.Images.Select(image => Turns.EncodeImage(image.Data, image.MediaType)).ToList();
        Volatile.Write(ref judging.Asking, 1);
        try
        {
            // The agent renews a login between turns: registered once the turn settles, before anything it said is redacted and returned.
            TurnReport report;
            try
            {
                report = await session.PromptAsync(text, encoded).WaitAsync(token).ConfigureAwait(false);
            }
            finally
            {
                registerLogin();
            }

            if (report.Ran.Count > 0)
            {
                throw new AgentException(
                    "POLICY_DENIED",
                    $"The agent ran a tool of its own while answering ({string.Join(", ", report.Ran)}); a judgment reads only what the runner sent."
                );
            }

            if (report.StopReason == "refusal")
            {
                throw new AgentException("MODEL_REFUSED", "The ACP agent refused to answer the question");
            }

            judging.Sent +=
                System.Text.Encoding.UTF8.GetByteCount(text) + question.Images.Sum(image => (long)image.Data.Length);
            if (judging.Sent > SessionBytes)
            {
                held.Close();
            }

            return Turns.Answer(session, report, Secrecy.RedactProviderKeys(report.Text));
        }
        catch (Exception error)
        {
            // A turn that was cut short or failed leaves the conversation in an unknown state: the next question starts a fresh agent.
            held.Close();
            token.ThrowIfCancellationRequested();
            if (error is AgentException)
            {
                throw;
            }

            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                $"The ACP agent session failed: {Secrecy.RedactProviderKeys(error.Message)}",
                error
            );
        }
        finally
        {
            Volatile.Write(ref judging.Asking, 0);
        }
    }

    /// <summary>What an attempt's memory keeps for its judgments.</summary>
    private sealed class Judging
    {
        /// <summary>The session; one that is closed (a turn it could not finish, its size) is replaced by the next question.</summary>
        public HeldSession? Held;

        /// <summary>What <see cref="Held"/> was sent so far.</summary>
        public long Sent;

        /// <summary>Whether a question's turn is in flight, as 1 or 0.</summary>
        public int Asking;

        /// <summary>The turn of the last question asked: the next one waits for it.</summary>
        public Task Last = Task.CompletedTask;
    }
}
