// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// Why a vision call fell back to tree-only input. Pixel evidence degrades rather than fails, except under
/// <see cref="VisionMode.Only"/>, which fails with <c>POLICY_DENIED</c> naming the reason.
/// </summary>
public enum VisionDegradation
{
    /// <summary>The engine masked fewer regions than the tree has secure nodes, so the image cannot be proven redacted.</summary>
    MaskingUnproven,

    /// <summary>The engine captures no pixels.</summary>
    UnsupportedCapability,
}

/// <summary>The closed set of step kinds (upstream's <c>STEP_KINDS</c>).</summary>
internal enum StepKind
{
    Agent,
    Locator,
    Assertion,
    Screen,
    App,
    Session,
    Resource,

    /// <summary>A group of calls the test names with <c>Step(title, body)</c>; its label is the title.</summary>
    Step,
}

/// <summary>Names of the steps the runner itself records (upstream's <c>TEST_STEP_API</c>).</summary>
internal static class StepApis
{
    /// <summary>The api of a step the test names with <c>Step</c>, the one step of kind <see cref="StepKind.Step"/>.</summary>
    public const string TestStepApi = "test.step";
}

/// <summary>How a step ended. A step still running is <see cref="Passed"/> until it fails.</summary>
internal enum StepStatus
{
    Passed,
    Failed,
    Blocked,
    TimedOut,
    Cancelled,
}

/// <summary>The hooks a step can run in outside the test body.</summary>
internal enum StepPhase
{
    BeforeEach,
    AfterEach,
}

/// <summary>What a child event of a step is.</summary>
internal enum StepEventKind
{
    Poll,
    Observation,
    Model,
    Policy,
    Engine,
    Schema,

    /// <summary>Where the app went on its own (a navigation the engine did not start, a tab, a frame), in <see cref="StepEvent.Detail"/>.</summary>
    Navigation,

    /// <summary>An HTTP request the app made, in <see cref="StepEvent.Network"/>.</summary>
    Network,
}

/// <summary>How a child event of a step ended.</summary>
internal enum StepEventStatus
{
    Passed,
    Failed,
    Cancelled,
}

/// <summary>The work a running agent step can be waiting on; see <see cref="StepProgress"/>.</summary>
internal enum StepActivity
{
    Observe,
    Model,
    Action,
}

/// <summary>The names the report gives step values: lower case, with a hyphen where the status has two words.</summary>
internal static class StepNames
{
    public static string Of(StepKind kind) => kind.ToString().ToLowerInvariant();

    public static string Of(StepStatus status) =>
        status == StepStatus.TimedOut ? "timed-out" : status.ToString().ToLowerInvariant();
}

/// <summary>
/// Child event of one public step: polls, model calls, policy decisions. <see cref="StartedAt"/> is when the event began, not when it
/// was recorded, so events sorted by it are in causal order while the step's list is in recording order.
/// </summary>
internal sealed record StepEvent
{
    public required StepEventKind Kind { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Settable because a repeated request folds into the event already recorded.</summary>
    public long DurationMs { get; set; }

    public StepEventStatus Status { get; init; } = StepEventStatus.Passed;

    public string? Name { get; init; }

    public long? Count { get; set; }

    /// <summary>A <c>model</c> event's input tokens, present only when the provider reported a representable count (upstream's <c>tokenFields</c>).</summary>
    public long? InputTokens { get; init; }

    public long? OutputTokens { get; init; }

    public int? Bytes { get; init; }

    /// <summary>A <c>policy</c> event's verdict on the proposal it judged.</summary>
    public PolicyDecision? Decision { get; init; }

    public string? Code { get; init; }

    /// <summary>Redacted human prose for what the event did, bounded. Secret values never appear: the name stands in.</summary>
    public string? Detail { get; set; }

    /// <summary>
    /// A <c>model</c> event's bounded, redacted excerpt of the reasoning the turn produced, when the provider returned one. The full
    /// text lives in the AI trace, never here.
    /// </summary>
    public string? Reasoning { get; init; }

    /// <summary>Structured HTTP details of a <see cref="StepEventKind.Network"/> event.</summary>
    public StepEventNetwork? Network { get; set; }
}

/// <summary>A request recorded on a <see cref="StepEventKind.Network"/> step event (upstream's <c>StepEventNetwork</c>).</summary>
internal sealed record StepEventNetwork(
    string Method,
    string Url,
    int? Status = null,
    string? Error = null,
    string? ResourceType = null,
    string? ContentType = null,
    long? ResponseBytes = null,
    string? ResponseBody = null
);

/// <summary>The accounting of one agent step. The port does not measure the pixel bytes upstream also keeps.</summary>
internal sealed record StepMetrics
{
    public int ModelCalls { get; init; }

    public int ActionSteps { get; init; }

    public int ContextBytes { get; init; }

    public int LedgerBytes { get; init; }

    /// <summary>The largest observation the step read, in bytes of the text a model reads: 0 for a step that read none.</summary>
    public int ObservationBytes { get; init; }

    /// <summary>The size in bytes of the largest screenshot the step handed to its model; null when it handed none (upstream's <c>pixelBytes</c>).</summary>
    public int? PixelBytes { get; init; }
}

/// <summary>
/// Model usage for one model-backed step (upstream's <c>StepModelInfo</c>), with the provenance fields upstream reports:
/// <c>endpoint</c>, <c>adapterVersion</c>, and <c>policyVersion</c>. <see cref="IAgentModel.Name"/> already spells provider and model
/// id together, so a step normally carries it in <see cref="Model"/> and no <see cref="Provider"/>.
/// </summary>
internal sealed record StepModelInfo
{
    /// <summary>Who answered; absent when the executor reported none.</summary>
    public string? Provider { get; init; }

    /// <summary>Which model answered; absent when the executor reported none.</summary>
    public string? Model { get; init; }

    /// <summary>Where the model answered; absent for a model that does not say, which the report writes as <c>provider-default</c>.</summary>
    public string? Endpoint { get; init; }

    /// <summary>What called the model; absent for a model that does not say, which the report writes as the SDK adapter version.</summary>
    public string? AdapterVersion { get; init; }

    /// <summary>
    /// The policy the calls ran under: <c>policy-0.3</c> for a judgment (upstream's <c>POLICY_VERSION</c>), or
    /// <c>&lt;executor&gt;/&lt;version&gt;</c> for an executor step (upstream's <c>StepAccounting.modelInfo</c>). Absent for a record
    /// that does not say, which the report writes as <c>unversioned</c>.
    /// </summary>
    public string? PolicyVersion { get; init; }

    public int Calls { get; init; }

    public TokenAccounting TokenAccounting { get; init; } = TokenAccounting.Provider;

    public long PeakTokensPerCall { get; init; }

    public long InputTokens { get; init; }

    public long OutputTokens { get; init; }

    /// <summary>Input tokens the provider served from its prompt cache, summed over the step's calls; null unless the provider reports the split. They are part of <see cref="InputTokens"/>.</summary>
    public long? CacheReadTokens { get; init; }

    public long? CacheWriteTokens { get; init; }

    /// <summary>The summed cost of the calls that reported one; null when none did.</summary>
    public double? EstimatedCostUsd { get; init; }
}

/// <summary>One model turn of an agent step: the tool calls the model made and what came back, each bounded (upstream's <c>StepTurn</c>).</summary>
/// <param name="Index">One-based turn number within the step.</param>
/// <param name="Calls"><c>tap({"target":"n19"})</c>, one per tool call, arguments clipped.</param>
/// <param name="Outcome">The tool results of the turn, clipped.</param>
public sealed record StepTurn(int Index, IReadOnlyList<string> Calls, string Outcome);

/// <summary>Where a line the app logged came from (upstream's <c>AppLogSource</c>).</summary>
public enum AppLogSource
{
    Console,
    Error,
    Network,
    System,
}

/// <summary>How bad a line the app logged was (upstream's <c>LogLevel</c>).</summary>
public enum AppLogLevel
{
    Info,
    Warning,
    Error,

    /// <summary>Reaches <see cref="App.Logs"/> only: the trace page leaves it out.</summary>
    Debug,
}

/// <summary>One line the app logged during an attempt, redacted and bounded, with the index of the step that was running (upstream's <c>AppLogRecord</c>).</summary>
internal sealed record AppLogRecord(
    AppLogSource Source,
    AppLogLevel Level,
    string Text,
    DateTimeOffset At,
    int? Step = null
);

/// <summary>What became of a step's recording once the attempt settled (upstream's <c>CacheWrite</c>).</summary>
internal enum CacheWrite
{
    Saved,
    Kept,
    Unconfirmed,
    Evicted,
    NoChange,
    NotWritten,
}

/// <summary>Agent-specific step detail attached while the step is still running.</summary>
internal sealed record StepAgentDetails
{
    public StepMetrics? Metrics { get; init; }

    /// <summary>The model provenance and usage the step reports (upstream's <c>StepAgentDetails.model</c>).</summary>
    public StepModelInfo? Model { get; init; }

    public CacheInfo? Cache { get; init; }

    /// <summary>The model turns the executor attached, most recent last; null when it attached none.</summary>
    public IReadOnlyList<StepTurn>? Turns { get; init; }

    /// <summary>True when at least one semantic observation in the step was truncated.</summary>
    public bool? ObservationTruncated { get; init; }

    /// <summary>The revision of the screen the step read last (<see cref="E2E.Engine.Observation.Revision"/>).</summary>
    public string? ObservationRevision { get; init; }

    /// <summary>The bytes of the agent's context a judgment sends (upstream's <c>metrics.contextBytes</c> of its invocation).</summary>
    public int? ContextBytes { get; init; }

    /// <summary>The size in bytes of an observation the step read; the step keeps the largest.</summary>
    public int? ObservationBytes { get; init; }

    /// <summary>Absent when the step failed before a judgment could be requested.</summary>
    public string? Explanation { get; init; }

    /// <summary>True when a screenshot went to the step's model as input (upstream's <c>visionInput</c>).</summary>
    public bool? VisionInput { get; init; }

    /// <summary>Why pixels the step asked for did not become model input, when they did not (upstream's <c>visionDegraded</c>).</summary>
    public VisionDegradation? VisionDegraded { get; init; }
}

/// <summary>The viewport a step established.</summary>
internal sealed record StepViewport(int Width, int Height, double Scale);

/// <summary>One step of an attempt: a public API call, what it did, and how it ended.</summary>
internal sealed class StepRecord
{
    public required string Id { get; init; }

    public required int Index { get; init; }

    public required StepKind Kind { get; init; }

    public required string Api { get; init; }

    public required string Label { get; init; }

    /// <summary>
    /// The context the step ran on, when it is not the test's own: one the test made beside it with <see cref="E2ESession.LaunchAsync(TestLaunchOptions)"/>, by its name.
    /// Null for a step of the test's own session.
    /// </summary>
    public string? Actor { get; init; }

    /// <summary>The index of the <c>Step</c> the step ran inside; null for a step outside one.</summary>
    public int? Parent { get; init; }

    /// <summary>The test line the step was called from; null when no project line was on the stack.</summary>
    public SourceLocation? Source { get; init; }

    public StepStatus Status { get; set; } = StepStatus.Passed;

    public required DateTimeOffset StartedAt { get; init; }

    public long DurationMs { get; set; }

    /// <summary>True when at least one semantic observation in the step was truncated.</summary>
    public bool? ObservationTruncated { get; set; }

    public string? Explanation { get; set; }

    /// <summary>True when a screenshot went to the step's model as input.</summary>
    public bool? VisionInput { get; set; }

    /// <summary>Why pixels the step asked for did not become model input, when they did not.</summary>
    public VisionDegradation? VisionDegraded { get; set; }

    /// <summary>The revision of the screen the step read last; null for a step that read none.</summary>
    public string? ObservationRevision { get; set; }

    public StepViewport? Viewport { get; set; }

    public StepMetrics? Metrics { get; set; }

    public CacheInfo? Cache { get; set; }

    /// <summary>What became of the step's recording once the attempt settled; null until then, and for a step with no recording.</summary>
    public CacheWrite? CacheWrite { get; set; }

    /// <summary>The model's usage across the step's calls; null for a step that made none.</summary>
    public StepModelInfo? Model { get; set; }

    /// <summary>The accumulator behind <see cref="Model"/> (upstream's <c>StepAccounting.usage</c>).</summary>
    public ModelUsage Usage { get; } = new();

    /// <summary>The model turns of an agent step, most recent last, bounded.</summary>
    public IReadOnlyList<StepTurn>? Turns { get; set; }

    /// <summary>The step's child events. An engine reports from its own threads, even after the step ended, while reports read the list.</summary>
    public StepEvents Events { get; } = new();

    /// <summary>The configured agent an agent step ran with, by name.</summary>
    public string? Agent { get; set; }

    /// <summary>The hook the step ran in; null for a step of the test body.</summary>
    public StepPhase? Phase { get; init; }

    public SerializedError? Error { get; set; }

    public List<string> Artifacts { get; } = [];

    /// <summary>How the last screen the step saw differs from the step before's; null when it saw none.</summary>
    public StepScreen? Screen { get; set; }

    /// <summary>Set once the attempt's trace is discarded: no network event of the step keeps a response body after that.</summary>
    public bool DiscardsResponseBodies { get; set; }
}

/// <summary>Whether a step ran on the test's own session, not on one the test drives beside it. Upstream's <c>isOwnStep</c>.</summary>
internal static class OwnSteps
{
    public static bool IsOwnStep(StepRecord step) => step.Actor is null;
}

/// <summary>Whose progress a notification is: IDs join live progress to the report. Step indexes are local to each test.</summary>
/// <param name="AttemptId">The attempt the step is of.</param>
/// <param name="AttemptIndex">The attempt's index.</param>
/// <param name="StepId">The step's id.</param>
/// <param name="StepIndex">The step's index.</param>
/// <param name="Actor">The session the step ran on when it is not the test's own; see <see cref="StepRecord.Actor"/>.</param>
/// <param name="ParentStepId">The id of the <c>Step</c> the step runs inside; see <see cref="StepRecord.Parent"/>.</param>
internal sealed record StepProgressIdentity(
    string AttemptId,
    int AttemptIndex,
    string StepId,
    int StepIndex,
    string? Actor = null,
    string? ParentStepId = null
);

/// <summary>What a progress notification says.</summary>
internal enum StepProgressPhase
{
    Start,
    End,
    Event,

    /// <summary>What the running step waits on right now. Emitted as each begins; the matching event reports its end.</summary>
    Activity,

    /// <summary>The trace cache took the step (<see cref="StepProgress.Active"/>), or handed it to the model after a replay that could not finish it.</summary>
    Replay,
}

/// <summary>Upstream's <c>Pick&lt;StepCacheInfo, 'mode' | 'reason'&gt;</c>: the cache part of an end progress.</summary>
internal sealed record StepProgressCache(string Mode, string? Reason = null);

/// <summary>
/// Live progress notification for one step, streamed to reporters as the step runs. Derived from the same records the report
/// persists; the report stays the canonical record. Which members are set depends on <see cref="Phase"/>.
/// </summary>
internal sealed record StepProgress
{
    public required StepProgressPhase Phase { get; init; }

    public StepProgressIdentity? Identity { get; init; }

    public required string Api { get; init; }

    /// <summary>Start and end.</summary>
    public StepKind? Kind { get; init; }

    /// <summary>Start and end.</summary>
    public string? Label { get; init; }

    /// <summary>End.</summary>
    public StepStatus? Status { get; init; }

    /// <summary>End: whether the step checks state, so its failure implicates the recordings before it.</summary>
    public bool Verifies { get; init; }

    /// <summary>End.</summary>
    public long DurationMs { get; init; }

    /// <summary>End.</summary>
    public int ModelCalls { get; init; }

    /// <summary>End: how the trace cache took part, as the finished step records it. Null when the cache was not consulted.</summary>
    public StepProgressCache? Cache { get; init; }

    /// <summary>End: the same redacted error the finished step records.</summary>
    public SerializedError? Error { get; init; }

    /// <summary>End.</summary>
    public string? Explanation { get; init; }

    /// <summary>Start: where the test called the step, as its record has it; null when the call site is not in the project.</summary>
    public SourceLocation? Source { get; init; }

    /// <summary>Event.</summary>
    public StepEvent? Event { get; init; }

    /// <summary>Activity.</summary>
    public StepActivity? Activity { get; init; }

    /// <summary>Replay.</summary>
    public bool Active { get; init; }
}

/// <summary>What a wait at a hold is: a step about to run, or a <c>screen.pause()</c> (upstream's <c>StepHoldRequest.kind</c>).</summary>
internal enum StepHoldKind
{
    Step,
    Pause,
}

/// <summary>
/// A step or pause about to wait at a hold: what the person stepping through the test is shown (upstream's
/// <c>StepHoldRequest</c>). The label is already redacted.
/// </summary>
internal sealed record StepHoldRequest(
    StepHoldKind Kind,
    int Number,
    string Api,
    string Label,
    SourceLocation? Source = null
);

/// <summary>
/// Options for holding an attempt at steps and pauses (upstream's <c>RecorderHold</c>): <see cref="Ask"/> waits at each
/// <c>screen.pause()</c> call, and before each step when <see cref="Steps"/> is set. If it resolves, the attempt continues;
/// if it throws, the attempt fails. The token is aborted if the wait is abandoned.
/// </summary>
internal sealed record RecorderHold(Func<StepHoldRequest, CancellationToken, Task> Ask, bool Steps);

/// <summary>Per-step options for <see cref="StepRecorder.RunAsync{T}"/>.</summary>
internal sealed record StepRunOptions
{
    /// <summary>
    /// Whether the step checks state rather than producing it: a deterministic assertion, a locator wait, or an agent judgment. Only
    /// such a step passing can confirm a staged action trace. An act passing is the executor's opinion of its own work, and an app or
    /// locator action passing proves only that the action could be performed. Declared where the step is minted, so the rule
    /// cannot drift from the api names.
    /// </summary>
    public bool Verifies { get; init; }

    /// <summary>The configured agent an agent step runs with, recorded on the step.</summary>
    public string? Agent { get; init; }
}

/// <summary>Where steps are counted: a recorder, or a test's recorder that counts the steps of the sessions it mirrors. Upstream's <c>report</c> of a <c>StepRecorder</c>.</summary>
internal interface IStepReport
{
    /// <summary>Steps opened so far: the next step's index.</summary>
    int Opened { get; }

    /// <summary>Agent steps that have passed.</summary>
    int CompletedAgentSteps { get; }

    /// <summary>Counts one more passed agent step, and returns how many have passed.</summary>
    int CompleteAgentStep();
}

/// <summary>Options for a <see cref="StepRecorder"/>.</summary>
internal sealed record StepRecorderOptions
{
    /// <summary>The report that counts this recorder's steps, for the recorder of a session whose steps a test's recorder mirrors. Null when the recorder is its own report.</summary>
    public IStepReport? Report { get; init; }

    /// <summary>The report-owning attempt; serial members share their group's attempt identity.</summary>
    public (string Id, int Index)? Attempt { get; init; }

    /// <summary>Caps events retained per step. The runner fixes it at 1000.</summary>
    public int MaxEventsPerStep { get; init; } = 1_000;

    /// <summary>Live progress sink; null in contexts with no reporter to feed.</summary>
    public Action<StepProgress>? OnProgress { get; init; }

    /// <summary>Takes each progress with the record it is of, for the recorder of a session whose steps a test's recorder mirrors (<see cref="GuestSteps"/>). Upstream's <c>mirror</c>.</summary>
    public Action<StepProgress, StepRecord>? Mirror { get; init; }

    /// <summary>The project root; with it, every step and step error names the test line it came from.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>Replaces secret values in a step's label, and in its error's message, before the record keeps them.</summary>
    public Func<string, string>? Redact { get; init; }

    /// <summary><see cref="Redact"/> for text cut at a length limit (<see cref="Redactor.RedactCut"/>), such as an app log field; <see cref="Redact"/> without it. Upstream's <c>redactCut</c>.</summary>
    public Func<string, string>? RedactCut { get; init; }

    /// <summary>Cuts every running step when it fires: the step fails with <c>CANCELLED</c> and its body is abandoned.</summary>
    public CancellationToken Cancellation { get; init; }

    /// <summary>The running phase's signal, read when a step starts: a step that starts with it already cut is refused, and not recorded.</summary>
    public Func<CancellationToken>? Signal { get; init; }

    /// <summary>
    /// What the running phase's signal aborted with, read when a cancelled step fails (upstream's <c>signal.reason</c>): a step another abort reached first fails
    /// with it, as <c>NameRunning</c> leaves it, instead of a bare cancellation. Null when the signal carries none.
    /// </summary>
    public Func<Exception?>? Reason { get; init; }

    /// <summary>
    /// The attempt's AI trace scope for the agent a step runs as; null when the attempt is not traced. Each step narrows it to its own api and label.
    /// </summary>
    public Func<string?, AiTraceActiveScope?>? AiTrace { get; init; }

    /// <summary>
    /// Throws a failed step's error classified and redacted, as its record keeps it: a program with no report around it reads the thrown
    /// error itself, so it must carry a code, and an engine's message quotes the screen. Off in a run, whose report classifies and redacts.
    /// Upstream's <c>redactThrown</c>.
    /// </summary>
    public bool RedactThrown { get; init; }

    /// <summary>
    /// How many finished steps the recorder keeps, oldest dropped first. A run keeps them all for its report; a program's session has no
    /// report and may take millions of steps. Step indexes go on counting. Null keeps every step. Upstream's <c>retainSteps</c>.
    /// </summary>
    public int? RetainSteps { get; init; }

    /// <summary>
    /// Set to wait at held steps and pauses. Without it, a pause returns right away. Upstream's <c>hold</c>.
    /// </summary>
    public RecorderHold? Hold { get; init; }

    /// <summary>
    /// Whether the test has already failed (<see cref="AttemptScope.TestFailed"/>): verification stops there, so a check passing in teardown proves
    /// nothing a failed test recorded. .NET-only bridge for a framework that fails the test outside the session's own steps.
    /// </summary>
    public Func<bool>? TestFailed { get; init; }
}

/// <summary>A step's events, safe to append to while another thread reads: a read sees the events as of that moment.</summary>
internal sealed class StepEvents : IReadOnlyList<StepEvent>
{
    private readonly Lock _gate = new();
    private StepEvent[] _items = [];

    public int Count => Volatile.Read(ref _items).Length;

    public StepEvent this[int index] => Volatile.Read(ref _items)[index];

    public void Add(StepEvent item)
    {
        lock (_gate)
        {
            _items = [.. _items, item];
        }
    }

    public void AddRange(IEnumerable<StepEvent> items)
    {
        lock (_gate)
        {
            _items = [.. _items, .. items];
        }
    }

    /// <summary>Removes the event at <paramref name="index"/>; a reader that holds the earlier list keeps it.</summary>
    public void RemoveAt(int index)
    {
        lock (_gate)
        {
            _items = [.. _items.Take(index), .. _items.Skip(index + 1)];
        }
    }

    public IEnumerator<StepEvent> GetEnumerator() =>
        ((IEnumerable<StepEvent>)Volatile.Read(ref _items)).GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
