// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Upstream's <c>createToolLoopExecutor</c> (<c>agent/tool-loop.ts</c>): the chassis of an executor that thinks in a loop of model
/// turns and tool calls. It owns everything but the tool vocabulary: the <c>complete_step</c> verdict tool and its closed code policy, the
/// hard stops (a spent budget, a timeout, or a cancel ends the loop, never the model), the loop guards, the shrink of a history
/// that overflowed the model, and the count of model calls. The built-in agent is this chassis plus the grammar tools
/// (<see cref="DefaultAgent.CreateBuiltInAgent"/>). An executor for a device or an API brings other tools and inherits the same discipline.
/// </summary>
public static class ToolLoop
{
    /// <summary>
    /// Builds a step executor from a tool vocabulary and the chassis. The loop runs at most
    /// <see cref="IExecutorBudgets.MaxModelCalls"/> model turns per step: the agents entry's <c>MaxModelCalls</c>.
    /// </summary>
    public static IStepExecutor CreateToolLoopExecutor(ToolLoopExecutorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Name))
        {
            throw new TestException("INVALID_ARGUMENT", "a tool loop executor needs a name");
        }

        if ((options.BuildPrompt is null) == (options.BuildMessages is null))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "a tool loop executor needs one of BuildPrompt and BuildMessages"
            );
        }

        return new ToolLoopExecutor(options);
    }

    // The step's verdict on a refusal it could not recover from: the same error, saying what the retry did.
    internal static AgentException Overflowed(AgentException refusal, string note) =>
        new(
            refusal.Code,
            ModelHttp.OverflowMessage
                + note
                + (
                    refusal.Message.StartsWith(ModelHttp.OverflowMessage, StringComparison.Ordinal)
                        ? refusal.Message[ModelHttp.OverflowMessage.Length..]
                        : ": " + refusal.Message
                ),
            blocked: true,
            refusal
        );
}

/// <summary>Upstream's <c>ToolLoopExecutorOptions</c>.</summary>
public sealed class ToolLoopExecutorOptions
{
    public required string Name { get; init; }

    public string? Version { get; init; }

    /// <summary>
    /// The model the loop calls. Defaults to the one the agents entry configures (<see cref="StepExecutorContext.Model"/>). A
    /// model brought here is also the agent's model for <c>assert</c>, <c>waitFor</c>, and <c>extract</c>, unless the entry names a judge.
    /// </summary>
    public IAgentModel? Model { get; init; }

    /// <summary>
    /// Executor-specific guidance for the model: what the tools are and how to address targets. The chassis appends the agent's
    /// project context to it.
    /// </summary>
    public Func<StepExecutorContext, string>? System { get; init; }

    /// <summary>Builds the step's tool vocabulary. The chassis adds <c>complete_step</c>.</summary>
    public required Func<StepExecutorContext, ToolLoopHelpers, IReadOnlyList<ToolLoopTool>> Tools { get; init; }

    /// <summary>Builds the step's opening prompt: the first user message. Set this or <see cref="BuildMessages"/>.</summary>
    public Func<StepExecutorContext, Task<string>>? BuildPrompt { get; init; }

    /// <summary>
    /// Builds the step's opening messages, for an opening that carries images (a screenshot beside the screen). Upstream's
    /// <c>buildPrompt</c> returns a string or an array of messages; C# has no union, so the array form has a property of its own.
    /// Set this or <see cref="BuildPrompt"/>.
    /// </summary>
    public Func<StepExecutorContext, Task<IReadOnlyList<ModelMessage>>>? BuildMessages { get; init; }

    /// <summary>The provider options every model call carries. Defaults to the agents entry's.</summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>
    /// Between-turn history preparation, such as compaction. It runs before the loop's own notices, and the history it returns
    /// carries forward to later turns.
    /// </summary>
    public Func<IReadOnlyList<ModelMessage>, PreparedTurn, PreparedMessages>? PrepareMessages { get; init; }

    /// <summary>
    /// Fails a context overflow as <c>ASSERTION_INCONCLUSIVE</c> instead of shrinking the history and retrying: for an assertion loop
    /// whose earlier screens are evidence it must not drop.
    /// </summary>
    public bool InconclusiveOnOverflow { get; init; }
}

/// <summary>
/// One tool of a loop's vocabulary: what the model is told, and what runs when it calls it. Upstream's tools are AI SDK tools,
/// which the port has no counterpart of, so this is the .NET shape of one entry of its <c>ToolSet</c>. A tool that throws
/// is read by the model as a failed call, except a hard stop of the step, which ends the loop.
/// </summary>
/// <param name="Definition">The name, the description, and the input schema the model sees.</param>
/// <param name="ExecuteAsync">Runs the call and answers what the model reads.</param>
public sealed record ToolLoopTool(
    ModelTool Definition,
    Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>> ExecuteAsync
)
{
    /// <summary>
    /// Upstream's <c>RECORDED_BY_HARNESS</c>: marks a tool whose calls the harness records itself: a grammar tool as the action it runs, and a
    /// project tool from the agent's own tools through <c>budgets.RunToolAsync</c>. Its value is the <see cref="ExecuteAsync"/> that records, so a
    /// copy with another handler, or a handler replaced later, is no longer marked (<see cref="IsRecordedByHarness"/>): the tool loop records any
    /// other tool's call as a gap.
    /// </summary>
    internal Func<ModelToolCall, CancellationToken, Task<ToolLoopResult>>? RecordedByHarness { get; init; }

    /// <summary>
    /// .NET-only: the tool only reads (a read-only project tool), so its call starts at once beside the other calls of the turn. Every other call
    /// of a turn starts when the action before it has ended, which is what upstream's operation queue gives its concurrent calls.
    /// </summary>
    internal bool RunsBeside { get; init; }

    /// <summary>Whether the harness records this tool's calls itself: the marker is the handler the tool still runs.</summary>
    internal bool IsRecordedByHarness => ReferenceEquals(RecordedByHarness, ExecuteAsync);

    /// <summary>
    /// A tool whose call answers an async sequence, as upstream's tool may return an async iterable: the earlier outputs are preliminary
    /// and the last one is the output the model reads. Upstream's <c>relayOutputs</c> reads the iterable to its end before the call
    /// settles, so a verdict sent in the same turn waits for it; a sequence that throws is a failed call, and one whose last output is
    /// a failure refuses that verdict the way a failed result does.
    /// </summary>
    /// <param name="definition">The name, the description, and the input schema the model sees.</param>
    /// <param name="executeOutputs">Runs the call and yields its outputs.</param>
    public static ToolLoopTool FromOutputs(
        ModelTool definition,
        Func<ModelToolCall, CancellationToken, IAsyncEnumerable<ToolLoopResult>> executeOutputs
    ) => new(definition, (call, token) => RelayOutputsAsync(call.Name, executeOutputs(call, token), token));

    /// <summary>
    /// A tool whose call answers a structured value, as upstream's tool returns an object with an optional <c>toModelOutput</c>. The model reads
    /// what <paramref name="toModelOutput"/> renders, else the result's JSON. The harness does not record the call: the loop records a call to a
    /// tool it was handed as a replay-ending gap.
    /// </summary>
    /// <param name="definition">The name, the description, and the input schema the model sees.</param>
    /// <param name="executeAsync">Runs the call and answers its result.</param>
    /// <param name="toModelOutput">Renders the result for the model. Null sends its JSON.</param>
    public static ToolLoopTool FromResult(
        ModelTool definition,
        Func<ModelToolCall, CancellationToken, Task<JsonNode?>> executeAsync,
        Func<JsonObject, JsonNode?, AgentToolModelOutput>? toModelOutput = null
    ) => new(definition, async (call, token) =>
        {
            var output = await executeAsync(call, token).ConfigureAwait(false);
            var rendered = toModelOutput?.Invoke(InputOf(call), output)
                ?? (
                    output is JsonValue value && value.TryGetValue<string>(out var text)
                        ? new AgentToolModelOutput.Text(text)
                        : new AgentToolModelOutput.Json(output)
                );
            return new ToolLoopResult(rendered.ToText(), rendered.Failed, null, rendered.Failed, output);
        });

    private static JsonObject InputOf(ModelToolCall call) =>
        call.Arguments.ValueKind == JsonValueKind.Object
            ? (JsonObject)JsonNode.Parse(call.Arguments.GetRawText())!
            : new JsonObject();

    // Upstream's relayOutputs: reads every value of the tool's outputs; the last one is what the model reads.
    private static async Task<ToolLoopResult> RelayOutputsAsync(
        string name,
        IAsyncEnumerable<ToolLoopResult> source,
        CancellationToken token
    )
    {
        ToolLoopResult? last = null;
        await foreach (var value in source.WithCancellation(token).ConfigureAwait(false))
        {
            last = value;
        }

        return last ?? throw new InvalidOperationException(name + " produced no output");
    }
}

/// <summary>
/// What a tool call answered: the text the model reads, whether the call failed, which the loop counts toward its failure streak, and the
/// screenshot that goes with the text, when there is one (upstream's tool result with a file part). The loop hands the image to the model
/// in a user turn right after the turn's tool results, since a tool message carries text only on every provider the port sends to.
/// </summary>
public readonly record struct ToolLoopResult(
    string Content,
    bool Failed = false,
    ExecutorPixels? Pixels = null,
    bool ErrorText = false,
    JsonNode? Output = null
);

/// <summary>Loop services for the tool bodies that run work of their own (upstream's <c>ToolLoopHelpers</c>).</summary>
public sealed class ToolLoopHelpers
{
    private readonly Func<bool> _concluding;
    private readonly Action<AgentException> _reportHardStop;

    internal ToolLoopHelpers(Func<bool> concluding, Action<AgentException> reportHardStop)
    {
        _concluding = concluding;
        _reportHardStop = reportHardStop;
    }

    /// <summary>True once a verdict or a hard stop landed. A late tool call has nothing left to do.</summary>
    public bool Concluding => _concluding();

    /// <summary>Records a hard stop of the step that ends the loop.</summary>
    public void ReportHardStop(AgentException error) => _reportHardStop(error);

    /// <summary>
    /// Runs one tool body under the loop's policy: nothing runs once the step is concluding, a hard stop of the step ends the
    /// loop, and any other failure goes back to the model as text it can react to, named by <paramref name="label"/>.
    /// </summary>
    public async Task<string> GuardAsync(Func<Task<string>> body, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (Concluding)
        {
            return "The step is concluding; nothing more runs.";
        }

        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (E2EException ex) when (StepExecutors.IsRuntimeHardStop(ex))
        {
            if (ex is AgentException hardStop)
            {
                ReportHardStop(hardStop);
            }

            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (label is null ? "" : label + " ") + "failed: " + ex.Message;
        }
    }
}

/// <summary>What <see cref="ToolLoopExecutorOptions.PrepareMessages"/> learns about the turn that is about to run.</summary>
/// <param name="StepNumber">The zero-based index of the turn about to run.</param>
/// <param name="PreviousToolCalls">The names of the tools the previous turn called, in order. Empty on the first turn.</param>
public sealed record PreparedTurn(int StepNumber, IReadOnlyList<string> PreviousToolCalls);

/// <summary>
/// What <see cref="ToolLoopExecutorOptions.PrepareMessages"/> hands back: the history for the next turn, and optionally a reason to
/// stop. The executor has evidence the loop guards cannot see that the step is not progressing. A stop leaves the model only <c>complete_step</c>, like a loop guard.
/// </summary>
public sealed record PreparedMessages(IReadOnlyList<ModelMessage> Messages, string? Stop = null)
{
    // The cast keeps `new` on the list constructor: a List would otherwise convert back through this operator and recurse.
    public static implicit operator PreparedMessages(List<ModelMessage> messages) =>
        new((IReadOnlyList<ModelMessage>)messages);
}

/// <summary>
/// An executor that runs the port's tool loop. Upstream's loop names each call's provider from the AI SDK model; an
/// <see cref="IAgentModel"/> has only its <see cref="IAgentModel.Name"/>, so the step takes no provider from the executor's name.
/// </summary>
internal interface IToolLoopExecutor : IStepExecutor;

internal sealed class ToolLoopExecutor(ToolLoopExecutorOptions options) : IToolLoopExecutor
{
    // Upstream's WIND_DOWN_TURNS: turns remaining when the loop warns the model to wrap up.
    private const int WindDownTurns = 5;

    // Upstream's CLOCK_WIND_DOWN_MS and CLOCK_WIND_DOWN_FRACTION: the remaining step time under which the loop takes the verdict it can
    // get. A slow provider turn runs tens of seconds, and concluding with the model's own summary beats a verdict-less STEP_TIMEOUT.
    // The effective window is a quarter of the step's budget, capped here, so a short step keeps most of its clock for work.
    private const int ClockWindDownMs = 60_000;
    private const int ClockWindDownFraction = 4;

    // Upstream's FORCED_CONCLUSION_TURNS: turns from the budget ceiling at which only the conclusion tool is offered.
    private const int ForcedConclusionTurns = 2;

    // Upstream's TOOL_CALLS_ONLY_RULE: part of every step's instructions from the first turn.
    internal const string ToolCallsOnlyRule =
        "Reply with tool calls only. A reply without a tool call does nothing and spends a turn; the step ends only through complete_step.";

    // Upstream's SAME_TURN_VERDICT_RULE: part of every step's instructions: how to end a step that only asks for actions without spending a
    // turn reading the last result. That turn can take longer than short-lived feedback lasts, such as a toast the test checks right after
    // the step.
    internal const string SameTurnVerdictRule =
        "A step that only lists actions to perform (type this, select that, press the button) ends in the turn of its final action: send that action and then complete_step with status \"passed\" in one reply. "
        + "complete_step is not an action, so it may follow the submit or tap that ends a turn. This is the one case where you conclude before seeing the last result: write the summary from what you did, since the test checks the outcome itself, and short-lived feedback such as a toast is gone by the next turn. "
        + "The runner takes that verdict only after the calls before it in the turn have run, and refuses it, with their results to read, when one of them failed or the last of them changed nothing. Calls after complete_step in a turn do not run. "
        + "A step that names an outcome to reach or to see (sign in, find, confirm, check that) is not such a step: read the result and conclude on the next turn.";

    // Upstream's SAME_TURN_VERDICT_HINT: added to the verdict tool's description, so the model meets the same-turn verdict where it picks the tool too.
    private const string SameTurnVerdictHint =
        " On a step that only lists actions, send it in the same turn as the final action, after it; the runner checks those actions before it takes the verdict.";

    // Upstream's RECORDING_RULE: when recording, the model reads the last result and returns verify for it.
    private const string RecordingRule =
        "Read the result of the last action before calling complete_step, even for an action-only step. Return verify based on that result. A verdict sent alongside an action cannot be recorded.";

    // Upstream's NO_EFFECT: why a verdict is refused after an action whose screen did not change though it should have.
    private const string NoEffect = "had no visible effect";

    // Upstream's TEXT_REPLY_NOTICE: sent when a turn came back as text without a tool call.
    private const string TextReplyNotice =
        "[SYSTEM] Your last reply had no tool call, so nothing happened. Continue with a tool call, or call complete_step with your verdict.";

    public string Name => options.Name;

    public string? Version => options.Version;

    public IAgentModel? Model => options.Model;

    public async Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken token)
    {
        // The context's model resolves on read, so an executor that brought its own never needs the configured one.
        var model = options.Model
            ?? context.Model
            ?? throw new AgentException(
                "MODEL_UNAVAILABLE",
                "No model is configured. Agent steps need an IAgentModel, or a replay that finishes on its own.",
                blocked: true
            );
        var redactor = context.Host?.Scope.Redactor ?? Redactor.None;
        var budget = context.Budgets;
        var maxCalls = budget.MaxModelCalls;
        AgentException? hardStop = null;
        var concluded = false;
        var tools = options.Tools(
            context,
            new ToolLoopHelpers(() => concluded || hardStop is not null, error => hardStop ??= error)
        );
        var recordsChecks = context.RecordChecks is not null && context.Step.Kind == ExecutorStepKind.Act;
        var verdictTool = AgentTools.CreateVerdictTool(
            context.Step.Kind,
            new VerdictToolOptions { RecordChecks = recordsChecks ? context.RecordChecks : null }
        );
        var definitions = tools
            .Select(tool => tool.Definition)
            .Append(SameTurnConclusion(verdictTool.Tool, recordsChecks))
            .ToList();
        var system = SystemFor(context, recordsChecks);
        var messages = options.BuildMessages is { } build
            ? [.. await build(context).ConfigureAwait(false)]
            : new List<ModelMessage>
            {
                new() { Role = "user", Content = await options.BuildPrompt!(context).ConfigureAwait(false) },
            };

        var turns = new TurnLog(context);
        var results = new List<GuardToolResult>();
        var stopped = false;
        string? noticed = null;
        var shrunkOnce = false;
        // Every turn of this loop is one generation of the AI trace, as one generateText call is upstream; it ends when the loop exits.
        using var traceGeneration = new AiTraceGeneration(context.Host?.Scope.AiTrace);
        var noticedLowClock = false;
        // Upstream's LoopRun.noticedWindDown: a turn asked again (a refused forced choice, an overflow) resends the request that already carries the notice.
        var noticedWindDown = false;

        // Upstream's LoopRun.offeredTools: the tool list the last request offered ('full', 'verify' or 'forced'); when it changes,
        // the reasoning made under the previous list is not sent again, while a repair turn keeps its own.
        var offeredTools = "full";

        // The waits already warned in this step, by key: other notices in between do not make a wait warned again.
        var noticedWaits = new HashSet<string>(StringComparer.Ordinal);

        // What each result showed (by call id), read when it was new and kept past compaction.
        var looks = new Dictionary<string, GuardSeenResult>(StringComparer.Ordinal);

        // Upstream's LoopRun.repeated: the last call that ran, and how many times in a row it was sent.
        var repeated = (Call: "", Times: 0);
        IReadOnlyList<ModelMessage> unprepared = [];

        // Upstream's LoopRun.toolChoice: how the step asks for tool calls. 'required' unless the model refused a forced choice before;
        // it flips to auto when the model rejects one (FreeToolChoiceRetry) or the provider downgrades one (NoticeToolChoiceDowngrade).
        var toolChoice = ToolChoice.PrefersAutoToolChoice(model, options.ProviderOptions ?? context.ProviderOptions)
            ? ModelToolChoice.Auto
            : ModelToolChoice.Required;
        var clockWindDownMs = Math.Min(ClockWindDownMs, budget.RemainingMs() / ClockWindDownFraction);
        string[]? lastShape = null;
        IReadOnlyList<string> previous = [];
        for (var call = 0; call < maxCalls; call++)
        {
            token.ThrowIfCancellationRequested();
            string? preparedStop = null;
            if (options.PrepareMessages is { } prepare)
            {
                unprepared = [.. messages];
                var prepared = prepare(messages, new PreparedTurn(call, previous));
                var next = prepared.Messages.ToList();
                messages.Clear();
                messages.AddRange(next);
                preparedStop = prepared.Stop;
            }

            // A message rewritten since the last request (a history shrunk, or one the executor's PrepareMessages changed) edits the
            // prefix a provider may have bound the reasoning after it to: where it does, that reasoning is not sent again, and the
            // step's turns say so. Compared by value against what the last request sent, so an executor that clones an unchanged
            // history rewrites nothing.
            if (lastShape is not null && FirstRewritten(messages, lastShape) is { } rewritten)
            {
                var rebound = ProviderHints.AfterEdit(model, messages, rewritten);
                if (!ReferenceEquals(rebound, messages))
                {
                    turns.Note(
                        "before turn "
                            + turns.Next.ToString(CultureInfo.InvariantCulture)
                            + ": message "
                            + (rewritten + 1).ToString(CultureInfo.InvariantCulture)
                            + " was rewritten, so the reasoning after it is not sent again"
                    );
                    messages.Clear();
                    messages.AddRange(rebound);
                }
            }

            var turnsLeft = maxCalls - call;

            // Never on the very first turn: a deliberately short step timeout still deserves one working turn before the clock takes the verdict.
            var lowClock = call > 0 && budget.RemainingMs() < clockWindDownMs;
            if (lowClock && !noticedLowClock)
            {
                noticedLowClock = true;
                turns.Note(
                    "before turn "
                        + turns.Next.ToString(CultureInfo.InvariantCulture)
                        + ": the step is nearly out of time, asking for a verdict"
                );
                messages.Add(
                    new ModelMessage
                    {
                        Role = "user",
                        Content =
                            "[SYSTEM] The step is nearly out of time. Call complete_step now with your best verdict: passed only if you verified the goal, failed if the application misbehaved, blocked (with errorCode) if something outside the application stopped you.",
                    }
                );
            }

            // A repeat warns first. A stop leaves the model only complete_step, so it still writes its own verdict.
            // The waiting tools are read per turn: a handler replaced after the tools were built may write, and loses the waiting room.
            LoopGuardVerdict verdict;
            if (preparedStop is not null)
            {
                verdict = new LoopGuardVerdict(LoopGuardKind.Stop, preparedStop);
            }
            else if (stopped)
            {
                verdict = new LoopGuardVerdict(LoopGuardKind.Stop);
            }
            else
            {
                // The calls are the ones the model reads, after an executor's own PrepareMessages; each result is read while it is
                // the newest, before compaction can elide its lead line, and kept for the turns after.
                var waiting = LoopGuards.WaitingToolNames(tools);
                verdict = LoopGuards.CheckLoopGuards(
                    LoopGuards.ExtractGuardCalls(
                        messages,
                        VerdictTool.Name,
                        waiting,
                        looks,
                        options.PrepareMessages is null ? messages : unprepared
                    ),
                    waiting: waiting
                );
            }

            var stop = verdict.Kind == LoopGuardKind.Stop;
            var repeat = verdict.Reason;
            var freshWarning =
                verdict.Kind == LoopGuardKind.Warn
                && (
                    verdict.Key is null
                        ? !string.Equals(repeat, noticed, StringComparison.Ordinal)
                        : !noticedWaits.Contains(verdict.Key)
                );
            if (stop ? repeat is not null && !string.Equals(repeat, noticed, StringComparison.Ordinal) : freshWarning)
            {
                if (verdict.Key is null || stop)
                {
                    noticed = repeat;
                }
                else
                {
                    noticedWaits.Add(verdict.Key);
                }

                stopped = stop;
                turns.Note(
                    (stop ? "the step was stopped before turn " : "loop guard warned before turn ")
                        + turns.Next.ToString(CultureInfo.InvariantCulture)
                        + ": "
                        + repeat
                );
                messages.Add(
                    new ModelMessage
                    {
                        Role = "user",
                        Content = stop
                            ? "[SYSTEM] Loop guard: "
                                + repeat
                                + ". Repeating it further will not make progress. Call complete_step now with your best verdict: failed if the application misbehaved, blocked (with errorCode) if something outside the application stopped you."
                            : GuardNotice(verdict),
                    }
                );
            }

            // A streak of failures with varied inputs is the same circle by another route: the approach is not working, whatever id it tries next.
            if (!stopped && preparedStop is null)
            {
                var (streakStop, streak) = LoopGuards.CheckFailureStreak(results);
                if (streak is not null && !string.Equals(streak, noticed, StringComparison.Ordinal))
                {
                    noticed = streak;
                    stopped = streakStop;
                    turns.Note(
                        (streakStop ? "the step was stopped before turn " : "loop guard warned before turn ")
                            + turns.Next.ToString(CultureInfo.InvariantCulture)
                            + ": "
                            + streak
                    );
                    messages.Add(
                        new ModelMessage
                        {
                            Role = "user",
                            Content = streakStop
                                ? "[SYSTEM] Loop guard: "
                                    + streak
                                    + ". Repeating it further will not make progress. Call complete_step now with your best verdict: failed if the application misbehaved, blocked (with errorCode) if something outside the application stopped you."
                                : "[SYSTEM NOTICE] "
                                    + streak
                                    + ". Read the failure text and the current screen and change approach; if the step cannot be done, call complete_step with your best verdict.",
                        }
                    );
                }
            }

            if (turnsLeft == WindDownTurns && !stopped && !noticedWindDown)
            {
                noticedWindDown = true;
                turns.Note(
                    "before turn "
                        + turns.Next.ToString(CultureInfo.InvariantCulture)
                        + ": only "
                        + turnsLeft.ToString(CultureInfo.InvariantCulture)
                        + " turns remain, asking to wrap up"
                );
                messages.Add(
                    new ModelMessage
                    {
                        Role = "user",
                        Content =
                            "[SYSTEM NOTICE] Only "
                            + turnsLeft.ToString(CultureInfo.InvariantCulture)
                            + " turns remain for this step. Finish the remaining work now, or call complete_step with your best verdict: failed if the application misbehaved, blocked (with errorCode) if something outside the application stopped you.",
                    }
                );
            }

            // Near the budget, after a loop guard stop, or on a low clock only the conclusion tool is offered. Two forced turns, not one,
            // so a rejected verdict (blocked without an errorCode) can be repaired.
            var forced = turnsLeft <= ForcedConclusionTurns || stopped || lowClock;
            var normalTools = context.VerifyOnly && recordsChecks ? "verify" : "full";
            var offeredKind = forced ? "forced" : normalTools;
            if (!string.Equals(offeredKind, offeredTools, StringComparison.Ordinal))
            {
                var withoutReasoning = ProviderHints.AfterEdit(model, messages, 0);
                if (!ReferenceEquals(withoutReasoning, messages))
                {
                    var change = forced ? "only complete_step is offered" : "the tool list changed";
                    turns.Note(
                        "before turn "
                            + turns.Next.ToString(CultureInfo.InvariantCulture)
                            + ": "
                            + change
                            + ", so the earlier reasoning is not sent again"
                    );
                    messages.Clear();
                    messages.AddRange(withoutReasoning);
                }

                offeredTools = offeredKind;
            }

            var offered =
                offeredKind == "forced"
                    ? definitions
                        .Where(tool => string.Equals(tool.Name, VerdictTool.Name, StringComparison.Ordinal))
                        .ToList()
                : offeredKind == "verify"
                    ? definitions
                        .Where(tool =>
                            string.Equals(tool.Name, VerdictTool.Name, StringComparison.Ordinal)
                            || tool.Name is "observe" or AgentTools.ScreenshotName
                        )
                        .ToList()
                : definitions;

            // Upstream's prepareStep: every turn asks for a tool call, and a forced turn names the conclusion tool.
            var turnToolChoice =
                forced && toolChoice.Type == "required" ? ModelToolChoice.Tool(VerdictTool.Name) : toolChoice;
            AiTraceTurn traced;
            try
            {
                lastShape = [.. messages.Select(MessageShape.ShapeOf)];
                for (; ; )
                {
                    try
                    {
                        traced = await CompleteAsync(
                                model,
                                system,
                                messages,
                                offered,
                                turnToolChoice,
                                context,
                                redactor,
                                traceGeneration.Key,
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                    }
                    catch (Exception rejected)
                        when (turnToolChoice.Forced
                            && !token.IsCancellationRequested
                            && ToolChoice.ForcedToolChoiceRefusal(rejected) is { } refusal
                        )
                    {
                        // The refused request was no turn, so it spends no call of the budget: the same request goes out again under auto.
                        toolChoice = FreeToolChoiceRetry(
                            model,
                            options.ProviderOptions ?? context.ProviderOptions,
                            refusal,
                            turns,
                            "the model rejected a forced tool choice before turn "
                                + turns.Next.ToString(CultureInfo.InvariantCulture)
                                + ": retrying with auto"
                        );
                        turnToolChoice = toolChoice;
                    }
                }
            }
            catch (AgentException overflow)
                when (string.Equals(overflow.Code, "CONTEXT_OVERFLOW", StringComparison.Ordinal))
            {
                // One recovery: the history shrinks and the request goes out again, through the same turn preparation as any
                // other, which notices the shrink. The refused request was no turn, so it spends no call of the budget, and a
                // second refusal is the step's verdict.
                if (options.InconclusiveOnOverflow)
                {
                    throw new AgentException(
                        "ASSERTION_INCONCLUSIVE",
                        "step evidence exceeds the model context window; earlier viewports cannot be discarded",
                        overflow
                    );
                }

                if (shrunkOnce)
                {
                    throw ToolLoop.Overflowed(overflow, " again after the history was shrunk once");
                }

                var shrunk = OverflowShrink.ShrinkForOverflow(messages);
                if (OverflowShrink.TextChars(shrunk) >= OverflowShrink.TextChars(messages))
                {
                    // Nothing to elide and nothing to clip: sending the same request again would only spend another call on it.
                    turns.Note(
                        "context overflow before turn "
                            + turns.Next.ToString(CultureInfo.InvariantCulture)
                            + ": nothing to shrink"
                    );
                    throw ToolLoop.Overflowed(overflow, " and the step history had nothing left to shrink");
                }

                shrunkOnce = true;
                turns.Note(
                    "context overflow before turn "
                        + turns.Next.ToString(CultureInfo.InvariantCulture)
                        + ": history shrunk from "
                        + OverflowShrink.TextChars(messages).ToString(CultureInfo.InvariantCulture)
                        + " to "
                        + OverflowShrink.TextChars(shrunk).ToString(CultureInfo.InvariantCulture)
                        + " chars, retrying once"
                );
                messages.Clear();
                messages.AddRange(shrunk);
                call--;
                continue;
            }

            // The generation stays open while this turn's tools run, as the AI SDK keeps it, so a generation a tool starts is its child.
            using var generation = traced;
            var response = traced.Response;
            var turn = turns.Begin(response);
            toolChoice = NoticeToolChoiceDowngrade(
                model,
                options.ProviderOptions ?? context.ProviderOptions,
                toolChoice,
                response,
                turns
            );
            if (response.ToolCalls.Count == 0)
            {
                // A refusal is a verdict on the prompt, not a turn to coax a tool call out of.
                if (string.Equals(response.FinishReason, ModelResponse.ContentFilter, StringComparison.Ordinal))
                {
                    throw ModelHttp.ModelRefusalError(model.Name, response.RawFinishReason, redactor);
                }

                // A finished reply without a tool call under a forced choice is a provider that downgraded the choice to auto and a model
                // that answered in prose. The turn was answered and billed; the same request goes out again under auto, and the reply is
                // not kept in the history.
                if (
                    turnToolChoice.Forced
                    && ToolChoice.IsForcedToolCallSkipped(
                        new ToolChoiceViolationException(response.FinishReason ?? "stop")
                    )
                )
                {
                    // Out of turns, no request follows: the step ends as STEP_NO_CONCLUSION and the turn log claims no retry.
                    var outOfTurns = turns.Used >= maxCalls;
                    toolChoice = FreeToolChoiceRetry(
                        model,
                        options.ProviderOptions ?? context.ProviderOptions,
                        ForcedToolChoiceRefusal.Options,
                        turns,
                        outOfTurns
                            ? null
                            : "turn "
                                + turn.Index.ToString(CultureInfo.InvariantCulture)
                                + " answered without the forced tool call: retrying with auto"
                    );
                    if (outOfTurns)
                    {
                        break;
                    }

                    continue;
                }

                turns.Note(
                    "turn " + turn.Index.ToString(CultureInfo.InvariantCulture) + " made no tool call: asking for one"
                );
                messages.Add(
                    new ModelMessage
                    {
                        Role = "assistant",
                        Content = response.Content,
                        ReasoningItems = response.ReasoningItems,
                    }
                );
                messages.Add(new ModelMessage { Role = "user", Content = TextReplyNotice });
                results.Add(new GuardToolResult(TextReplyNotice, Failed: true));
                previous = [];
                continue;
            }

            messages.Add(
                new ModelMessage
                {
                    Role = "assistant",
                    Content = response.Content,
                    ToolCalls = response.ToolCalls,
                    ReasoningItems = response.ReasoningItems,
                }
            );
            previous = response.ToolCalls.Select(toolCall => toolCall.Name).ToList();
            var looking = LoopGuards.WaitingToolNames(tools);
            var screenshots = new List<(string Tool, ExecutorPixels Pixels)>();

            // The calls of a turn run together, as the AI SDK runs them: each starts in the model's order and none waits for another, except
            // a complete_step, which waits for every call sent before it (upstream's sameTurnConclusion), and a call sent after one, which
            // does not run (upstream's inTurnOrder). Upstream's ranCalls: each call's problem, why a verdict sent after it is refused.
            var calls = response.ToolCalls;
            var verdictAt = -1;
            for (var at = 0; at < calls.Count && verdictAt < 0; at++)
            {
                if (string.Equals(calls[at].Name, VerdictTool.Name, StringComparison.Ordinal))
                {
                    verdictAt = at;
                }
            }

            var ran = new Task<(ToolOutcome Outcome, string? Problem)>[calls.Count];
            Task lastAction = Task.CompletedTask;
            for (var at = 0; at < calls.Count; at++)
            {
                var name = calls[at].Name;
                var beside = tools.Any(tool =>
                    tool.RunsBeside && string.Equals(tool.Definition.Name, name, StringComparison.Ordinal)
                );
                ran[at] = RunCallAsync(at, beside ? Task.CompletedTask : lastAction);
                if (!beside)
                {
                    lastAction = ran[at];
                }
            }

            async Task<(ToolOutcome Outcome, string? Problem)> RunCallAsync(int at, Task after)
            {
                var toolCall = calls[at];
                var isVerdict = string.Equals(toolCall.Name, VerdictTool.Name, StringComparison.Ordinal);
                var outcome = ToolOutcome.Fail(
                    toolCall.Name
                        + " did not run: only complete_step is available now. Call complete_step with your verdict."
                );
                string? problem = DidNotRun;
                if (verdictAt >= 0 && at > verdictAt)
                {
                    // Upstream's inTurnOrder: a call the model sent after a complete_step in the same turn does not run at all.
                    return (
                        ToolOutcome.Refused(
                            toolCall.Name
                                + " did not run: complete_step came before it in this turn, and nothing after a verdict runs."
                        ),
                        problem
                    );
                }

                // Upstream's inTurnOrder: the same call past the limit does not run, so a batched turn cannot outrun the loop guard. Only the
                // tools the loop offers count, and the waiting ones have their own limits. Counted before the first await, in the model's order.
                if (
                    !isVerdict
                    && !forced
                    && tools.Any(tool => string.Equals(tool.Definition.Name, toolCall.Name, StringComparison.Ordinal))
                )
                {
                    var sentCall = toolCall.Name + " " + JsonSerializer.Serialize(toolCall.Arguments);
                    repeated = (
                        sentCall,
                        string.Equals(sentCall, repeated.Call, StringComparison.Ordinal) ? repeated.Times + 1 : 1
                    );
                    var limit = LoopGuards.DefaultLoopGuardThresholds.VariedStop;
                    if (repeated.Times > limit && !looking.Contains(toolCall.Name))
                    {
                        // The next call starts when this one ends, so this one still ends after the calls before it.
                        await after.ConfigureAwait(false);
                        return (
                            ToolOutcome.Refused(
                                toolCall.Name
                                    + " did not run: the same call already ran "
                                    + limit.ToString(CultureInfo.InvariantCulture)
                                    + " times in a row. Call complete_step with your best verdict."
                            ),
                            problem
                        );
                    }
                }

                var dispatched = toolCall;
                if (isVerdict)
                {
                    var sent = new List<(string Name, string? Problem)>();
                    for (var earlier = 0; earlier < at; earlier++)
                    {
                        sent.Add((calls[earlier].Name, (await ran[earlier].ConfigureAwait(false)).Problem));
                    }

                    if (hardStop is not null)
                    {
                        return (ToolOutcome.Fail("The step is already concluding; no further actions run."), null);
                    }

                    if (SameTurnConclusion(sent) is { } refusal)
                    {
                        return (new ToolOutcome { Content = refusal, Succeeded = false }, null);
                    }

                    if (sent.Count > 0)
                    {
                        dispatched = WithoutVerify(toolCall);
                    }
                }

                if (!forced || isVerdict)
                {
                    // A call before it that failed for its own caller answered an outcome; one that threw is fatal for the turn, so this call does not run.
                    await after.ConfigureAwait(false);

                    // A hard stop during an earlier call ends the turn: the old loop threw after each call, so nothing after it ran.
                    token.ThrowIfCancellationRequested();
                    if (hardStop is not null && !isVerdict)
                    {
                        return (ToolOutcome.Fail(toolCall.Name + " did not run: the step is stopping."), DidNotRun);
                    }

                    outcome = await traced
                        .ExecuteToolAsync(
                            dispatched,
                            () => RunToolAsync(dispatched, tools, verdictTool, context, token),
                            result => result.Content
                        )
                        .ConfigureAwait(false);
                    problem = isVerdict ? null : CallProblem(toolCall.Name, outcome);
                }

                return (outcome, problem);
            }

            await Task.WhenAll(ran).ConfigureAwait(false);
            for (var at = 0; at < calls.Count; at++)
            {
                var toolCall = calls[at];
                var outcome = ran[at].Result.Outcome;

                turns.AddResult(turn, toolCall.Name, outcome.Content);
                if (hardStop is not null)
                {
                    throw hardStop;
                }

                var toolMessage = new ModelMessage
                {
                    Role = "tool",
                    ToolCallId = toolCall.Id,
                    Name = toolCall.Name,
                    Content = redactor.Redact(outcome.Content),
                    ErrorText = outcome.ErrorText,
                };
                messages.Add(toolMessage);
                if (outcome.Pixels is { } shot)
                {
                    screenshots.Add((toolCall.Name, shot));
                }

                if (!outcome.Done)
                {
                    results.AddRange(LoopGuards.ExtractToolResults([toolMessage], VerdictTool.Name));
                    continue;
                }

                concluded = true;
                return new StepVerdict(
                    outcome.Status switch
                    {
                        "passed" => StepVerdictStatus.Passed,
                        "blocked" => StepVerdictStatus.Blocked,
                        _ => StepVerdictStatus.Failed,
                    },
                    outcome.Summary ?? "",
                    outcome.Code,
                    outcome.Verify
                );
            }

            if (screenshots.Count > 0)
            {
                messages.Add(
                    new ModelMessage
                    {
                        Role = "user",
                        Content =
                            "Screenshot"
                            + (screenshots.Count == 1 ? "" : "s")
                            + " attached to the result of "
                            + string.Join(", ", screenshots.Select(shot => shot.Tool))
                            + ".",
                        Images =
                        [
                            .. screenshots.Select(shot => new ModelImage(
                                shot.Pixels.Data,
                                shot.Pixels.MediaType,
                                shot.Pixels.Width,
                                shot.Pixels.Height
                            )),
                        ],
                    }
                );
            }
        }

        if (hardStop is not null)
        {
            throw hardStop;
        }

        // Upstream's end of LoopRun.run: the turns ran out without a verdict, so the step fails, as any step that never concluded.
        return new StepVerdict(
            StepVerdictStatus.Failed,
            "the agent used "
                + turns.Used.ToString(CultureInfo.InvariantCulture)
                + " of "
                + maxCalls.ToString(CultureInfo.InvariantCulture)
                + " turn(s) without calling complete_step",
            "STEP_NO_CONCLUSION"
        );
    }

    // Upstream's guardNotice: what the model reads when a loop guard warns.
    private static string GuardNotice(LoopGuardVerdict guard)
    {
        // Repeated looks at a save or load still in progress are a wait the rules ask for, so the notice bounds the wait instead of
        // calling it a circle.
        if (guard.Waiting)
        {
            return "[SYSTEM NOTICE] "
                + guard.Reason
                + ". Observe again only while the screen still shows the work in progress; once it is done, do what the step still asks for, then call complete_step with your verdict.";
        }

        if (guard.Varied)
        {
            return "[SYSTEM NOTICE] "
                + guard.Reason
                + ". Carry on only if the step asks for this repetition and each call did its part; otherwise change approach, or call complete_step with your best verdict.";
        }

        return "[SYSTEM NOTICE] You appear to be going in circles: "
            + guard.Reason
            + ". Change approach, or call complete_step with your best verdict.";
    }

    // Upstream's problem of a call the loop never dispatched, which a verdict sent after it in the turn is refused for.
    private const string DidNotRun = "did not run";

    // Upstream's sameTurnConclusion: the conclusion tool made to come last in its turn. An action batched with the verdict runs before it
    // (the loop runs a turn's calls together, and the verdict waits for the ones sent before it), and the step ends without a turn spent reading that action's result. The
    // verdict is refused when one of those calls did not run or failed, or when the last of them had no visible effect; the model reads
    // their results and concludes again.
    private static string? SameTurnConclusion(IReadOnlyList<(string Name, string? Problem)> earlier)
    {
        for (var index = 0; index < earlier.Count; index++)
        {
            var (name, problem) = earlier[index];
            if (problem is null)
            {
                continue;
            }

            // An earlier action can change nothing the tree lists and still land, such as typing into a password field, whose value the
            // tree masks; only the final action's lack of effect refuses.
            if (string.Equals(problem, NoEffect, StringComparison.Ordinal) && index < earlier.Count - 1)
            {
                continue;
            }

            return "Rejected: "
                + name
                + " "
                + problem
                + " in this turn, so the verdict sent with it was not taken. Read its result above, then act again or call complete_step.";
        }

        return null;
    }

    // Upstream's callProblem: why a verdict sent after this call in the same turn is refused, read off the result the model would read:
    // `failed` for a failure the loop guards count as one, `had no visible effect` for an action whose screen did not change though it
    // should have. A call the loop refused before it dispatched (a schema refusal, a tool the step does not offer) did not run.
    private static string? CallProblem(string name, ToolOutcome outcome)
    {
        if (outcome.ErrorText && IsRefusedBeforeDispatch(outcome.Content))
        {
            return DidNotRun;
        }

        if (outcome.ErrorText || !outcome.Succeeded || LoopGuards.IsFailedResult(name, outcome.Content))
        {
            return "failed";
        }

        return ScreenPresenter.ReportsNoEffect(outcome.Content) ? NoEffect : null;
    }

    // The AI SDK refuses these before it calls the tool: input its schema rejects, and a tool the step does not offer.
    private static bool IsRefusedBeforeDispatch(string content) =>
        content.StartsWith("failed: Invalid input for tool ", StringComparison.Ordinal)
        || content.StartsWith("failed: Model tried to call unavailable tool ", StringComparison.Ordinal);

    private static ModelTool SameTurnConclusion(ModelTool tool, bool recordsChecks) =>
        new()
        {
            Name = tool.Name,
            Description = tool.Description + (recordsChecks ? "" : SameTurnVerdictHint),
            Parameters = tool.Parameters,
        };

    // Upstream's withoutVerify: a same-turn verdict cannot be recorded, so its verify list is not read.
    private static ModelToolCall WithoutVerify(ModelToolCall call)
    {
        if (call.Arguments.ValueKind != JsonValueKind.Object || !call.Arguments.TryGetProperty("verify", out _))
        {
            return call;
        }

        var arguments = JsonNode.Parse(call.Arguments.GetRawText())!.AsObject();
        _ = arguments.Remove("verify");
        return new ModelToolCall
        {
            Id = call.Id,
            Name = call.Name,
            Arguments = JsonSerializer.SerializeToElement(arguments),
            ProviderMetadata = call.ProviderMetadata,
        };
    }

    // Upstream's LoopRun.freeToolChoiceRetry: a model that refuses a forced tool choice (an HTTP 400 naming tool_choice), or answers a
    // forced turn in prose, is asked again with auto on the same turn budget. The instructions already hold the tool-calls-only rule, so
    // nothing else in the request changes. The refusal is remembered: for the whole model when its message names the model, else for these
    // providerOptions, so later steps that match start in auto. Out of turns there is no retry to note: the step ends as STEP_NO_CONCLUSION.
    private static ModelToolChoice FreeToolChoiceRetry(
        IAgentModel model,
        IReadOnlyDictionary<string, JsonElement>? providerOptions,
        ForcedToolChoiceRefusal refusal,
        TurnLog turns,
        string? note
    )
    {
        if (note is not null)
        {
            turns.Note(note);
        }

        ToolChoice.RememberAutoToolChoice(model, providerOptions, refusal);
        return ModelToolChoice.Auto;
    }

    // Upstream's LoopRun.noticeToolChoiceDowngrade: a provider that downgraded a forced choice to auto on its own (a toolChoice warning
    // on a turn that otherwise succeeded) is treated like one that refused it: the rest of the step asks with auto under the
    // tool-calls-only rule. The downgrade is remembered for these providerOptions, since the warning does not say whether the model or the
    // options caused it, so later steps with the same options start in auto.
    private static ModelToolChoice NoticeToolChoiceDowngrade(
        IAgentModel model,
        IReadOnlyDictionary<string, JsonElement>? providerOptions,
        ModelToolChoice toolChoice,
        ModelResponse response,
        TurnLog turns
    )
    {
        if (!toolChoice.Forced || !response.Warnings.Any(ToolChoice.IsForcedToolChoiceDowngraded))
        {
            return toolChoice;
        }

        turns.Note(
            "the provider sent auto in place of a forced tool choice on turn "
                + turns.Used.ToString(CultureInfo.InvariantCulture)
                + ": continuing with auto"
        );
        ToolChoice.RememberAutoToolChoice(model, providerOptions, ForcedToolChoiceRefusal.Options);
        return ModelToolChoice.Auto;
    }

    /// <summary>
    /// The history with what the model wrote redacted, before it is sent back: a model that repeats a secret or a provider key it was shown,
    /// in an error or on a screen, must not be handed it again as text. Its tool calls stay as it made them, and so does its reasoning, which a
    /// provider signs and refuses once a character of it has changed. Upstream's <c>redactAssistantText</c>.
    /// </summary>
    private static List<ModelMessage> RedactAssistantText(List<ModelMessage> messages, Redactor redactor) =>
        [
            .. messages.Select(message =>
                message.Role == "assistant"
                && message.Content is { Length: > 0 } content
                && redactor.Redact(content) is var redacted
                && !string.Equals(redacted, content, StringComparison.Ordinal)
                    ? new ModelMessage
                    {
                        Role = message.Role,
                        Content = redacted,
                        ErrorText = message.ErrorText,
                        ToolCalls = message.ToolCalls,
                        ToolCallId = message.ToolCallId,
                        Name = message.Name,
                        ReasoningItems = message.ReasoningItems,
                        Images = message.Images,
                    }
                    : message
            ),
        ];

    // Upstream's LoopRun.firstRewritten: the index of the first message whose content is not what the last request sent at that
    // position, if any: a message the executor's PrepareMessages or the overflow shrink rewrote. The comparison is by value,
    // against what was kept from the last request rather than its message objects.
    private static int? FirstRewritten(IReadOnlyList<ModelMessage> messages, IReadOnlyList<string> last)
    {
        for (var position = 0; position < messages.Count && position < last.Count; position++)
        {
            if (MessageShape.ShapeOf(messages[position]) != last[position])
            {
                return position;
            }
        }

        return null;
    }

    // The executor's guidance, then the agent's project context (trusted, told to every turn), then the verdict rules for the tool the loop adds.
    private string SystemFor(StepExecutorContext context, bool recordsChecks)
    {
        var parts = new List<string>();
        if (options.System?.Invoke(context) is { } system && !string.IsNullOrWhiteSpace(system))
        {
            parts.Add(system);
        }

        if (!string.IsNullOrWhiteSpace(context.AgentContext))
        {
            parts.Add("Project context:\n" + context.AgentContext);
        }

        parts.Add(
            AgentTools.VerdictRules
                + "\n- "
                + (recordsChecks ? RecordingRule : SameTurnVerdictRule)
                + "\n- "
                + ToolCallsOnlyRule
        );
        return string.Join("\n\n", parts);
    }

    // One model turn. A request the model refused outright was no turn, and a timeout or a cancel ends the loop like any hard stop.
    private async Task<AiTraceTurn> CompleteAsync(
        IAgentModel model,
        string system,
        List<ModelMessage> messages,
        IReadOnlyList<ModelTool> tools,
        ModelToolChoice toolChoice,
        StepExecutorContext context,
        Redactor redactor,
        object generation,
        CancellationToken token
    )
    {
        var started = DateTimeOffset.UtcNow;
        var traced = await (context.Host?.Scope.Debug ?? DebugTrace.Off)
            .Time(Phases.Model, () => AiTraceModel.BeginAsync(
                    context.Host?.Scope.AiTrace,
                    model,
                    new ModelRequest
                    {
                        System = redactor.Redact(system),
                        Messages = RedactAssistantText(messages, redactor),
                        // The tools go out with every request, like the instructions, and their descriptions are read through the same redactor.
                        Tools =
                        [
                            .. tools.Select(tool => new ModelTool
                            {
                                Name = tool.Name,
                                Description = ProviderKeys.RedactStepText(context, tool.Description),
                                Parameters = tool.Parameters,
                            }),
                        ],
                        ToolChoice = toolChoice,
                        ProviderOptions = options.ProviderOptions ?? context.ProviderOptions,
                        MarkLatest = true,
                        Redactor = redactor,
                    },
                    token,
                    generation
                ))
            .ConfigureAwait(false);
        try
        {
            var response = traced.Response;
            context.Budgets.RecordModelCall(
                new ExecutorModelCall
                {
                    InputTokens = response.Usage?.InputTokens,
                    OutputTokens = response.Usage?.OutputTokens,
                    CacheReadTokens = response.Usage?.CacheReadTokens,
                    CacheWriteTokens = response.Usage?.CacheWriteTokens,
                    EstimatedCostUsd = response.Usage?.EstimatedCostUsd,
                    StartedAt = started,
                    DurationMs = (int)(DateTimeOffset.UtcNow - started).TotalMilliseconds,
                    ModelId = model.Name,
                    Reasoning = response.ReasoningText,
                }
            );
            return traced;
        }
        catch
        {
            // The turn is still open here; a budget stop must not leave the step unfinished in the trace.
            traced.Dispose();
            throw;
        }
    }

    private static async Task<ToolOutcome> RunToolAsync(
        ModelToolCall call,
        IReadOnlyList<ToolLoopTool> tools,
        VerdictTool verdict,
        StepExecutorContext context,
        CancellationToken token
    )
    {
        if (string.Equals(call.Name, VerdictTool.Name, StringComparison.Ordinal))
        {
            return verdict.Decide(call);
        }

        var tool = tools.FirstOrDefault(item =>
            string.Equals(item.Definition.Name, call.Name, StringComparison.Ordinal)
        );
        if (tool is null)
        {
            // The AI SDK's refusal of a tool the step does not offer: it names the tool and lists the vocabulary the step does offer.
            return ToolOutcome.Fail(
                "Model tried to call unavailable tool '"
                    + call.Name
                    + "'. Available tools: "
                    + string.Join(", ", tools.Select(item => item.Definition.Name).Append(VerdictTool.Name))
                    + "."
            );
        }

        // A tool the executor added to its own loop never reaches `budgets.RunToolAsync`, so nothing records its call. It is recorded here as a
        // gap: a value the tool returned is this run's data, and replay hands over before it (upstream's toolGaps).
        if (
            !tool.IsRecordedByHarness
            && context.Budgets is StepAccounting accounting
            && !accounting.ReplayingTrace
            && accounting.TraceRecording
        )
        {
            accounting.RecordGap(call.Name);
        }

        try
        {
            var result = await tool.ExecuteAsync(call, token).ConfigureAwait(false);
            return new ToolOutcome
            {
                Content = result.Content,
                Succeeded = !result.Failed,
                Pixels = result.Pixels,
                ErrorText = result.ErrorText,
            };
        }
        catch (E2EException ex) when (!StepExecutors.IsRuntimeHardStop(ex))
        {
            return ToolOutcome.Fail(ex);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or E2EException))
        {
            return ToolOutcome.Fail(call.Name + " failed: " + ex.Message);
        }
    }
}

/// <summary>
/// The model turns of one step, as upstream's <c>LoopRun</c> keeps them (<c>tool-loop.ts</c>): every turn that ran, the loop's
/// own notes beside the turn they followed, and the bounded tail handed to the step through <see cref="StepExecutorContext.AttachTurns"/>
/// each time one changes, so a step the clock ends keeps its turns.
/// </summary>
internal sealed class TurnLog(StepExecutorContext context)
{
    // Per-turn clips: the model's prose, one tool call's arguments, one tool result.
    private const int MaxTurnTextChars = 1_000;
    private const int MaxTurnCallChars = 400;
    private const int MaxTurnResultChars = 600;

    // The report keeps the last turns of a step, each clipped again to this.
    private const int MaxReportedTurns = 12;
    private const int MaxReportedCalls = 8;
    private const int MaxReportedCallChars = 200;
    private const int MaxReportedOutcomeChars = 600;

    // The loop's own notes on a reported turn, kept past the outcome clip.
    private const int MaxReportedNotesChars = 1_000;

    // Transcript ceiling per step; enough for every turn without unbounded logs.
    private const int MaxTranscriptChars = 262_144;

    private const string LoopNote = "[loop] ";

    private readonly Redactor _redactor = context.Host?.Scope.Redactor ?? Redactor.None;
    private readonly List<LoopTurn> _turns = [];

    // Loop notes from before the first turn.
    private readonly List<string> _preamble = [];

    /// <summary>The number of the turn that runs next.</summary>
    public int Next => _turns.Count + 1;

    /// <summary>The number of turns that ran (upstream's <c>turnsUsed</c>).</summary>
    public int Used => _turns.Count;

    /// <summary>Records one turn: what the model said and called. The tool results are added as each lands.</summary>
    public LoopTurn Begin(ModelResponse response)
    {
        var turn = new LoopTurn(
            Next,
            [
                .. response.ToolCalls.Select(call =>
                    call.Name
                    + "("
                    + Clipped(
                        call.Arguments.ValueKind == JsonValueKind.Undefined ? "{}" : call.Arguments.GetRawText(),
                        MaxTurnCallChars
                    )
                    + ")"
                ),
            ]
        );
        if (response.Content?.Trim() is { Length: > 0 } text)
        {
            turn.Results.Add("assistant: " + Clipped(text, MaxTurnTextChars));
        }

        _turns.Add(turn);
        Attach();
        return turn;
    }

    public void AddResult(LoopTurn turn, string tool, string content)
    {
        turn.Results.Add("[" + tool + "] " + Clipped(content, MaxTurnResultChars));
        Attach();
    }

    /// <summary>A loop event between turns is written onto the turn it followed, so the report and the transcript both show it where it happened; before the first turn it opens the record.</summary>
    public void Note(string text)
    {
        (_turns.Count == 0 ? _preamble : _turns[^1].Notes).Add(LoopNote + text);
        Attach();
    }

    private void Attach()
    {
        if (_turns.Count == 0 && _preamble.Count == 0)
        {
            return;
        }

        context.AttachTurns([
            .. _turns
                .TakeLast(MaxReportedTurns)
                .Select(turn => new StepTurn(
                    turn.Index,
                    [.. turn.Calls.Take(MaxReportedCalls).Select(call => Truncate(call, MaxReportedCallChars))],
                    ReportedOutcome(turn)
                )),
        ]);
        var transcript = new List<string>(_preamble);
        transcript.AddRange(
            _turns.Select(turn =>
                string.Join(
                    '\n',
                    [
                        $"--- turn {turn.Index} ---",
                        .. turn.Calls.Select(call => "tool call: " + call),
                        string.Join('\n', turn.Results),
                        .. turn.Notes,
                    ]
                )
            )
        );
        context.AttachTranscript(Truncate(string.Join('\n', transcript), MaxTranscriptChars));
    }

    // The tool results clipped, and the loop's notes after them, clipped apart, since they come last and one clip would drop them.
    private static string ReportedOutcome(LoopTurn turn)
    {
        var outcome = Truncate(string.Join('\n', turn.Results), MaxReportedOutcomeChars);
        return turn.Notes.Count == 0
            ? outcome
            : outcome + "\n" + Truncate(string.Join('\n', turn.Notes), MaxReportedNotesChars);
    }

    // Redacted before it is cut: a cut can split a secret in two, and the redactor no longer matches half of one.
    // Upstream clips first. This is a deliberate difference.
    private string Clipped(string text, int max) => Truncate(_redactor.Redact(text), max);

    /// <summary>Cuts <paramref name="text"/> to <paramref name="max"/> characters, never between the halves of a surrogate pair.</summary>
    internal static string Truncate(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var end = max > 0 && char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..end] + "…[truncated]";
    }
}

/// <summary>One turn as the loop keeps it: the loop's notes apart from what the model and the tools produced.</summary>
internal sealed class LoopTurn(int index, IReadOnlyList<string> calls)
{
    public int Index { get; } = index;

    public IReadOnlyList<string> Calls { get; } = calls;

    /// <summary>The model's prose, then one line per tool result.</summary>
    public List<string> Results { get; } = [];

    /// <summary>Loop events after the turn (a reply without a tool call, a shrunk history), each prefixed with <c>[loop] </c>.</summary>
    public List<string> Notes { get; } = [];
}
