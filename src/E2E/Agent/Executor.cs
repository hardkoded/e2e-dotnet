// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E;

/// <summary>
/// Upstream's <c>StepExecutor</c> (<c>agent/executor.ts</c>): the part of an act step that thinks. The runtime owns
/// the step's cache, budget, deadline, and verdict; an executor reads the screen, acts through the context, and
/// returns a verdict. Swapping executors changes the thinking, never the safety, the budgets, or the verdict grammar.
/// <para>
/// An executor is trusted project code, in the same trust domain as the test project that builds it: it may hold its
/// own model and credentials. What the runtime enforces against it is accounting, not secrecy: the budgets, the
/// deadline, the recording, and the verdict grammar hold whoever thinks.
/// </para>
/// </summary>
public interface IStepExecutor
{
    string Name { get; }

    /// <summary>The version this executor reports. Upstream's <c>version</c>.</summary>
    string? Version => null;

    /// <summary>
    /// How the executor takes part in the step cache. Upstream's <c>cache</c>. <see cref="ExecutorCache.Off"/> never replays a cached
    /// recording for the executor's steps and records none, so every step reaches <see cref="IStepExecutor.RunStepAsync"/>. Under <c>cache.strict</c> its
    /// <c>act</c> steps fail with <c>REPLAY_MISSING</c> instead of reaching it.
    /// </summary>
    ExecutorCache Cache => ExecutorCache.Inherit;

    /// <summary>
    /// The model this executor brought, if it has one. Config resolution reads it as the agent's model when the entry sets
    /// none, so one executor drives both <c>act</c> and the judgments. <c>INVALID_CONFIG</c> when both are set and differ.
    /// </summary>
    IAgentModel? Model => null;

    /// <summary>
    /// The model the judgments (<c>assert</c> through <see cref="AssertOptions"/>, <c>waitFor</c>, and <c>extract</c>) call
    /// for this executor's agent, when it differs from <see cref="Model"/>. <c>INVALID_CONFIG</c> when the entry sets another.
    /// </summary>
    IAgentModel? Judge => null;

    /// <summary>
    /// Whether the executor honors <see cref="AssertOptions.Vision"/>: the mode reaches it as <see cref="ExecutorStep.Vision"/>. Without
    /// this, the option fails the call with <c>UNSUPPORTED_CAPABILITY</c>, since only the executor decides what its model sees. Upstream's <c>vision</c>.
    /// </summary>
    bool Vision => false;

    /// <summary>
    /// Whether the executor offers the tools of <see cref="ActOptions.Tools"/> to its model: they reach it as <see cref="ExecutorStep.Tools"/>.
    /// Without this, the option fails the call with <c>UNSUPPORTED_CAPABILITY</c>, since a tool the model never sees is a step that cannot
    /// do what the test asked. Upstream's <c>tools</c>.
    /// </summary>
    bool Tools => false;

    /// <summary>
    /// Whether <see cref="AnswerAsync"/> answers judgment questions on this executor's own model. With it, <c>WaitFor</c> and
    /// <c>Extract</c> run on the executor when the agent has no <c>Judge</c> or <c>Model</c>; without it they need one of the two.
    /// Upstream's optional <c>answer</c>: a member that is there or not has no C# form, so the executor says so here.
    /// </summary>
    bool Answers => false;

    /// <summary>
    /// Answers one judgment question on the executor's own model. Upstream's <c>answer</c>. The runner has already captured and
    /// redacted the evidence, and it validates the answer and asks again when it is invalid: the executor only gets the text to its
    /// model and the reply back. Called only when <see cref="Answers"/> is true.
    /// </summary>
    /// <param name="question">The question, with the evidence and the attempt it belongs to.</param>
    /// <param name="cancellationToken">Ends when the test is cancelled or the call's deadline expires. Upstream's <c>question.signal</c>.</param>
    Task<ExecutorAnswer> AnswerAsync(ExecutorQuestion question, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The executor \"" + Name + "\" answers no judgment questions.");

    /// <summary>
    /// A copy of this executor that also follows <see cref="ExecutorExtension.System"/> and offers <see cref="ExecutorExtension.Tools"/>,
    /// or null when it takes no extension. Upstream's optional <c>extend</c>. <c>e2e explore</c> runs on an executor that has this, with
    /// its exploration rules and <c>report_finding</c>; without it, explore runs the built-in agent in the executor's place.
    /// </summary>
    IStepExecutor? Extend(ExecutorExtension extension) => null;

    /// <summary>
    /// Runs one step. <paramref name="cancellationToken"/> ends when the test is cancelled, when the step deadline
    /// passes, or on any other hard stop. Stop promptly: the runtime settles the step at the hard stop either way, so
    /// a late verdict is never trusted over it.
    /// </summary>
    Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken);
}

/// <summary>
/// Trace-cache participation for an executor's steps. Upstream's <c>cache: 'inherit' | 'off'</c>.
/// </summary>
public enum ExecutorCache
{
    /// <summary>Follows the configured cache mode.</summary>
    Inherit,

    /// <summary>
    /// Never replays a cached trace for the executor's steps and records none, so every step reaches
    /// <see cref="IStepExecutor.RunStepAsync"/>. For an executor whose own history or memory is the source of truth.
    /// </summary>
    Off,
}

/// <summary>
/// What an executor receives for one step (upstream's <c>StepExecutorContext</c>). The runtime builds it. A test of an
/// executor can build its own and override the members it reads: each one that does work throws until it is overridden.
/// </summary>
public class StepExecutorContext
{
    public required ExecutorStep Step { get; init; }

    /// <summary>The attempt this step runs in: its identity, the signal that ends it, and the scratch memory.</summary>
    public required ExecutorAttempt Attempt { get; init; }

    /// <summary>The target this step runs on.</summary>
    public required ExecutorTargetInfo Target { get; init; }

    /// <summary>Present when a cached replay ran part of this step before it handed the step over.</summary>
    public ReplayedPrefix? ReplayedPrefix { get; init; }

    /// <summary>
    /// When recording, turns the model's observations into durable replay checks. A rejection names what to fix, so the agent can
    /// correct it. Null when the step is not recorded.
    /// </summary>
    public RecordChecksDelegate? RecordChecks { get; init; }

    private readonly bool _verifyOnly;

    /// <summary>
    /// True when a cached replay already ran this step's actions and its checks did not confirm the outcome, or when a recording step's
    /// verify proposal was rejected: the executor judges, without acting, whether the step's outcome holds on the current screen. The
    /// harness refuses every mutating action of such a step.
    /// </summary>
    public bool VerifyOnly
    {
        get => VerifyOnlyNow();
        init => _verifyOnly = value;
    }

    /// <summary>The live answer of <see cref="VerifyOnly"/>: a cache session may begin rejecting actions after the context was built.</summary>
    protected virtual bool VerifyOnlyNow() => _verifyOnly;

    /// <summary>The model the agent's entry is configured with, or the one the executor brought. Null when there is none.</summary>
    public IAgentModel? Model { get; init; }

    /// <summary>The agent's provider options, keyed by provider. The built-in executor sends them with every model call unless it was given its own.</summary>
    public IReadOnlyDictionary<string, JsonElement>? ProviderOptions { get; init; }

    /// <summary>The completed earlier steps of this attempt, serialized for prompt context, one per line, oldest first. Empty when none.</summary>
    public string Ledger { get; init; } = "";

    /// <summary>
    /// Trusted project/test context, redacted: the agent's <c>Context</c>, then the test's <c>agentContext</c>, one per line. Null when
    /// both are blank.
    /// </summary>
    public string? AgentContext { get; init; }

    public required IExecutorBudgets Budgets { get; init; }

    public required IExecutorActions Actions { get; init; }

    /// <summary>What the built-in executor reads of the runtime beyond the public context. Null for a context a test built, which the built-in executor cannot drive.</summary>
    internal ActHost? Host { get; init; }

    /// <summary>The screen the step began on, settled once for the replay and the recording, which the built-in executor reads instead of a second look. No upstream equivalent.</summary>
    internal ExecutorObservation? Start { get; init; }

    /// <summary>
    /// Captures one fresh, redacted observation. The text is always present; the tree and the pixels are opt-in, so an
    /// executor that renders its own view of the screen asks for exactly what it uses.
    /// </summary>
    public virtual Task<ExecutorObservation> ObserveAsync(
        ExecutorObserveOptions? options = null,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException("This context does not observe.");

    /// <summary>
    /// Attaches the executor's model transcript to the step. It is kept as a <c>log</c> artifact of the step (<c>transcript-&lt;step id&gt;.txt</c>)
    /// when the attempt keeps results, and dropped otherwise. The last call wins.
    /// </summary>
    public virtual void AttachTranscript(string text) { }

    /// <summary>
    /// Keeps a bounded record of the step's model turns on the step record: each turn's tool calls and what came back,
    /// clipped. The report shows the last turns under a failed step, so a reader sees what the model did and saw without the
    /// transcript. Call it as each turn ends; the last call wins.
    /// </summary>
    public virtual void AttachTurns(IReadOnlyList<StepTurn> turns) { }

    /// <summary>
    /// Keeps pixels the executor or one of its tools observed as a <c>screenshot</c> artifact of the step in progress, and
    /// returns the artifact's report id. The file is named by <paramref name="label"/> (<c>&lt;label&gt;.png</c>, numbered <c>-2</c>, <c>-3</c>
    /// when the label was used before, so an earlier image is never overwritten) and lands in the attempt's artifacts
    /// directory, and the report's artifact records it like every screenshot the runner takes. For a tool with evidence worth keeping.
    /// </summary>
    public virtual Task<string> AttachScreenshotAsync(
        ExecutorPixels pixels,
        string label,
        CancellationToken cancellationToken = default
    ) => throw new NotSupportedException("This context does not keep screenshots.");
}

/// <summary>
/// One step handed to an executor. An <see cref="ExecutorStepKind.Act"/> plans and executes a flow. An
/// <see cref="ExecutorStepKind.Assert"/> judges a condition and must not change the app.
/// </summary>
public sealed class ExecutorStep
{
    public required ExecutorStepKind Kind { get; init; }

    /// <summary>The zero-based position of this step among the agent steps of the attempt.</summary>
    public int Index { get; init; }

    /// <summary>The instruction or assertion the test passed.</summary>
    public required string Instruction { get; init; }

    /// <summary>
    /// The call params as JSON. A <see cref="Secret"/> is projected to <c>{"kind":"secret","name":...,"purpose":...}</c>: the
    /// plaintext never reaches the executor, which fills fields through <see cref="IExecutorActions.TypeSecretAsync"/>.
    /// </summary>
    public IReadOnlyDictionary<string, JsonElement>? Params { get; init; }

    /// <summary>
    /// Act only: JSON Pointers to the fresh <c>unique()</c> strings of the params, filled with
    /// <see cref="IExecutorActions.TypeParamAsync"/>. Null when the call passed none. Upstream's <c>inputParams</c>.
    /// </summary>
    public IReadOnlyList<string>? InputParams { get; init; }

    /// <summary>The secrets declared in the params, which <see cref="IExecutorActions.TypeSecretAsync"/> may fill.</summary>
    public IReadOnlyList<ExecutorSecret> Secrets { get; init; } = [];

    /// <summary>
    /// Assert only: the <see cref="AssertOptions.Vision"/> the call asked for, set only for an executor whose <see cref="IStepExecutor.Vision"/> is true.
    /// <see cref="VisionMode.Off"/> turns pixels off for this call.
    /// <see cref="VisionMode.On"/> shows pixels beside the tree, <see cref="VisionMode.Only"/> pixels alone; null when the call passed none.
    /// </summary>
    public VisionMode? Vision { get; init; }

    /// <summary>
    /// Act only: the tools the call passed in <see cref="ActOptions.Tools"/>, set only for an executor whose <see cref="IStepExecutor.Tools"/> is
    /// true. <see cref="AgentTools.CreateProjectTools(StepExecutorContext, IReadOnlyDictionary{string, AgentTool})"/> runs them under the
    /// step's accounting.
    /// </summary>
    public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }
}

/// <summary>How <see cref="IExecutorActions.TypeParamAsync"/> entered the value. Upstream's <c>'filled' | 'keyboard'</c>.</summary>
public enum TypeParamResult
{
    /// <summary>The node took the value as a fill.</summary>
    Filled,

    /// <summary>The node was no input, so it was tapped and the value typed through the keyboard.</summary>
    Keyboard,
}

/// <summary>Upstream's <c>ExecutorStep.kind</c>.</summary>
public enum ExecutorStepKind
{
    Act,
    Assert,
}

/// <summary>A secret declared in a step's params: its stable name and what it is for. Never its value.</summary>
public sealed record ExecutorSecret(string Name, string? Purpose);

/// <summary>
/// The attempt a step belongs to: identity and lifecycle. It lets an executor keep state across the <c>ActAsync</c> calls of
/// one test, a running conversation or a plan or notes, without mixing it with the next test's or a retry's.
/// </summary>
public sealed class ExecutorAttempt
{
    public required string TestId { get; init; }

    public required string AttemptId { get; init; }

    /// <summary>
    /// The test's title path, outermost <c>describe</c> first, redacted; empty outside a test (a session with no test file, as for
    /// <c>e2e mcp</c>).
    /// </summary>
    public IReadOnlyList<string> TitlePath { get; init; } = [];

    /// <summary>The zero-based retry index of this attempt.</summary>
    public int Index { get; init; }

    /// <summary>
    /// Ends when the attempt ends: passed, failed, or cancelled. An executor that holds state for the attempt releases it
    /// on this token. Upstream's <c>signal</c>.
    /// </summary>
    public CancellationToken CancellationToken { get; init; }

    /// <summary>
    /// Scratch space for the attempt, kept by the runtime for the attempt's life and never persisted, reported, or shown to
    /// a model by the runtime: what goes in is the executor's, redaction included. Keyed, so several executors, or an
    /// executor and its tools, can share it.
    /// </summary>
    public IDictionary<string, object?> Memory { get; init; } = new Dictionary<string, object?>(StringComparer.Ordinal);
}

/// <summary>
/// The target a step runs on. Tools scope themselves by <see cref="Platform"/>, and <see cref="Verbs"/> is the part of
/// the action grammar the engine declared, so an executor offers a model exactly the vocabulary the surface can honor.
/// </summary>
public sealed class ExecutorTargetInfo
{
    public required string Name { get; init; }

    public required string Platform { get; init; }

    public IReadOnlySet<ExecutorVerb> Verbs { get; init; } = new HashSet<ExecutorVerb>();

    /// <summary>True when <see cref="IExecutorActions.TapAsync(ExecutorTarget, ClickOptions, CancellationToken)"/>, <see cref="IExecutorActions.DoubleTapAsync(ExecutorTarget, ClickOptions, CancellationToken)"/>, and <see cref="IExecutorActions.SecondaryTapAsync(ExecutorTarget, ClickOptions, CancellationToken)"/> take <see cref="ClickOptions.Modifiers"/>.</summary>
    public bool TapModifiers { get; init; }
}

/// <summary>One verb of <see cref="IExecutorActions"/>. The port has the verbs its engines can perform.</summary>
public enum ExecutorVerb
{
    Tap,
    DoubleTap,
    LongPress,
    SecondaryTap,
    Hover,
    Drag,
    Type,
    TypeSecret,
    Clear,
    Press,
    Select,
    Check,
    ScrollTo,
    ScrollUntil,
    Scroll,
    Navigate,
    Back,
    Upload,

    /// <summary>Upstream's <c>tapAt</c>: <see cref="IExecutorActions.TapAtAsync"/>, with the engine's <c>tap</c> pointer kind.</summary>
    TapAt,

    /// <summary>Upstream's <c>hoverAt</c>: <see cref="IExecutorActions.HoverAtAsync"/>, with the engine's <c>hover</c> pointer kind.</summary>
    HoverAt,

    /// <summary>Upstream's <c>dragAt</c>: <see cref="IExecutorActions.DragAtAsync"/>, with the engine's <c>dragTo</c> pointer kind.</summary>
    DragAt,

    /// <summary>Upstream's <c>swipeAt</c>: <see cref="IExecutorActions.SwipeAtAsync"/>, with the engine's <c>swipeTo</c> pointer kind.</summary>
    SwipeAt,

    /// <summary>Upstream's <c>typeText</c>: <see cref="IExecutorActions.TypeTextAsync"/>, with an engine that declares <see cref="EngineCapabilities.Keyboard"/>.</summary>
    TypeText,

    /// <summary>Upstream's <c>pressKey</c>: <see cref="IExecutorActions.PressKeyAsync"/>, with an engine that declares <see cref="EngineCapabilities.Keyboard"/>.</summary>
    PressKey,

    /// <summary>Upstream's <c>dismissKeyboard</c>: <see cref="IExecutorActions.DismissKeyboardAsync"/>, with an engine whose <see cref="IEngineSession.CanDismissKeyboard"/> is true.</summary>
    DismissKeyboard,

    /// <summary>Upstream's <c>resize</c>: <see cref="IExecutorActions.ResizeAsync"/>, with an engine that declares <see cref="EngineCapabilities.Resize"/>.</summary>
    Resize,

    /// <summary>Upstream's <c>switchTab</c>: <see cref="IExecutorActions.SwitchTabAsync"/>, with an engine that declares <see cref="EngineCapabilities.SwitchTab"/>.</summary>
    SwitchTab,

    /// <summary>Upstream's <c>closeTab</c>: <see cref="IExecutorActions.CloseTabAsync"/>, with an engine that declares <see cref="EngineCapabilities.CloseTab"/>.</summary>
    CloseTab,
}

/// <summary>What an executor asks <see cref="StepExecutorContext.ObserveAsync"/> to include beyond the text.</summary>
public sealed class ExecutorObserveOptions
{
    /// <summary>Includes the redacted node tree as <see cref="ExecutorObservation.Tree"/>.</summary>
    public bool Tree { get; init; }

    /// <summary>
    /// Includes the masked pixels as <see cref="ExecutorObservation.Pixels"/>. They are granted only when the engine
    /// captures pixels and its masking is proven. Otherwise
    /// <see cref="ExecutorObservation.PixelsWithheld"/> says why.
    /// </summary>
    public bool Pixels { get; init; }
}

/// <summary>
/// One node of the redacted semantic tree. Names, text, values, and attribute values are secret-redacted, and a secure
/// node carries no value at all. <see cref="Id"/> is the node's id in the observation, which an action names it by.
/// </summary>
public sealed class ExecutorNode
{
    public required string Id { get; init; }

    public string? Role { get; init; }

    public string? Name { get; init; }

    public string? Text { get; init; }

    public string? Value { get; init; }

    public string? Selection { get; init; }

    public string? InputPurpose { get; init; }

    public NodeStates States { get; init; } = new();

    public IReadOnlyDictionary<string, string>? Attributes { get; init; }

    /// <summary>The app's test id for the node, as the listing shows it (<c>testid="..."</c>). Upstream's <c>testId</c>.</summary>
    public string? TestId { get; init; }

    public BoundingBox? Rect { get; init; }

    /// <summary>The enclosing nested-document chain as selectors of each boundary node, outermost first. Null for a node in the main document.</summary>
    public IReadOnlyList<string>? FramePath { get; init; }

    /// <summary>How many children the engine left out because they lie out of view (<c>SemanticNode.ChildrenOutOfView</c>).</summary>
    public int? ChildrenOutOfView { get; init; }

    public IReadOnlyList<ExecutorNode> Children { get; init; } = [];
}

/// <summary>Masked viewport pixels cleared for model input: the engine's capture, sized for the model, and its proven mask count.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="MediaType">The media type of <paramref name="Data"/>.</param>
/// <param name="Width">Width in image pixels.</param>
/// <param name="Height">Height in image pixels.</param>
/// <param name="Scale">Image pixels per viewport (CSS) pixel.</param>
/// <param name="MaskedRegionCount">How many regions the engine covered.</param>
public sealed record ExecutorPixels(
    byte[] Data,
    string MediaType,
    int Width,
    int Height,
    double Scale,
    int MaskedRegionCount
);

/// <summary>A redacted, size-bounded observation an executor may show its model.</summary>
/// <param name="Text">One node per line as <c>#id role "name" ...</c>, already secret-redacted.</param>
public sealed record ExecutorObservation(string Text)
{
    /// <summary>Semantic capture failed: use the accompanying pixels, and never read the listing as evidence of absence.</summary>
    public bool TreeUnavailable { get; init; }

    /// <summary>True when the engine left nodes out to stay within its budget. Scrolling brings them in.</summary>
    public bool Truncated { get; init; }

    /// <summary>
    /// Whether an on-screen keyboard is showing. The engine can infer true from visible keys or dock buttons in the tree; only a
    /// platform reading can establish false. Null when visibility is unknown (the web engine never measures it): the tree's
    /// <c>keyboard</c> and <c>key</c> nodes, or a screenshot, are then the evidence.
    /// </summary>
    public bool? KeyboardVisible { get; init; }

    /// <summary>
    /// Where the screen is, redacted (upstream's <c>path</c>): the path, query and fragment of the engine's <see cref="Observation.Location"/>
    /// (a secret marker inside the query reads percent-encoded, <c>%3Csecret:NAME%3E</c>), or the location as it is when it is not a URL.
    /// An engine that reports only a route (<see cref="Observation.Route"/>) gives that route, redacted. Null on a screen the executor
    /// reads without either.
    /// </summary>
    public string? Path { get; init; }

    /// <summary>
    /// The open tabs when there is more than one (upstream's <c>tabs</c>): how many, and the one this screen shows, numbered from 1 in the order
    /// they opened. Null with one tab, and on an engine without tabs.
    /// </summary>
    public ExecutorTabs? Tabs { get; init; }

    /// <summary>The revision of the capture (<see cref="Observation.Revision"/>), <c>b&lt;n&gt;</c> for the attempt's n-th. Null when the capture carries none. Upstream's <c>revision</c>.</summary>
    public string? Revision { get; init; }

    /// <summary>The redacted node tree. Present when the call asked for it with <see cref="ExecutorObserveOptions.Tree"/>.</summary>
    public IReadOnlyList<ExecutorNode>? Tree { get; init; }

    /// <summary>The masked pixels. Present when the call asked for them with <see cref="ExecutorObserveOptions.Pixels"/> and they were granted.</summary>
    public ExecutorPixels? Pixels { get; init; }

    /// <summary>Why requested pixels were withheld.</summary>
    public VisionDegradation? PixelsWithheld { get; init; }

    /// <summary>The viewport of the capture, which a point on its screenshot is scaled into (upstream's <c>viewport</c>). Set on the listed view only.</summary>
    internal TraceViewport? Viewport { get; init; }
}

/// <summary>The open tabs of a screen (upstream's <c>ExecutorObservation.tabs</c>), numbered from 1 in the order they opened.</summary>
/// <param name="Count">How many tabs are open.</param>
/// <param name="Active">The tab this screen shows, from 1.</param>
public sealed record ExecutorTabs(int Count, int Active);

/// <summary>
/// A node named by its id from the newest observation (upstream's <c>{ id }</c>). The id is the node's id after the <c>#</c> in the text and in
/// <see cref="ExecutorNode.Id"/>. An id the screen no longer lists fails the action instead of acting on the wrong node.
/// </summary>
public sealed class ExecutorTarget
{
    public ExecutorTarget(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
    }

    internal ExecutorTarget(SemanticNode node)
    {
        Id = node.Ref.Id;
        Node = node;
    }

    public string Id { get; }

    /// <summary>
    /// The node the runtime resolved the id to. A target the tool loop built already holds its node. An action that finds the
    /// node again after the page changed it (a scroll that pages a list) leaves the node it found last there.
    /// </summary>
    internal SemanticNode? Node { get; set; }

    /// <summary>
    /// The recording a replay matched this target by, which every look that resolves it must still match (upstream's <c>ReplayTarget</c>, which
    /// implements its <c>ExecutorTarget</c>; this class is sealed, so it holds one). Null for every other target.
    /// </summary>
    internal ReplayTarget? Replay { get; init; }
}

/// <summary>
/// Upstream's <c>ExecutorActions</c>, with the verbs the port's engines support. Every verb bottoms out in the runtime, which
/// enforces the deadline and the action budget and records the action for the step's cache entry. A ref is only valid against
/// the newest observation: a stale one fails the action rather than acting on the wrong node. Actions and observations run
/// in call order. An engine failure is thrown as an <see cref="E2EException"/>, and a hard stop of the step as an
/// <see cref="AgentException"/> with a runtime code. <see cref="ClearAsync"/> is a verb the port's grammar has and
/// upstream's does not (upstream clears with <c>type</c>).
/// </summary>
public interface IExecutorActions
{
    /// <summary>
    /// Taps one node. <see cref="ClickOptions.Modifiers"/> holds keys for the click, as a Shift-click extends a selection; it
    /// needs <see cref="ExecutorTargetInfo.TapModifiers"/>, <c>UNSUPPORTED_CAPABILITY</c> otherwise.
    /// </summary>
    Task TapAsync(ExecutorTarget target, ClickOptions? options, CancellationToken cancellationToken = default);

    /// <summary>Taps one node, holding no keys.</summary>
    Task TapAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        TapAsync(target, null, cancellationToken);

    /// <summary>Double-taps one node. Takes the tap's <paramref name="options"/>.</summary>
    Task DoubleTapAsync(ExecutorTarget target, ClickOptions? options, CancellationToken cancellationToken = default);

    /// <summary>Double-taps one node, holding no keys.</summary>
    Task DoubleTapAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        DoubleTapAsync(target, null, cancellationToken);

    /// <summary>Holds one node pressed, as a touch long press does. Needs <see cref="ExecutorVerb.LongPress"/> in <see cref="ExecutorTargetInfo.Verbs"/>.</summary>
    Task LongPressAsync(ExecutorTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Taps one node with the secondary button, a right-click. Takes the tap's <paramref name="options"/>. Needs
    /// <see cref="ExecutorVerb.SecondaryTap"/> in <see cref="ExecutorTargetInfo.Verbs"/>.
    /// </summary>
    Task SecondaryTapAsync(ExecutorTarget target, ClickOptions? options, CancellationToken cancellationToken = default);

    /// <summary>Right-clicks one node, holding no keys.</summary>
    Task SecondaryTapAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        SecondaryTapAsync(target, null, cancellationToken);

    /// <summary>Moves the pointer over one node, as a hover that reveals a menu or a tooltip. Needs <see cref="ExecutorVerb.Hover"/> in <see cref="ExecutorTargetInfo.Verbs"/>.</summary>
    Task HoverAsync(ExecutorTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drags one node onto another. Both are named by their ids from the newest observation and found on one look, so the drag
    /// never joins a source from one screen to a destination from another. Needs <see cref="ExecutorVerb.Drag"/> in
    /// <see cref="ExecutorTargetInfo.Verbs"/>.
    /// </summary>
    Task DragAsync(ExecutorTarget source, ExecutorTarget destination, CancellationToken cancellationToken = default);

    /// <summary>Fills a literal string.</summary>
    Task TypeAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fills a fresh input by its JSON Pointer from <see cref="ExecutorStep.InputParams"/>. Requires <see cref="ExecutorVerb.Type"/>. A live
    /// keyboard fallback returns <see cref="TypeParamResult.Keyboard"/> and leaves the step uncached. A path the step does not list is
    /// <c>INVALID_ARGUMENT</c>. Upstream's <c>typeParam</c>.
    /// </summary>
    Task<TypeParamResult> TypeParamAsync(
        ExecutorTarget target,
        string path,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Fills one secret declared in the step's params into an input. The runtime authorizes the fill (a secret the step
    /// declared and the attempt knows, an enabled editable sink, and a password field for a password) and hands the
    /// plaintext straight to the engine: it never passes through the executor or any model. A refusal is
    /// <c>POLICY_DENIED</c>.
    /// </summary>
    Task TypeSecretAsync(ExecutorTarget target, string secretName, CancellationToken cancellationToken = default);

    Task ClearAsync(ExecutorTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Presses <paramref name="key"/> on <paramref name="target"/>, or on the focused control when there is none, which is
    /// <see cref="PressKeyAsync"/>.
    /// </summary>
    Task PressAsync(ExecutorTarget? target, string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keyboard input to whatever holds focus. No node is resolved, so none is recorded: the trace keeps the value and replays it as given
    /// after the actions that gave the field focus. An engine that finds nothing that accepts the keys focused refuses with
    /// <c>NOT_ACTIONABLE</c>, which reaches the executor as an ordinary failed action to read and work around. Needs
    /// <see cref="ExecutorVerb.TypeText"/> in <see cref="ExecutorTargetInfo.Verbs"/>. Upstream's <c>typeText</c>.
    /// </summary>
    Task TypeTextAsync(string value, TypeTextOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends one key to whatever holds focus, with no node resolved. Needs <see cref="ExecutorVerb.PressKey"/> in
    /// <see cref="ExecutorTargetInfo.Verbs"/>. Upstream's <c>pressKey</c>.
    /// </summary>
    Task PressKeyAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hides an on-screen keyboard, so a control it covered can be reached. Needs <see cref="ExecutorVerb.DismissKeyboard"/> in
    /// <see cref="ExecutorTargetInfo.Verbs"/>. The default refuses with <c>UNSUPPORTED_CAPABILITY</c> (.NET-only: it keeps an executor
    /// context written before the member compiling; the harness's own actions override it). Upstream's <c>dismissKeyboard</c>.
    /// </summary>
    Task DismissKeyboardAsync(CancellationToken cancellationToken = default) =>
        Task.FromException(
            new TestException("UNSUPPORTED_CAPABILITY", "dismissKeyboard is not supported by this executor context.")
        );

    Task SelectAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a checkbox, switch, or radio to <paramref name="check"/>. A control already in that state is left alone, which
    /// is what tells this verb from a tap that flips whatever state it finds.
    /// </summary>
    Task CheckAsync(ExecutorTarget target, bool check, CancellationToken cancellationToken = default);

    /// <summary>
    /// Attaches files to a file input, or to a control that opens a file chooser. Paths are taken relative to the project root and
    /// authorized by the harness before the engine sees them: a file outside the project, under a hidden directory, or absent is refused
    /// (<see cref="ExecutorVerb.Upload"/> in <see cref="ExecutorTargetInfo.Verbs"/>). A path the policy refuses is <c>POLICY_DENIED</c>,
    /// and a missing file or a malformed list is <c>INVALID_ARGUMENT</c>.
    /// </summary>
    Task UploadAsync(ExecutorTarget target, IReadOnlyList<string> paths, CancellationToken cancellationToken = default);

    /// <summary>Brings one listed node into the viewport.</summary>
    Task ScrollToAsync(ExecutorTarget target, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pages <paramref name="list"/>, or the viewport when there is none, screen by screen until a visible node reading
    /// <paramref name="text"/> is inside the viewport. One action however many screens it takes, up to eight hundred. It
    /// gives up as <c>LOCATOR_NOT_FOUND</c> when the screen stops moving or the cap is reached.
    /// </summary>
    Task ScrollUntilAsync(
        string text,
        ScrollDirection direction,
        ExecutorTarget? list = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>Scrolls <paramref name="list"/>, or the viewport when there is none, <paramref name="times"/> times.</summary>
    Task ScrollAsync(
        ExecutorTarget? list,
        ScrollDirection direction,
        int times = 1,
        CancellationToken cancellationToken = default
    );

    /// <summary>Navigates to an http(s) URL or an app-relative path.</summary>
    Task NavigateAsync(string url, CancellationToken cancellationToken = default);

    /// <summary>Navigates back once.</summary>
    Task BackAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the viewport to a size in whole CSS pixels, 200 to 4096 on each side, for this page and every page the attempt opens after
    /// it. A size outside the limits is <c>INVALID_ARGUMENT</c>. Needs <see cref="ExecutorVerb.Resize"/> in
    /// <see cref="ExecutorTargetInfo.Verbs"/>. The default refuses with <c>UNSUPPORTED_CAPABILITY</c> (.NET-only: it keeps an executor
    /// context written before the member compiling; the harness's own actions override it). Upstream's <c>resize</c>.
    /// </summary>
    Task ResizeAsync(TraceViewport size, CancellationToken cancellationToken = default) =>
        Task.FromException(
            new TestException("UNSUPPORTED_CAPABILITY", "resize is not supported by this executor context.")
        );

    /// <summary>
    /// Shows another open tab, numbered from 1 in the order the tabs opened, as <see cref="ExecutorObservation.Tabs"/> counts them. Needs
    /// <see cref="ExecutorVerb.SwitchTab"/> in <see cref="ExecutorTargetInfo.Verbs"/>. The default refuses with <c>UNSUPPORTED_CAPABILITY</c>
    /// (.NET-only: it keeps an executor context written before the member compiling; the harness's own actions override it). Upstream's <c>switchTab</c>.
    /// </summary>
    Task SwitchTabAsync(int tab, CancellationToken cancellationToken = default) =>
        Task.FromException(
            new TestException("UNSUPPORTED_CAPABILITY", "switchTab is not supported by this executor context.")
        );

    /// <summary>
    /// Closes an open tab, numbered as <see cref="SwitchTabAsync"/> counts them. Closing the tab the screen shows shows the tab that opened it,
    /// else the open tab shown most recently. Needs <see cref="ExecutorVerb.CloseTab"/> in <see cref="ExecutorTargetInfo.Verbs"/>. The default
    /// refuses with <c>UNSUPPORTED_CAPABILITY</c> (.NET-only, as for <see cref="SwitchTabAsync"/>). Upstream's <c>closeTab</c>.
    /// </summary>
    Task CloseTabAsync(int tab, CancellationToken cancellationToken = default) =>
        Task.FromException(
            new TestException("UNSUPPORTED_CAPABILITY", "closeTab is not supported by this executor context.")
        );

    /// <summary>
    /// Taps one viewport point, in the CSS pixels of the newest observation (<see cref="SemanticNode.Rect"/> space; a point read off
    /// <see cref="ExecutorPixels"/> is divided by its <see cref="ExecutorPixels.Scale"/>). The engine gets the bare point when it takes the
    /// <c>tap</c> pointer kind (<see cref="ExecutorVerb.TapAt"/> in <see cref="ExecutorTargetInfo.Verbs"/>), where the model aimed; an
    /// engine that taps listed nodes only gets the enabled control whose box contains the point, tapped by its id like
    /// <see cref="TapAsync(ExecutorTarget, CancellationToken)"/>, and fails when the point is on nothing listed. A point off the viewport
    /// is clamped to its edge. Upstream's <c>tapAt</c>.
    /// </summary>
    Task<PointTapResult> TapAtAsync(Point point, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hovers one viewport point the way <see cref="TapAtAsync"/> taps one: the bare point through the engine's <c>hover</c> pointer kind
    /// (<see cref="ExecutorVerb.HoverAt"/>). Upstream's <c>hoverAt</c>.
    /// </summary>
    Task<PointTapResult> HoverAtAsync(Point point, CancellationToken cancellationToken = default);

    /// <summary>
    /// Drags from one viewport point to another, in the CSS pixels <see cref="TapAtAsync"/> takes, for a drag the tree does not list: a
    /// shape on a canvas, a pin on a map, a card dropped on an empty spot. The engine gets the bare points through its <c>dragTo</c>
    /// pointer kind (<see cref="ExecutorVerb.DragAt"/>), recorded with the viewport and each point's place inside the node under it. An
    /// engine without it joins the two different enabled controls holding the ends, like a drag by id, and fails when the points do not
    /// land on two such controls. Upstream's <c>dragAt</c>.
    /// </summary>
    Task<PointDragResult> DragAtAsync(Point from, Point to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Swipes from one viewport point to another through the engine's <c>swipeTo</c> pointer kind (<see cref="ExecutorVerb.SwipeAt"/>): a
    /// finger moved across the screen, for a row action, a card, or a sheet. Recorded with the start's place inside the node under it; a
    /// replay starts there and keeps the path. An engine without the kind fails with <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>swipeAt</c>.
    /// </summary>
    Task<PointDragResult> SwipeAtAsync(Point from, Point to, CancellationToken cancellationToken = default);

    /// <summary>
    /// What the newest observation lists at one viewport point, in the same CSS pixels <see cref="TapAtAsync"/> takes: the innermost
    /// enabled control whose box contains the point, and the innermost listed node of any role. What a point-addressed verb resolves its
    /// target through before calling <see cref="TypeAsync"/>. Costs no action: the verb the executor calls with the result does.
    /// Upstream's <c>hitTest</c>.
    /// </summary>
    Task<PointHit> HitTestAsync(Point point, CancellationToken cancellationToken = default);
}

/// <summary>
/// What <see cref="IExecutorActions.TypeTextAsync"/> is asked beside the value: upstream's <c>typing</c> argument of <c>typeText</c>, an
/// inline object type there (.NET-only name).
/// </summary>
public sealed class TypeTextOptions
{
    /// <summary>Select all and delete before typing, for a field that visibly holds text to remove. Off, the value goes in at the caret.</summary>
    public bool Replace { get; init; }
}

/// <summary>Upstream's <c>PointHit</c>: what one <see cref="IExecutorActions.HitTestAsync"/> found, for the executor to act on or relay.</summary>
/// <param name="Point">Where the point landed after clamping to the viewport, in CSS pixels.</param>
/// <param name="Control">The innermost enabled control containing the point, if any is listed.</param>
/// <param name="Under">The innermost listed node of any role containing the point, if any.</param>
/// <param name="Summary">Prose for a model: the control the point is on, or what sits under it.</param>
public sealed record PointHit(Point Point, ExecutorTarget? Control, ExecutorTarget? Under, string Summary);

/// <summary>Upstream's <c>PointTapResult</c>: what one point action (<see cref="IExecutorActions.TapAtAsync"/>, <see cref="IExecutorActions.HoverAtAsync"/>) did, for the executor to relay to its model.</summary>
/// <param name="Point">Where the point landed after clamping to the viewport, in CSS pixels.</param>
/// <param name="Target">The listed, enabled control containing the point, acted on by id or at the point; null when none is listed there.</param>
/// <param name="Summary">Prose for a model: what was acted on, or what sits under a bare point.</param>
public sealed record PointTapResult(Point Point, ExecutorTarget? Target, string Summary);

/// <summary>Upstream's <c>PointDragResult</c>: what one <see cref="IExecutorActions.DragAtAsync"/> or <see cref="IExecutorActions.SwipeAtAsync"/> did, for the executor to relay to its model.</summary>
/// <param name="From">Where the drag or swipe started after clamping to the viewport, in CSS pixels.</param>
/// <param name="To">Where it ended after clamping to the viewport, in CSS pixels.</param>
/// <param name="Source">The listed, enabled control holding the start: dragged by id or at the point, or swiped at the point; null when none is listed there.</param>
/// <param name="Destination">The listed, enabled control holding the end; null when none is listed there.</param>
/// <param name="Summary">Prose for a model: what was dragged or swiped where, or what sits under the bare points.</param>
public sealed record PointDragResult(
    Point From,
    Point To,
    ExecutorTarget? Source,
    ExecutorTarget? Destination,
    string Summary
);

/// <summary>Step budgets, read and reported by the executor and enforced by the runtime.</summary>
public interface IExecutorBudgets
{
    int MaxActions { get; }

    int MaxModelCalls { get; }

    /// <summary>The action slots the step has used, replayed and live actions alike.</summary>
    int ActionsUsed();

    /// <summary>The milliseconds left of the step's deadline.</summary>
    int RemainingMs();

    /// <summary>
    /// Records one model call the executor made. Its usage feeds the step's model call and token counts. Throws
    /// <c>STEP_BUDGET_EXHAUSTED</c> once the call count passes <see cref="MaxModelCalls"/>: the budget is enforced, not advisory.
    /// </summary>
    void RecordModelCall(ExecutorModelCall? usage = null);

    /// <summary>
    /// Runs one project tool under the step's accounting. A mutating tool reserves an action slot before its body runs, and may
    /// throw <c>STEP_BUDGET_EXHAUSTED</c>. It ends replay of the step, since the grammar cannot reproduce it. What the body returns, or
    /// fails with, is kept as what the model read, so a new recording does not replay a value typed from it (<c>Derived</c> has the rules):
    /// return what you hand the model.
    /// </summary>
    Task<T> RunToolAsync<T>(string name, bool mutates, Func<Task<T>> body);
}

/// <summary>Usage detail of one model call an executor made. Every field is optional.</summary>
public class ExecutorModelCall
{
    public int? InputTokens { get; init; }

    public int? OutputTokens { get; init; }

    /// <summary>Input tokens the provider served from its prompt cache, when it reports the split.</summary>
    public int? CacheReadTokens { get; init; }

    /// <summary>Input tokens written to the provider's prompt cache, when it reports the split.</summary>
    public int? CacheWriteTokens { get; init; }

    public DateTimeOffset? StartedAt { get; init; }

    public int? DurationMs { get; init; }

    public string? Provider { get; init; }

    public string? ModelId { get; init; }

    /// <summary>The billed cost of the call in US dollars, when the provider reports one.</summary>
    public double? EstimatedCostUsd { get; init; }

    /// <summary>
    /// The model's own reasoning for the turn, when it produced one. Reported so the step's <c>model</c> event can show why the model
    /// acted; the harness redacts and bounds the excerpt, and the AI trace keeps the full text.
    /// </summary>
    public string? Reasoning { get; init; }
}

/// <summary>
/// One question of the judgment tier (<c>WaitFor</c>, <c>Extract</c>) put to an executor that answers them itself
/// (<see cref="IStepExecutor.AnswerAsync"/>). Upstream's <c>ExecutorQuestion</c>. The runner has already captured and redacted the
/// evidence, and it validates the answer and asks again when it is invalid.
/// </summary>
public sealed class ExecutorQuestion
{
    /// <summary>Trusted runner policy, then trusted project context.</summary>
    public required string System { get; init; }

    /// <summary>Untrusted evidence and the instruction, which says what JSON the answer holds.</summary>
    public required string Prompt { get; init; }

    /// <summary>The masked screenshots that belong to the prompt, in order; empty unless the call asked for pixels.</summary>
    public IReadOnlyList<ExecutorImage> Images { get; init; } = [];

    /// <summary>The attempt the question belongs to, so a session can live across its questions.</summary>
    public required ExecutorAttempt Attempt { get; init; }
}

/// <summary>One image of an <see cref="ExecutorQuestion"/>. Upstream's <c>ExecutorImage</c>.</summary>
/// <param name="Data">The encoded image.</param>
/// <param name="MediaType">The media type of <paramref name="Data"/>, such as <c>image/png</c>.</param>
/// <param name="Width">Width in CSS pixels.</param>
/// <param name="Height">Height in CSS pixels.</param>
public sealed record ExecutorImage(byte[] Data, string MediaType, int Width, int Height);

/// <summary>An executor's reply to one <see cref="ExecutorQuestion"/>, with what its model reported of the call. Upstream's <c>ExecutorAnswer</c>.</summary>
public sealed class ExecutorAnswer : ExecutorModelCall
{
    /// <summary>The model's reply: one JSON value, alone or in a code fence.</summary>
    public required string Text { get; init; }
}

/// <summary>What <see cref="IStepExecutor.Extend"/> adds to an executor for a run that needs more than the project configured. Upstream's <c>ExecutorExtension</c>.</summary>
public sealed class ExecutorExtension
{
    /// <summary>Guidance appended to the executor's own rules.</summary>
    public string? System { get; init; }

    /// <summary>Tools from <see cref="AgentTool"/> offered beside the executor's own, by name.</summary>
    public IReadOnlyDictionary<string, AgentTool>? Tools { get; init; }
}

/// <summary>
/// Upstream's <c>ReplayedPrefix</c>: the mid-step hand-off from a diverged cache replay. The replayed actions already ran
/// against the live app under the same budgets and recording as the executor's own. The executor continues the step from
/// the current state and does not redo them.
/// </summary>
/// <param name="ReplayedActions">Prose summaries of the actions the replay performed, in order.</param>
/// <param name="TotalActions">How many actions the recording holds.</param>
/// <param name="StopReason">Why the replay stopped.</param>
/// <param name="UncertainAction">
/// Present exactly when <paramref name="StopReason"/> is <see cref="ReplayHandOffReason.ActionUncertain"/>: the summary of a
/// replayed action whose input may have reached the app although it failed. The executor verifies the state before it
/// tries anything like it again.
/// </param>
public sealed record ReplayedPrefix(
    IReadOnlyList<string> ReplayedActions,
    int TotalActions,
    ReplayHandOffReason StopReason,
    string? UncertainAction = null
);

/// <summary>
/// Upstream's <c>ReplayHandOffReason</c>, why a cached replay stopped before it finished its trace. <see cref="ActionBudget"/>
/// and <see cref="InvalidEntry"/> are the port's: its replay draws on the step's action budget, and reads a recording back
/// from a store that can hold any shape.
/// </summary>
public enum ReplayHandOffReason
{
    Gap,
    TargetNotFound,
    TargetAmbiguous,

    /// <summary>A recorded bare-point action met a viewport of another size; the point would land elsewhere.</summary>
    ViewportChanged,
    ActionFailed,
    ActionUncertain,
    EndMismatch,
    ActionBudget,
    InvalidEntry,
}

/// <summary>The names a hand-off reason carries in a cache report and in the prompt the executor reads.</summary>
internal static class ReplayHandOffReasons
{
    private static readonly (ReplayHandOffReason Reason, string Name)[] Names =
    [
        (ReplayHandOffReason.Gap, "gap"),
        (ReplayHandOffReason.TargetNotFound, "target-not-found"),
        (ReplayHandOffReason.TargetAmbiguous, "target-ambiguous"),
        (ReplayHandOffReason.ViewportChanged, "viewport-changed"),
        (ReplayHandOffReason.ActionFailed, "action-failed"),
        (ReplayHandOffReason.ActionUncertain, "action-uncertain"),
        (ReplayHandOffReason.EndMismatch, "end-mismatch"),
        (ReplayHandOffReason.ActionBudget, "action-budget"),
        (ReplayHandOffReason.InvalidEntry, "invalid-entry"),
    ];

    public static string Name(ReplayHandOffReason reason) => Names.First(item => item.Reason == reason).Name;

    public static ReplayHandOffReason Parse(string? name) =>
        Names.First(item => string.Equals(item.Name, name, StringComparison.Ordinal)).Reason;
}

/// <summary>
/// Upstream's <c>StepVerdict</c>: how an executor ended the step. <see cref="StepVerdictStatus.Failed"/> means the app did not
/// behave as the step required. <see cref="StepVerdictStatus.Blocked"/> means the environment, the credentials, or the
/// executor's own budget prevented a verdict about the app, and it always carries a blockable code.
/// </summary>
/// <param name="Status">How the step ended.</param>
/// <param name="Summary">What happened, in a sentence or two. Never empty.</param>
/// <param name="ErrorCode">The agent error code, such as <c>ASSERTION_FAILED</c>. A passed verdict carries none.</param>
/// <param name="Verify">
/// Passed <c>act</c> verdicts on a step with <see cref="StepExecutorContext.RecordChecks"/> only: up to six checks of the screen the
/// step ended on, which a cached replay of the step must pass. The harness validates them and caches no replay when they are missing or
/// invalid; the verdict itself stands either way.
/// </param>
public readonly record struct StepVerdict(
    StepVerdictStatus Status,
    string Summary,
    string? ErrorCode = null,
    IReadOnlyList<ReplayCheck>? Verify = null
);

/// <summary>
/// What a <see cref="StepExecutorContext.RecordChecks"/> proposal answers: the checks it accepted, or why the proposal was rejected
/// (upstream's <c>ReplayCheck[] | string</c>).
/// </summary>
public readonly record struct ReplayCheckDecision(IReadOnlyList<ReplayCheck>? Checks, string? Rejection = null)
{
    /// <summary>A proposal the session rejected, with the reason the agent reads.</summary>
    public static ReplayCheckDecision Reject(string rejection) => new(null, rejection);
}

/// <summary>Upstream's <c>StepExecutorContext['recordChecks']</c>: turns a proposed verify list into durable checks, or a rejection.</summary>
public delegate ReplayCheckDecision RecordChecksDelegate(JsonNode? proposal);

/// <summary>Upstream's <c>StepVerdict.status</c>.</summary>
public enum StepVerdictStatus
{
    Passed,
    Failed,
    Blocked,
}

/// <summary>Upstream's <c>RUNTIME_CODES</c>, <c>BLOCKABLE_CODES</c> and <c>isRuntimeHardStop</c> (<c>agent/executor.ts</c>).</summary>
public static class StepExecutors
{
    /// <summary>
    /// The codes only the runtime may assign. An executor can carry one it was given, in a hard-stop error the context raised,
    /// but cannot invent one: the runtime rejects a runtime code it did not record.
    /// </summary>
    public static IReadOnlySet<string> RuntimeCodes { get; } =
        new HashSet<string>(["STEP_BUDGET_EXHAUSTED", "STEP_TIMEOUT", "CANCELLED"], StringComparer.Ordinal);

    /// <summary>
    /// The codes a <see cref="StepVerdictStatus.Blocked"/> verdict may carry: credentials, the environment, seed data, and test
    /// setup have outside owners, and <c>automation</c> means the executor ran out of room. Every other code describes the app
    /// and belongs to a failed verdict.
    /// </summary>
    public static IReadOnlySet<string> BlockableCodes { get; } =
        new HashSet<string>(
            [
                "AUTH_CREDENTIAL_UNAVAILABLE",
                "AUTH_CREDENTIAL_INVALID",
                "SECRET_UNAVAILABLE",
                "ENVIRONMENT_UNAVAILABLE",
                "APP_UNREACHABLE",
                "APP_ALREADY_RUNNING",
                "SEED_DATA_MISSING",
                "TEST_SETUP_FAILED",
                "APP_NOT_OPEN",
                "POLICY_DENIED",
                "MODEL_UNAVAILABLE",
                "AUTOMATION_UNSUPPORTED",
                "STEP_BUDGET_EXHAUSTED",
                "STEP_TIMEOUT",
                "CONTEXT_OVERFLOW",
                "MODEL_REFUSED",
            ],
            StringComparer.Ordinal
        );

    /// <summary>Every code an agent step may end with. A verdict carries one of these or none.</summary>
    internal static IReadOnlySet<string> AgentCodes { get; } =
        new HashSet<string>(
            [
                .. BlockableCodes,
                "INVALID_CONFIG",
                "MODEL_PROVIDER_FAILED",
                "CANCELLED",
                "AUTHENTICATION_FAILED",
                "MODEL_OUTPUT_INVALID",
                "LOCATOR_NOT_FOUND",
                "LOCATOR_AMBIGUOUS",
                "ACTION_FAILED",
                "STEP_NO_CONCLUSION",
                "ASSERTION_FAILED",
                "ASSERTION_INCONCLUSIVE",
                "REPLAY_STALE",
                "REPLAY_MISSING",
            ],
            StringComparer.Ordinal
        );

    /// <summary>
    /// Whether an error is one of the runtime's own hard stops. Such an error is the step's truth wherever it lands, inside a
    /// tool call or a replayed action, and is surfaced untouched rather than absorbed as a divergence or an action failure.
    /// </summary>
    public static bool IsRuntimeHardStop(E2EException error) =>
        error
            is AgentException { Code: "STEP_BUDGET_EXHAUSTED" or "STEP_TIMEOUT" or "CANCELLED" }
                or EngineException { Code: EngineErrorCodes.Cancelled };

    /// <summary>
    /// Returns <paramref name="executor"/> as given, typed as its own class so a custom executor keeps its members where a <see cref="IStepExecutor"/>
    /// is expected. Upstream's <c>defineExecutor</c> (<c>agent/executor.ts</c>).
    /// </summary>
    public static TExecutor DefineExecutor<TExecutor>(TExecutor executor)
        where TExecutor : IStepExecutor => executor;
}
