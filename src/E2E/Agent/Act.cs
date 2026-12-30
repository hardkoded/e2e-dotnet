// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

// The harness of an act step (upstream's agent/act.ts, step-cache.ts): the budget, the cache replay and recording, and the
// verdict the step ends with. What thinks is the step's executor (see Executor.cs), which a built-in tool loop is.
public sealed partial class Agent
{
    /// <summary>The most characters a verdict's summary keeps. Upstream's <c>MAX_SUMMARY_CHARS</c>.</summary>
    private const int MaxSummaryChars = 2_000;

    /// <summary>How long an executor that was told to stop gets to unwind before the runtime settles the step without it.</summary>
    private static readonly TimeSpan ExecutorUnwindGrace = TimeSpan.FromSeconds(1);

    /// <summary>Default exploration ceilings, capped by the configured agent limits (upstream's <c>EXPLORATION_MAX_ACTIONS</c> and <c>EXPLORATION_MAX_MODEL_CALLS</c>).</summary>
    private const int ExplorationMaxActions = 10;

    private const int ExplorationMaxModelCalls = 6;

    private Task<ActResult> RunActStepAsync(
        string instruction,
        ActOptions? options,
        CancellationToken cancellationToken
    )
    {
        ActParams.RequireInstruction(instruction, "agent.act");
        CheckInstruction(instruction);
        ActParams.Validate(options?.Params, "agent.act");
        var tools = ResolvedAgent.ResolveCallTools(options?.Tools, "agent.act options");
        var agent = Select(options?.Agent);
        if (tools is not null && agent.Executor is { Tools: false } unsupported)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "agent.act tools (ActOptions.Tools) are not supported with the executor "
                    + "\""
                    + unsupported.Name
                    + "\""
                    + ": an executor takes them by declaring Tools => true"
            );
        }

        return StepAsync("agent.act", instruction, agent, verifies: false, () => DispatchStepAsync(
                new StepSpec
                {
                    Kind = ExecutorStepKind.Act,
                    Instruction = instruction,
                    Params = options?.Params,
                    Timeout = options?.Timeout,
                    MaxSteps = options?.MaxSteps,
                    MaxModelCalls = options?.MaxModelCalls,
                    Tools = tools,
                    OnAction = options?.OnAction,
                    OnBeforeAction = options?.OnBeforeAction,
                },
                agent,
                cancellationToken
            ));
    }

    /// <summary>
    /// Runs one agent call as a recorded step of the attempt (upstream's <c>runtime.steps.run('agent', ...)</c>). A failed call keeps its
    /// explanation on the step, so the steps after it read why it ended. A judgment (assert, waitFor) is a verification step.
    /// </summary>
    private Task<T> StepAsync<T>(string api, string label, ResolvedAgent agent, bool verifies, Func<Task<T>> body) =>
        _scope.Steps.RunAsync(
            StepKind.Agent,
            api,
            label,
            async () =>
            {
                try
                {
                    return await body().ConfigureAwait(false);
                }
                catch (AgentException ex)
                {
                    _scope.Steps.AttachAgentDetails(
                        new StepAgentDetails { Explanation = ex.VerdictSummary ?? ex.Message }
                    );
                    throw;
                }
            },
            new StepRunOptions { Verifies = verifies, Agent = agent.Name }
        );

    /// <inheritdoc cref="StepAsync{T}(string, string, ResolvedAgent, bool, Func{Task{T}})"/>
    private Task StepAsync(string api, string label, ResolvedAgent agent, bool verifies, Func<Task> body) =>
        StepAsync(api, label, agent, verifies, async () =>
        {
            await body().ConfigureAwait(false);
            return true;
        });

    /// <summary>
    /// Upstream's <c>runAssertStep</c>: runs one <c>assert</c> through the executor socket. Used when a custom executor is configured or
    /// exploration is requested. The brain that plans the flows judges the assertions too, so swapping brains swaps all the thinking.
    /// <c>Screenshot</c> is evidence the runtime takes after the verdict, so it is honored here as on the built-in path. <c>Vision</c> is
    /// what the executor's model sees, so it reaches only an executor that declares <see cref="IStepExecutor.Vision"/>.
    /// </summary>
    private async Task RunAssertStepAsync(
        string statement,
        AssertOptions? options,
        ResolvedAgent agent,
        CancellationToken cancellationToken
    )
    {
        var requestedVision = options?.Vision;
        var vision = ResolveVision(requestedVision ?? VisionMode.Off);
        var custom = agent.Executor is not null;
        if (requestedVision is not null && custom && !agent.Executor!.Vision)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "agent.assert vision (AssertOptions.Vision) is not supported with a custom executor: the executor decides what its model sees"
            );
        }

        var (timeout, maxSteps, maxModelCalls) = AssertionLimits(options, agent);
        await DispatchStepAsync(
                new StepSpec
                {
                    Kind = ExecutorStepKind.Assert,
                    Instruction = statement,
                    Params = options?.Params,
                    Timeout = timeout,
                    MaxSteps = maxSteps,
                    MaxModelCalls = maxModelCalls,
                    Screenshot = options?.Screenshot,
                    // Custom executors own their default evidence policy; the built-in loop enforces tree-only mode.
                    Vision = vision == VisionMode.Off && custom && requestedVision is null ? null : vision,
                },
                agent,
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Upstream's <c>stepTools</c>: the project tools a trace replay can run again: the agent's configured tools, and the ones this
    /// <c>agent.act</c> call passed, which replace a configured one of the same name as they do in the built-in agent's loop. A custom
    /// executor has no configured tools, so only the call's are here.
    /// </summary>
    private static IReadOnlyDictionary<string, AgentTool> StepTools(StepSpec spec, ResolvedAgent agent, bool custom)
    {
        var tools = new Dictionary<string, AgentTool>(StringComparer.Ordinal);
        if (!custom && agent.Tools is { } configured)
        {
            foreach (var (name, tool) in configured)
            {
                tools[name] = tool;
            }
        }

        if (spec.Tools is { } passed)
        {
            foreach (var (name, tool) in passed)
            {
                tools[name] = tool;
            }
        }

        return tools;
    }

    /// <summary>Upstream's <c>assertionLimits</c>: resolves exploration defaults without changing ordinary assertion limits.</summary>
    private static (TimeSpan? Timeout, int? MaxSteps, int? MaxModelCalls) AssertionLimits(
        AssertOptions? options,
        ResolvedAgent agent
    ) =>
        options?.Explore != true
            ? (options?.Timeout, null, null)
            : (
                options.Timeout ?? agent.JudgmentTimeout,
                options.MaxSteps ?? Math.Min(ExplorationMaxActions, agent.MaxSteps),
                options.MaxModelCalls ?? Math.Min(ExplorationMaxModelCalls, agent.MaxModelCalls)
            );

    /// <summary>
    /// Upstream's <c>dispatchAgentStep</c>: opens the step, tries a cached replay, hands the executor the step when the cache
    /// misses or diverges, settles its verdict, and stages the recording. An assert is a verification step: its passing is
    /// what confirms the recordings staged before it.
    /// </summary>
    private async Task<ActResult> DispatchStepAsync(
        StepSpec spec,
        ResolvedAgent agent,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await DispatchCoreAsync(spec, agent, cancellationToken).ConfigureAwait(false);
        }
        catch (AgentException ex)
            when (string.Equals(ex.Code, "CANCELLED", StringComparison.Ordinal)
                && (cancellationToken.IsCancellationRequested || _scope.Token().IsCancellationRequested)
            )
        {
            // The caller's own cancel reads as cancellation, not as a failed step.
            throw new OperationCanceledException(
                ex.Message,
                ex,
                cancellationToken.IsCancellationRequested ? cancellationToken : _scope.Token()
            );
        }
    }

    private async Task<ActResult> DispatchCoreAsync(
        StepSpec spec,
        ResolvedAgent agent,
        CancellationToken cancellationToken
    )
    {
        var api = spec.Kind == ExecutorStepKind.Act ? "agent.act" : "agent.assert";
        var custom = agent.Executor is not null;
        var executor = agent.Executor
            ?? DefaultAgent.CreateBuiltInAgent(new BuiltInAgentOptions { System = agent.System, Tools = agent.Tools });
        var instruction = spec.Instruction;
        var maxCalls = Budget(spec.MaxModelCalls, agent.MaxModelCalls, "MaxModelCalls");
        var timeout = ResolveTimeout(
            spec.Timeout,
            spec.Kind == ExecutorStepKind.Act ? _scope.StepTimeout : agent.JudgmentTimeout
        );

        // What every turn resends, which the observation is cut around: the context, the prior-step ledger, and the instruction.
        var ledger = E2E.Ledger.SerializeLedger(
            E2E.Ledger.ProjectPriorSteps(_scope.Steps.Completed()),
            E2E.Ledger.MaxLedgerBytes
        );
        var stepIndex = _scope.NextStepIndex();
        // An assert changes no state, so its secrets are named to the executor but never fillable.
        var declared = spec.Kind == ExecutorStepKind.Act ? ActParams.SecretsIn(spec.Params) : [];
        if (spec.Kind == ExecutorStepKind.Act)
        {
            _scope.Remember(spec.Params);
        }

        // The fresh inputs typeParam fills and the cache binds; an assert fills nothing.
        var (inputParams, templates) = ActParams.RedactedInputs(
            spec.Kind == ExecutorStepKind.Act ? spec.Params : null,
            _scope.Redactor.Redact,
            api
        );
        var (budget, feed, bindings) = StepExecution.CreateStepExecution(
            _scope,
            new StepExecutionOptions(
                new StepAccountingOptions(Budget(spec.MaxSteps, agent.MaxSteps, "MaxSteps"), maxCalls, api),
                new ObservationFeedOptions(
                    agent.MaxObservationBytes,
                    agent.MaxInputTokens,
                    0,
                    agent.Context is null ? 0 : ModelAdapter.TokenUpperBound(agent.Context),
                    ledger.Bytes,
                    // An assertion that asked for the tree alone never shows pixels (upstream's `spec.vision !== false`).
                    PixelsAllowed: spec.Vision != VisionMode.Off && !_scope.IsFileApp
                ),
                new ActionDispatcherOptions(
                    () => declared,
                    instruction,
                    spec.Params is null ? null : ActParams.Projected(spec.Params),
                    spec.OnAction,
                    spec.OnBeforeAction,
                    ReadOnly: spec.Kind == ExecutorStepKind.Assert,
                    // A trace replay finds the tools of the agent and of this call; a tool an executor brought itself is a gap.
                    ReplaysTool: name => StepTools(spec, agent, custom).ContainsKey(name),
                    Templates: templates
                )
            )
        );
        var dispatcher = bindings.Actions;
        _feed = feed;

        // The caller's token and the attempt's end the step as a cancel. The step's own token also ends on any hard stop, so a timeout
        // and a cancel are told apart by what the budget recorded.
        using var outer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _scope.Token());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(outer.Token);
        using var clock = new CancellationTokenSource(timeout);
        using var expiry = clock.Token.Register(() => budget.Fatalize(budget.TimedOut()));
        var token = stop.Token;

        budget.Attach(_scope, timeout, outer.Token, stop);
        ActContext? context = null;
        StepTraceSession? session = null;
        // What a tool a replay runs again reads of the step: the same looks the executor will have, over a context of its own.
        var replayContext = new Lazy<ActContext>(() =>
            new ActContext(_scope, feed, budget, dispatcher, spec, agent, stepIndex, declared, ledger, null, null)
        );
        async Task<ReplayToolResult> ReplayToolAsync(ReplayToolCall call)
        {
            var tools = StepTools(spec, agent, custom);
            if (
                !tools.TryGetValue(call.Name, out var defined)
                || !defined.AppliesTo(_scope.EnginePlatform)
                || defined.ReplayCheck() is not { } check
                || call.Input is not JsonObject recorded
            )
            {
                return new ReplayToolResult(
                    ReplayToolStatus.Failed,
                    Why: $"tool \"{call.Name}\" is unavailable or changed"
                );
            }

            if (!await check(recorded).ConfigureAwait(false))
            {
                return new ReplayToolResult(
                    ReplayToolStatus.Failed,
                    Why: "recorded tool input no longer matches schema"
                );
            }

            // The tool gets a copy: it may change the input it was handed, and the recording keeps what it was.
            var input = (JsonObject)recorded.DeepClone();
            var toolContext = new AgentToolContext(replayContext.Value, mutates: false);
            var running = budget.RunToolAsync(call.Name, false, () =>
                Phases.InstrumentPhaseAsync(
                    new PhaseHost(_scope.Steps, _scope.Debug, _scope.Redactor.Redact),
                    new PhaseSpec(StepEventKind.Engine, Phases.Action, ActionNames.ProjectToolEventPrefix + call.Name),
                    () => defined.RunResultAsync(input, toolContext, token)
                )
            );
            JsonNode? output;
            try
            {
                // A tool that ignores cancellation cannot hold the step past its deadline: the stop token ends the wait.
                output = await running.WaitAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // The abandoned call may still fault later: observe it so it surfaces nowhere.
                _ = running.ContinueWith(
                    static task => task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                throw;
            }

            var plain = ToolCall.PlainToolOutput(output, _scope.Redactor.Redact, out var storable);
            return storable
                ? new ReplayToolResult(ReplayToolStatus.Ok, plain)
                : new ReplayToolResult(ReplayToolStatus.Gap, Why: "tool output cannot be cached");
        }
        try
        {
            // An act is cacheable unless its executor opted out. An assert must not change the app, so its recording would be empty.
            var actCache = _scope.ActCache();
            if (spec.Kind == ExecutorStepKind.Act && actCache is { } offCache && executor.Cache == ExecutorCache.Off)
            {
                // The previous act's key still chains into this one, so changing an earlier prompt invalidates later recordings.
                offCache.ClaimKey(Identity.ActKind, instruction, spec.Params, _scope.IdentityOf(agent));
            }

            if (spec.Kind == ExecutorStepKind.Act && executor.Cache != ExecutorCache.Off && actCache is { } cache)
            {
                var claimed = cache.ClaimKey(Identity.ActKind, instruction, spec.Params, _scope.IdentityOf(agent));
                session = new StepTraceSession(
                    new ActReplayHost(_scope, feed, budget, dispatcher, ReplayToolAsync, token),
                    new StepCacheOptions
                    {
                        Cache = cache.Store,
                        Replaying = active => budget.Replaying(active),
                        Write = cache.Mode == CacheMode.ReadWrite,
                        Strict = cache.Strict is not null,
                        StrictAdvice = cache.Strict?.Advice ?? "",
                        RecordAdvice = cache.Strict?.RecordAdvice ?? "",
                        ReplayEligible = cache.ReplayEligible,
                        Claim = new ClaimedKey(
                            claimed.Key,
                            Provenance(
                                cache.TestId,
                                instruction,
                                spec.Params,
                                claimed.CallIndex,
                                agent.Name,
                                claimed.Context,
                                _scope.Actor
                            )
                        ),
                        Step = _scope.Steps.TrackCompletion(),
                        Instruction = instruction,
                        Params = spec.Params,
                        Inputs = new StepInputs(templates, _scope.Redactor.Redact(instruction), inputParams),
                        Recorder = budget.Recorder,
                        AppOrigin = _scope.AppOrigin,
                        AssertionTimeout = _scope.AssertionTimeout,
                        GetSettledAlerts = () => cache.SettledAlerts,
                        SetSettledAlerts = alerts => cache.SettledAlerts = alerts,
                    }
                );
                budget.Trace = session;
                budget.TraceRecording = cache.Mode == CacheMode.ReadWrite;
                budget.ToolCalled = session.NoteToolCall;
                budget.ActionUnconfirmed = session.MarkUnconfirmedAction;
                if (cache.Staged is { } staged)
                {
                    lock (staged)
                    {
                        staged.Add(session.Pending);
                    }
                }
                else
                {
                    _scope.Acts.Add(session.Pending);
                }
            }

            // The baseline a recording's delta is read from, the screen a replay starts on, and the built-in agent's first look:
            // a settled screen, as upstream's start capture is. An executor that brings its own eyes owes the cache nothing
            // when the screen cannot be read: it runs, and nothing is recorded.
            StepVerdict? replayed;
            try
            {
                replayed = session is null ? null : await BeginAsync(session).ConfigureAwait(false);
            }
            catch (E2EException ex) when (ex.Code == "UNSUPPORTED_CAPABILITY")
            {
                // A screen the session cannot read (UNSUPPORTED_CAPABILITY) ends the step as the agent's own look at it does.
                throw ToAgentException(ex, budget);
            }

            // Upstream's dispatchStep: reached under strict only by a step with no cache session, since the session fails every step it
            // does not finish.
            if (session is null && spec.Kind == ExecutorStepKind.Act && actCache?.Strict is not null)
            {
                throw new AgentException(
                    "REPLAY_MISSING",
                    $"executor \"{executor.Name}\" declares cache: 'off', so this step has no recording, and cache.strict hands no step to the agent; run this executor without cache.strict, or use one that records"
                );
            }

            var recorder = budget.Recorder;
            if (replayed is { } finished)
            {
                _scope.Steps.AttachAgentDetails(new StepAgentDetails { Explanation = finished.Summary });
                await session!.ConcludeAsync(StepOutcome.Passed).ConfigureAwait(false);
                return new ActResult
                {
                    Summary = finished.Summary,
                    Cache = session.CacheInfo,
                    ModelCalls = 0,
                    Actions = budget.Used,
                };
            }

            RequireLiveModel(agent, api);

            var start = session?.Start;
            if (start is null && !custom)
            {
                try
                {
                    start = feed.PreparedOf(await feed.ObserveAsync(SettleMode.HeldStill, token).ConfigureAwait(false));
                }
                catch (E2EException ex) when (ex.Code == "UNSUPPORTED_CAPABILITY")
                {
                    throw ToAgentException(ex, budget);
                }
            }

            // The screen the step began on is stale once a replay acted, so the executor takes a fresh look.
            var prefix = session?.ReplayedPrefix;
            context = new ActContext(
                _scope,
                feed,
                budget,
                dispatcher,
                spec,
                agent,
                stepIndex,
                declared,
                ledger,
                prefix is not null && recorder.RecordedCount > 0 ? null : start,
                prefix,
                session is { Recording: true } ? session.RecordChecks : null,
                session is null ? null : () => session.VerifyOnly
            );
            StepVerdict verdict;
            try
            {
                verdict = await RunExecutorAsync(executor, context, budget, stop, outer.Token).ConfigureAwait(false);
                // A verdict that comes after the caller's cancel is not trusted over it.
                outer.Token.ThrowIfCancellationRequested();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || budget.HardStop is not null)
            {
                throw SettleThrown(ToAgentException(ex, budget), budget, executor, spec.Kind);
            }

            verdict = ValidateVerdict(
                verdict,
                executor.Name,
                text => _scope.Redactor.Redact(text),
                [.. templates.Select(template => template.Value)]
            );

            // Evidence for an assert is taken after the verdict, on a pass and on a failure alike.
            var kept =
                spec.Kind == ExecutorStepKind.Assert
                && spec.Screenshot != false
                && !_scope.IsFileApp
                && budget.HardStop is null
                    ? await KeepBoundedEvidenceAsync(budget, outer.Token, cancellationToken).ConfigureAwait(false)
                    : null;
            Settle(verdict, budget, spec, executor, kept, api, out var summary);
            if (summary.Length > 0)
            {
                _scope.Steps.AttachAgentDetails(new StepAgentDetails { Explanation = summary });
            }

            if (spec.Kind == ExecutorStepKind.Assert)
            {
                _scope.MarkVerified();
                return new ActResult
                {
                    Summary = summary,
                    ModelCalls = budget.ModelCalls,
                    Actions = budget.Used,
                };
            }

            if (session is not null)
            {
                // A read the verdict did not wait for still ran before it: the recording ends at its gap.
                dispatcher.CutToolCalls();
                await session
                    .ConcludeAsync(StepOutcome.Passed, summary, agent.Model?.Name, verdict.Verify)
                    .ConfigureAwait(false);
            }

            return new ActResult
            {
                Summary = summary,
                Cache = session?.CacheInfo,
                ModelCalls = budget.ModelCalls,
                Actions = budget.Used,
            };
        }
        catch (Exception ex)
        {
            if (session is not null)
            {
                var concluded = ex is OperationCanceledException && budget.HardStop is { } cancelled ? cancelled : ex;
                await session.ConcludeAsync(StepTraceSession.FailedStepOutcome(concluded)).ConfigureAwait(false);
            }

            if (
                budget.HardStop is { } hardStop
                && (ex is OperationCanceledException || ex is EngineException { Code: EngineErrorCodes.Cancelled })
            )
            {
                // The clock or a cancel ended the step while it looked at the screen or replayed a recording.
                throw AsAssertionError(hardStop, spec.Kind);
            }

            throw;
        }
        finally
        {
            budget.Close();
            _scope.Steps.AttachAgentDetails(
                new StepAgentDetails
                {
                    Metrics = new StepMetrics
                    {
                        ModelCalls = budget.ModelCalls,
                        ActionSteps = budget.Used,
                        ContextBytes = agent.Context is null
                            ? 0
                            : System.Text.Encoding.UTF8.GetByteCount(agent.Context),
                        LedgerBytes = context?.LedgerBytes ?? 0,
                        ObservationBytes = feed.MaxObservationBytes,
                        PixelBytes = feed.PixelBytes,
                    },
                    Model = budget.ModelInfo(executor),
                    Cache = session?.CacheInfo,
                    Turns = context?.Turns,
                    ObservationTruncated = feed.ReportDetails().ObservationTruncated,
                    VisionInput = feed.ReportDetails().VisionInput,
                    VisionDegraded = feed.ReportDetails().VisionDegraded,
                    ObservationRevision = feed.Latest?.Revision is { Length: > 0 } revision ? revision : null,
                }
            );
            context?.WriteTranscript();
        }
    }

    // The evidence of a judgment an executor made, best effort and bounded as upstream bounds it: it waits no longer than one action may
    // take, or than the step has left, and a capture that outlives that is abandoned, so the verdict stands without it.
    private async Task<string?> KeepBoundedEvidenceAsync(
        StepAccounting budget,
        CancellationToken attempt,
        CancellationToken cancellationToken
    )
    {
        var bound = TimeSpan.FromMilliseconds(Math.Min(_scope.ActionTimeout.TotalMilliseconds, budget.RemainingMs()));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(attempt);
        limit.CancelAfter(bound);
        var capture = KeepEvidenceAsync(limit.Token, cancellationToken);
        try
        {
            return await capture.WaitAsync(bound, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _ = capture.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            return null;
        }
    }

    // Opens the step's cache session, and counts how the cache took it, even when strict mode ends the step there.
    private async Task<StepVerdict?> BeginAsync(StepTraceSession session)
    {
        try
        {
            return await session.BeginAsync().ConfigureAwait(false);
        }
        finally
        {
            switch (session.CacheInfo?.Mode)
            {
                case "missed":
                    _scope.Missed++;
                    break;
                case "agent-concluded":
                    _scope.HandedOff++;
                    break;
                case "self-finalized":
                    _scope.Replayed++;
                    break;
            }
        }
    }

    /// <summary>
    /// Runs the executor against the step's clock. An executor that ignores every call to the context still cannot outlive the
    /// deadline: once the step is stopped it gets <see cref="ExecutorUnwindGrace"/> to unwind, and then the runtime settles the step
    /// without it and abandons what it was doing.
    /// </summary>
    private static async Task<StepVerdict> RunExecutorAsync(
        IStepExecutor executor,
        StepExecutorContext context,
        StepAccounting budget,
        CancellationTokenSource stop,
        CancellationToken attemptCancellation
    )
    {
        var running = Task.Run(() => executor.RunStepAsync(context, stop.Token), CancellationToken.None);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = stop.Token.Register(() => stopped.TrySetResult());
        if (await Task.WhenAny(running, stopped.Task).ConfigureAwait(false) == running)
        {
            return await running.ConfigureAwait(false);
        }

        if (await Task.WhenAny(running, Task.Delay(ExecutorUnwindGrace)).ConfigureAwait(false) == running)
        {
            return await running.ConfigureAwait(false);
        }

        // The abandoned run must not fault unobserved.
        _ = running.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        if (budget.HardStop is { } hardStop)
        {
            throw hardStop;
        }

        throw new OperationCanceledException(attemptCancellation);
    }

    // Maps a failure of the executor, or of a call it made, onto the closed agent codes. Cancellation stays cancellation.
    private static Exception ToAgentException(Exception error, StepAccounting budget)
    {
        if (
            budget.HardStop is { } hardStop
            && (
                error is OperationCanceledException
                || StepExecutors.IsRuntimeHardStop(
                    error as E2EException ?? new AgentException("ACTION_FAILED", error.Message)
                )
            )
        )
        {
            return hardStop;
        }

        return error switch
        {
            AgentException or OperationCanceledException or SkipException => error,
            E2EException { Code: var code } e2e when StepExecutors.AgentCodes.Contains(code) => new AgentException(
                code,
                e2e.Message,
                e2e
            ),
            E2EException { Code: "UNSUPPORTED_CAPABILITY" } e2e => new AgentException(
                "POLICY_DENIED",
                e2e.Message,
                blocked: true,
                e2e
            ),
            _ => new AgentException("ACTION_FAILED", error.Message, error),
        };
    }

    // The recorded hard stop wins over any derived failure, and a runtime code the runtime cannot corroborate is an invalid
    // verdict, not a runtime failure.
    private static Exception SettleThrown(
        Exception error,
        StepAccounting budget,
        IStepExecutor executor,
        ExecutorStepKind kind
    )
    {
        if (error is not AgentException agent || !StepExecutors.RuntimeCodes.Contains(agent.Code))
        {
            return error;
        }

        // A loop that spent its model calls on actions the budget turned away names the action budget, which is the cause.
        if (
            budget.HardStop is null
            && budget.Exhausted
            && string.Equals(agent.Code, "STEP_BUDGET_EXHAUSTED", StringComparison.Ordinal)
        )
        {
            return AsAssertionError(budget.Stop(null), kind);
        }

        if (budget.HardStop is { } hardStop)
        {
            return AsAssertionError(hardStop, kind);
        }

        return budget.Vouches(agent.Code) ? AsAssertionError(agent, kind) : Invented(agent.Code, executor, agent);
    }

    /// <summary>Upstream's <c>assertionCode</c>: exhausted exploration cannot establish a product verdict.</summary>
    private static string AssertionCode(ExecutorStepKind kind, string code) =>
        kind == ExecutorStepKind.Assert && code is "STEP_BUDGET_EXHAUSTED" or "STEP_TIMEOUT" or "STEP_NO_CONCLUSION"
            ? "ASSERTION_INCONCLUSIVE"
            : code;

    /// <summary>Upstream's <c>asAssertionError</c>: the error with its assertion code, wrapping it only when the code changes.</summary>
    private static AgentException AsAssertionError(AgentException error, ExecutorStepKind kind)
    {
        var code = AssertionCode(kind, error.Code);
        return string.Equals(code, error.Code, StringComparison.Ordinal)
            ? error
            : new AgentException(code, error.Message, error.Blocked, error);
    }

    private static AgentException Invented(string code, IStepExecutor executor, Exception? cause = null) =>
        cause is null
            ? new(
                "MODEL_OUTPUT_INVALID",
                "executor \""
                    + executor.Name
                    + "\" reported runtime code "
                    + code
                    + ", which the runtime never assigned"
            )
            : new(
                "MODEL_OUTPUT_INVALID",
                "executor \""
                    + executor.Name
                    + "\" reported runtime code "
                    + code
                    + ", which the runtime never assigned",
                cause
            );

    /// <summary>Upstream's <c>validateVerdict</c>: closes the verdict grammar, so an executor cannot invent a status or a code. The summary is redacted here, before it is cut to its limit. Replay checks are redacted and validated the same way; a check that fails validation is dropped, never failing the verdict.</summary>
    internal static StepVerdict ValidateVerdict(
        StepVerdict verdict,
        string executorName,
        Func<string, string> redact,
        IReadOnlyList<string>? exempt = null
    )
    {
        static AgentException Invalid(string executorName, string issue) =>
            new("MODEL_OUTPUT_INVALID", "executor \"" + executorName + "\" returned an invalid verdict: " + issue);

        if (!Enum.IsDefined(verdict.Status))
        {
            throw Invalid(executorName, "status must be passed, failed, or blocked, got " + verdict.Status);
        }

        if (string.IsNullOrWhiteSpace(verdict.Summary))
        {
            throw Invalid(executorName, "summary must be a non-empty string");
        }

        var code = verdict.ErrorCode;
        if (code is not null && !StepExecutors.AgentCodes.Contains(code))
        {
            throw Invalid(executorName, "unknown errorCode \"" + code + "\"");
        }

        if (verdict.Status == StepVerdictStatus.Passed && code is not null)
        {
            throw Invalid(executorName, "a passed verdict cannot carry an errorCode");
        }

        if (
            verdict.Status == StepVerdictStatus.Blocked
            && (code is null || !StepExecutors.BlockableCodes.Contains(code))
        )
        {
            throw Invalid(
                executorName,
                "blocked requires a blockable errorCode (one of "
                    + string.Join(", ", StepExecutors.BlockableCodes.Order(StringComparer.Ordinal))
                    + ")"
            );
        }

        // Redacted before the cut: half a value is no longer a match.
        var summary = redact(verdict.Summary.Trim());
        IReadOnlyList<ReplayCheck>? verify = null;
        if (verdict.Status == StepVerdictStatus.Passed && verdict.Verify is { } proposed)
        {
            var redacted = proposed
                .Select(check =>
                    check with
                    {
                        TestId = check.TestId is null ? null : redact(check.TestId),
                        Role = check.Role is null ? null : redact(check.Role),
                        Name = check.Name is null ? null : redact(check.Name),
                        Text = check.Text is null ? null : redact(check.Text),
                        WithinTestId = check.WithinTestId is null ? null : redact(check.WithinTestId),
                        WithinLabel = check.WithinLabel is null ? null : redact(check.WithinLabel),
                        BeforeLabel = check.BeforeLabel is null ? null : redact(check.BeforeLabel),
                        Check = redact(check.Check),
                        Expected = check.Expected is null ? null : redact(check.Expected),
                    }
                )
                .ToList();
            verify = Checks.ReadChecks(redacted, new ReadChecksOptions(Exempt: exempt));
        }

        return verdict with
        {
            Summary = summary.Length > MaxSummaryChars ? summary[..MaxSummaryChars] : summary,
            Verify = verify,
        };
    }

    /// <summary>
    /// Maps the executor's verdict onto the step's outcome, carrying the evidence on a failure. A hard stop of the step, a
    /// spent budget, a timeout, or a cancel, is the step's truth: no verdict outranks it.
    /// </summary>
    private static void Settle(
        StepVerdict verdict,
        StepAccounting budget,
        StepSpec spec,
        IStepExecutor executor,
        string? screenshot,
        string api,
        out string summary
    )
    {
        summary = verdict.Summary ?? "";
        var code = verdict.ErrorCode;
        var stop = budget.HardStop ?? (budget.Exhausted ? budget.Stop(null) : null);
        if (stop is not null)
        {
            if (string.Equals(stop.Code, "CANCELLED", StringComparison.Ordinal))
            {
                throw stop;
            }

            // The test's own hook failed the step: its error stands, so the recording is neither kept nor evicted for it.
            if (stop.FromActionHook)
            {
                throw stop;
            }

            // The model cannot declare success over the runtime's own accounting, and a failure it gave no code for
            // inherits the hard stop, so the step names it.
            if (verdict.Status == StepVerdictStatus.Passed || code is null)
            {
                var reason = stop.Message.TrimEnd('.');
                throw new AgentException(
                    AssertionCode(spec.Kind, stop.Code),
                    summary.Length == 0 ? reason + "." : reason + ": " + summary,
                    blocked: true
                );
            }
        }

        if (code is not null && StepExecutors.RuntimeCodes.Contains(code) && !budget.Vouches(code))
        {
            throw Invented(code, executor);
        }

        if (verdict.Status == StepVerdictStatus.Passed)
        {
            return;
        }

        var blocked = verdict.Status == StepVerdictStatus.Blocked;
        if (blocked)
        {
            throw new AgentException(AssertionCode(spec.Kind, code!), api + " blocked: " + summary, blocked: true)
            {
                Screenshot = screenshot,
                VerdictSummary = summary,
            };
        }

        var failure = AssertionCode(
            spec.Kind,
            code is not null && StepExecutors.AgentCodes.Contains(code) ? code
                : spec.Kind == ExecutorStepKind.Assert ? "ASSERTION_FAILED"
                : "ACTION_FAILED"
        );
        throw new AgentException(failure, api + " failed: " + summary)
        {
            Screenshot = screenshot,
            VerdictSummary = summary,
        };
    }

    /// <summary>
    /// The step an entry is recorded for, before redaction: the session records its provenance (upstream's <c>recordedProvenance</c>).
    /// </summary>
    private CacheEntry Provenance(
        string testId,
        string instruction,
        IReadOnlyDictionary<string, object?>? parameters,
        int callIndex,
        string agent,
        TraceKeyContext keyContext,
        string? actor
    )
    {
        return new CacheEntry
        {
            Schema = FileStepCache.SchemaVersion,
            Test = testId,
            TargetId = _scope.TargetName,
            Instruction = _scope.Redactor.Redact(instruction.Trim()),
            Engine = _scope.EnginePlatform,
            ParamsDigest = CacheKeys.ParamsDigest(parameters),
            CallIndex = callIndex,
            Agent = agent,
            Actor = actor is null ? null : _scope.Redactor.Redact(actor),
            KeyedBy = keyContext,
        };
    }
}
