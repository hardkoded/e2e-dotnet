// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// Upstream's <c>run/worker-models.ts</c>: an agent's model is checked once per worker, when the first test acquires that agent. A failure is
/// reported once, to abort the run, instead of surfacing as one blocked step per test. Models are shared across every agent that holds the
/// same model instance: the port's <see cref="IAgentModel"/> is already upstream's adapter, so <see cref="Build"/> hands the instance back
/// where upstream's builds one adapter per model instance.
/// </summary>
internal sealed class WorkerModels
{
    private readonly Action<E2EException>? _onFailure;
    private readonly HashSet<ResolvedAgent> _checked = [];
    private readonly Lock _gate = new();
    private E2EException? _failure;

    /// <summary>
    /// <paramref name="onFailure"/> takes a run's first model failure, which every later preflight rethrows so the run aborts once. Without it, as in
    /// a program, nothing is remembered: a failure is the call's own, and another agent, or the same one called again, checks its model afresh.
    /// </summary>
    public WorkerModels(Action<E2EException>? onFailure = null) => _onFailure = onFailure;

    /// <summary>
    /// Checks an agent's model on its first use and rethrows a failure on every later one; <paramref name="name"/> is the agent's key, which a
    /// missing model names. A custom executor with no model configured is exempt: its <c>act</c> steps need none, and judgment methods run on it
    /// when it answers questions, else fail on first use.
    /// </summary>
    public void Preflight(ResolvedAgent agent, string name)
    {
        ArgumentNullException.ThrowIfNull(agent);
        E2EException? raised = null;
        E2EException? remembered;
        lock (_gate)
        {
            if (_checked.Add(agent) && (agent.Executor is null || agent.Model is not null))
            {
                try
                {
                    // Same instance, same model: a judge that is the model costs nothing.
                    Build(agent.Model, name);
                    Build(agent.Judge, name);
                }
                catch (Exception cause) when (cause is not OperationCanceledException)
                {
                    var failure = Classify(cause);
                    if (_onFailure is null)
                    {
                        _checked.Remove(agent);
                        throw failure;
                    }

                    _failure = failure;
                    raised = failure;
                }
            }

            remembered = _failure;
        }

        if (raised is not null)
        {
            _onFailure!(raised);
        }

        if (remembered is not null)
        {
            throw remembered;
        }
    }

    /// <summary>A model the provider refused, met by a step's call: reported to the run once, and every later preflight rethrows it; a program's is not remembered.</summary>
    public void UnservedModel(E2EException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        lock (_gate)
        {
            if (_failure is not null || _onFailure is null)
            {
                return;
            }

            _failure = error;
        }

        _onFailure(error);
    }

    /// <summary>
    /// The model an agent's judgments call in one attempt: its judge model, else its executor when that answers questions itself. With
    /// neither, the failure names the agent <paramref name="name"/>.
    /// </summary>
    public IAgentModel Judge(ResolvedAgent agent, string name, ExecutorAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(agent);
        return ExecutorJudge.AnsweringExecutor(agent) is { } executor
            ? ExecutorJudge.Create(executor, attempt)
            : Build(agent.Judge, name);
    }

    /// <summary>The model for one resolved agent slot; two agents that hold the same instance share it. A missing one names the agent <paramref name="name"/>.</summary>
    public IAgentModel Build(IAgentModel? model, string name) => model ?? throw ResolvedAgent.MissingModelError(name);

    private static E2EException Classify(Exception cause) =>
        cause as E2EException
        ?? AgentError.ToAgentError(cause) as E2EException
        ?? new AgentException("ACTION_FAILED", cause.Message, cause);
}
