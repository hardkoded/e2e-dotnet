// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Upstream's <c>StepAccounting</c> (<c>agent/step-accounting.ts</c>): the clock, the budgets, and the books of one
/// dispatched step. Everything the runtime enforces against an executor is enforced here: the deadline and the stop that
/// ends the step, the action and model-call budgets, and the first hard stop, which outranks whatever the executor says
/// afterwards. The action slots are drawn on by replayed and live actions alike. <see cref="Recorder"/> holds the actions
/// the step took, in order, for its cache entry; the port has no step record, so the accounting keeps it.
/// </summary>
internal sealed class StepAccounting(int maxActions, int maxModelCalls, string api = "agent.act") : IExecutorBudgets
{
    private AttemptScope? _scope;
    private DateTimeOffset? _deadline;
    private TimeSpan _timeout;
    private bool _replaying;
    private CancellationToken _cancellation;
    private CancellationTokenSource? _stop;
    private AgentException? _hardStop;
    private TraceRecorder? _recorder;
    private int _prepaid;
    private bool _ended;

    /// <summary>The call the step is: the name its errors carry.</summary>
    public string Api => api;

    public int MaxActions => maxActions;

    public int MaxModelCalls => maxModelCalls;

    public TraceRecorder Recorder =>
        LazyInitializer.EnsureInitialized(ref _recorder, () =>
            new TraceRecorder(() => _scope?.Redactor ?? Redactor.None, maxActions: maxActions)
        );

    /// <summary>The one queue the step's observations and actions run in, in call order.</summary>
    public OperationQueue Queue { get; } = new();

    public int Used { get; private set; }

    public int ModelCalls { get; private set; }

    public bool Exhausted { get; private set; }

    /// <summary>The first budget, timeout, or cancel failure of the step. Runtime truth outranks the verdict.</summary>
    public AgentException? HardStop => Volatile.Read(ref _hardStop);

    public string Message =>
        api + " exhausted its action budget of " + maxActions.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Puts the step on a clock. <paramref name="stop"/> is cancelled on a hard stop other than a spent budget, so the executor
    /// and every engine operation of the step end with it. <paramref name="cancellation"/> is the caller's and the attempt's,
    /// without the step's own deadline.
    /// </summary>
    public void Attach(
        AttemptScope scope,
        TimeSpan timeout,
        CancellationToken cancellation,
        CancellationTokenSource stop
    )
    {
        _scope = scope;
        _timeout = timeout;
        // A step with no timeout has no deadline.
        _deadline =
            timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan ? DateTimeOffset.UtcNow + timeout : null;
        _cancellation = cancellation;
        _stop = stop;
    }

    /// <summary>Upstream's <c>MAX_TARGETED_ACTION_MS</c>: the longest one targeted action may run, whatever the action timeout is.</summary>
    private static readonly TimeSpan MaxTargetedAction = TimeSpan.FromMilliseconds(15_000);

    /// <summary>
    /// Upstream's <c>operation()</c>: <paramref name="context"/> bounded by <paramref name="actionTimeout"/> and by the time the step has
    /// left. Its origin is the test's while a recorded trace replays (<see cref="Replaying"/>), the agent's otherwise.
    /// </summary>
    internal OperationContext Operation(OperationContext context, TimeSpan actionTimeout) =>
        Stamped(Bounded(context, actionTimeout));

    /// <summary><see cref="Operation(OperationContext, TimeSpan)"/> carrying the caller's cancellation as upstream's <c>signal</c> (.NET-only: the token is a parameter, not a field of the step).</summary>
    internal OperationContext Operation(OperationContext context, TimeSpan actionTimeout, CancellationToken signal) =>
        Operation(context, actionTimeout) with
        {
            Signal = signal,
        };

    /// <summary>Upstream's <c>actionOperation()</c>: as <see cref="Operation(OperationContext, TimeSpan)"/>, with the targeted action capped at <see cref="MaxTargetedAction"/>.</summary>
    internal OperationContext ActionOperation(OperationContext context, TimeSpan actionTimeout) =>
        Stamped(Bounded(context, actionTimeout < MaxTargetedAction ? actionTimeout : MaxTargetedAction));

    /// <summary><see cref="ActionOperation(OperationContext, TimeSpan)"/> carrying the caller's cancellation as upstream's <c>signal</c> (.NET-only).</summary>
    internal OperationContext ActionOperation(
        OperationContext context,
        TimeSpan actionTimeout,
        CancellationToken signal
    ) => ActionOperation(context, actionTimeout) with { Signal = signal };

    /// <summary>True while a recorded trace replays: its actions are then the test's, not the model's (upstream's <c>replayingTrace</c>).</summary>
    internal bool ReplayingTrace => _replaying;

    /// <summary>Marks the span in which the step's actions come from a recorded trace (upstream's <c>replaying(active)</c>).</summary>
    internal void Replaying(bool active) => _replaying = active;

    // Upstream's boundedOperation: the timeout, or the time the step has left when that is shorter, at least 1 ms.
    private OperationContext Bounded(OperationContext context, TimeSpan timeout)
    {
        var within = timeout;
        if (_deadline is { } deadline && deadline - DateTimeOffset.UtcNow < within)
        {
            within = deadline - DateTimeOffset.UtcNow;
        }

        return context with
        {
            Timeout = Time.Between(within, TimeSpan.FromMilliseconds(1), Time.Unbounded),
        };
    }

    private OperationContext Stamped(OperationContext context) =>
        _replaying ? context with { Origin = OperationOrigin.Test } : context;

    /// <summary>Whether the books are closed.</summary>
    public bool Closed => _ended;

    /// <summary>Closes the books: what an executor that outlived the step reports afterwards belongs to no step.</summary>
    public void Close() => _ended = true;

    /// <summary>The token the step's own work runs under: it ends on a cancel and on every hard stop, a timeout included.</summary>
    public CancellationToken Token => _stop?.Token ?? CancellationToken.None;

    public int ActionsUsed() => Used;

    public int RemainingMs()
    {
        if (_deadline is not { } deadline)
        {
            return int.MaxValue;
        }

        var remaining = (deadline - DateTimeOffset.UtcNow).TotalMilliseconds;
        return remaining <= 0 ? 0
            : remaining >= int.MaxValue ? int.MaxValue
            : (int)remaining;
    }

    /// <summary>
    /// Records the first hard stop. A timeout and a cancel also end the step's token: there is nothing left for the executor to
    /// say. A spent budget does not: the executor may still catch it and conclude with its own analysis, which the verdict
    /// mapping stamps with the runtime code, bounded by the deadline either way.
    /// </summary>
    public AgentException Fatalize(AgentException error)
    {
        Interlocked.CompareExchange(ref _hardStop, error, null);
        if (!string.Equals(error.Code, "STEP_BUDGET_EXHAUSTED", StringComparison.Ordinal))
        {
            try
            {
                _stop?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The step already ended.
            }
        }

        return error;
    }

    /// <summary>The timeout of the step as the error says it. Upstream's <c>STEP_TIMEOUT</c> message.</summary>
    public AgentException TimedOut() =>
        new(
            "STEP_TIMEOUT",
            api
                + " exceeded its "
                + _timeout.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)
                + " ms timeout",
            blocked: true
        );

    /// <summary>Fails when the step is cancelled, out of time, or already hard-stopped, and records the hard stop.</summary>
    /// <param name="cause">The failure being handled when the clock is checked, which a timeout then carries (see <see cref="Phases.CheckStepClock"/>).</param>
    public void Checkpoint(Exception? cause = null)
    {
        if (_hardStop is { } firstStop && (_stop?.IsCancellationRequested ?? false))
        {
            throw firstStop;
        }

        var signal = _cancellation.IsCancellationRequested ? _cancellation : _scope?.Token() ?? CancellationToken.None;
        try
        {
            Phases.CheckStepClock(
                signal,
                new Deadline(_deadline ?? DateTimeOffset.MaxValue),
                api,
                (long)_timeout.TotalMilliseconds,
                cause
            );
        }
        catch (AgentException error)
        {
            throw Fatalize(error);
        }
    }

    /// <summary>Takes one action slot if the budget has one. A replay that runs out hands the step over rather than failing it.</summary>
    public bool TryReserve()
    {
        if (Used >= maxActions)
        {
            Exhausted = true;
            return false;
        }

        Used++;
        return true;
    }

    /// <summary>
    /// Takes one action slot for the tool call the tool loop is about to make, before the call is checked, so a call the
    /// loop turns away costs a slot as before. The one dispatcher action it makes spends the slot. False when the budget is spent.
    /// </summary>
    public bool TryPrepay()
    {
        if (!TryReserve())
        {
            return false;
        }

        _prepaid++;
        return true;
    }

    /// <summary>Gives back the prepaid slot if the dispatcher has not taken it, for a call upstream turns away before it takes one.</summary>
    public void RefundPrepaid()
    {
        if (_prepaid > 0)
        {
            _prepaid = 0;
            Used--;
        }
    }

    /// <summary>Drops a slot the call never spent.</summary>
    public void ClearPrepaid() => _prepaid = 0;

    /// <summary>
    /// Claims a slot before any side effect, for grammar actions and project tools alike. A failed action was still an
    /// attempt, so the slot is spent either way. Throws <c>STEP_BUDGET_EXHAUSTED</c> once the budget is spent.
    /// </summary>
    public void Reserve()
    {
        Checkpoint();
        if (_ended)
        {
            throw new AgentException("CANCELLED", "the step has ended");
        }

        if (_prepaid > 0)
        {
            _prepaid--;
            return;
        }

        if (!TryReserve())
        {
            throw Fatalize(new AgentException("STEP_BUDGET_EXHAUSTED", Message, blocked: true));
        }
    }

    public void RecordModelCall(ExecutorModelCall? usage = null)
    {
        // An executor the step abandoned can still report late. The step it belonged to is closed.
        if (_ended)
        {
            return;
        }

        ModelCalls++;
        if (_scope is { } scope)
        {
            scope.Steps.AddModelCall(usage);
            scope.ModelCalls++;
            scope.InputTokens += usage?.InputTokens ?? 0;
            scope.OutputTokens += usage?.OutputTokens ?? 0;
        }

        if (ModelCalls > maxModelCalls)
        {
            throw Fatalize(
                new AgentException(
                    "STEP_BUDGET_EXHAUSTED",
                    api + " exhausted its model-call budget of " + maxModelCalls.ToString(CultureInfo.InvariantCulture),
                    blocked: true
                )
            );
        }
    }

    /// <summary>
    /// Upstream's <c>StepAccounting.modelInfo</c>: the provenance an executor's step reports once it has made at least one model
    /// call. The executor's name stands in for a provider or model no call named (not the provider of a
    /// <see cref="IToolLoopExecutor"/>, whose calls go to a model that the report names as a judgment does), the endpoint is <c>provider-default</c>, the
    /// adapterVersion <c>executor/&lt;name&gt;@&lt;version&gt;</c> and the policyVersion <c>&lt;name&gt;/&lt;version&gt;</c>, with
    /// <c>0</c> when the executor has no version. The step recorder fills the token usage and keeps a provider and model a call
    /// already reported.
    /// </summary>
    public StepModelInfo? ModelInfo(IStepExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(executor);
        if (ModelCalls == 0)
        {
            return null;
        }

        var version = executor.Version ?? "0";
        return new StepModelInfo
        {
            Provider = executor is IToolLoopExecutor ? null : executor.Name,
            Model = executor.Name,
            Endpoint = "provider-default",
            AdapterVersion = "executor/" + executor.Name + "@" + version,
            PolicyVersion = executor.Name + "/" + version,
        };
    }

    /// <summary>Whether the step records its trace, so its tool calls need the checks a recording takes (upstream's <c>trace.recording</c>).</summary>
    public bool TraceRecording { get; set; }

    /// <summary>The step's cache session (upstream's <c>options.trace()</c>): the action dispatcher reaches its recording hooks through it.</summary>
    internal StepTraceSession? Trace { get; set; }

    /// <summary>Tells the cache session a project tool was called, a gap or a call alike (upstream's <c>calledStopTool</c> in <c>StepTraceSession.recordGap</c> and <c>recordToolCall</c>).</summary>
    public Action<string>? ToolCalled { get; set; }

    /// <summary>Tells the cache session an action failed after it may have reached the app (upstream's <c>trace.markUnconfirmedAction</c>).</summary>
    public Action? ActionUnconfirmed { get; set; }

    /// <summary>
    /// Whether a trace replay finds this project tool: one of the agent's configured tools or of this <c>agent.act</c> call, under this name
    /// (upstream's <c>replaysTool</c> of <c>ActionDispatcherOptions</c>). A call is recorded to replay only then, so a tool an executor brought
    /// itself, which no replay can find, is a gap, whatever its name.
    /// </summary>
    public Func<string, bool>? ReplaysTool { get; set; }

    /// <summary>Runs one project tool for the step (upstream's <c>dispatcher.runTool</c>): the dispatcher, once the step machinery is built.</summary>
    internal ActionDispatcher? ToolRunner { get; set; }

    /// <summary>
    /// Upstream's <c>budgets.runTool</c>: runs one project tool under the step's accounting. A mutating tool takes an action slot and is
    /// recorded as a gap; every call is a step event. Executors reach it through <see cref="IExecutorBudgets"/>, which has no input.
    /// </summary>
    public Task<T> RunToolAsync<T>(string name, bool mutates, Func<Task<T>> body) =>
        RunToolAsync(name, mutates, null, body);

    /// <summary>
    /// Upstream's <c>runProjectTool</c>: runs a project tool through <see cref="RunToolAsync{T}(string, bool, Func{Task{T}})"/>. A read-only
    /// one a trace replay may run again hands over its <paramref name="replay"/>: its input and the check that the replay can feed that input
    /// back, which runs only while the step records. Budgets no step built run the call without it, which records a replay-ending gap.
    /// </summary>
    public Task<T> RunToolAsync<T>(string name, bool mutates, ToolReplay? replay, Func<Task<T>> body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(body);
        return (ToolRunner ?? throw new InvalidOperationException("The step machinery is not built.")).RunToolAsync(
            name,
            mutates,
            replay,
            body
        );
    }

    /// <summary>Records a project-tool call as a gap (upstream's <c>trace.recordGap</c> reaching <c>recorder.recordGap</c>), the call told to the cache session first.</summary>
    internal RecordedAction RecordGap(string toolName, DerivedReason? derived = null)
    {
        ToolCalled?.Invoke(toolName);
        return Recorder.RecordGap(toolName, derived);
    }

    /// <summary>
    /// Upstream's <c>StepTraceSession.recordToolCall</c>: records a read-only project-tool call that has ended, a replayable call when
    /// <paramref name="completed"/> is given, else a gap, with the rule that made its input this run's data when one did. A read-only call
    /// changes nothing, so it is no repair after an end-mismatch.
    /// </summary>
    internal void RecordToolCall(string toolName, CompletedToolCall? completed, DerivedReason? derived)
    {
        ToolCalled?.Invoke(toolName);
        Recorder.RecordToolCall(toolName, completed, derived);
    }

    /// <summary>
    /// Whether the runtime's own accounting corroborates a runtime code. Runtime codes are assigned by the runtime: the recorded
    /// hard stop vouches directly, and the clock, the budgets, and the cancellation vouch for an executor that saw exhaustion
    /// before the context machinery did.
    /// </summary>
    public bool Vouches(string code)
    {
        if (string.Equals(HardStop?.Code, code, StringComparison.Ordinal))
        {
            return true;
        }

        return code switch
        {
            "CANCELLED" => _cancellation.IsCancellationRequested || (_scope?.Token().IsCancellationRequested ?? false),
            "STEP_TIMEOUT" => _deadline is { } deadline && DateTimeOffset.UtcNow >= deadline,
            "STEP_BUDGET_EXHAUSTED" => Used >= maxActions || ModelCalls >= maxModelCalls,
            _ => false,
        };
    }

    public AgentException Stop(string? summary)
    {
        return new AgentException(
            "STEP_BUDGET_EXHAUSTED",
            string.IsNullOrEmpty(summary) ? Message + "." : Message + ": " + summary,
            blocked: true
        );
    }
}
