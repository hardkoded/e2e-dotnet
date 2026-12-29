// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;
using static E2E.Agent;

namespace E2E;

/// <summary>
/// Upstream's <c>StepOutcome</c>: how a step settled, as the write-side decision sees it. <see cref="NoVerdict"/> is a step
/// that ended without anything judging the app: it was cancelled, or no model answered. Neither says the recorded flow is
/// wrong, so neither implicates its entry.
/// </summary>
internal enum StepOutcome
{
    Passed,
    Failed,
    NoVerdict,
}

/// <summary>
/// Upstream's <c>StepCacheHost</c> (<c>agent/step-cache.ts</c>): the replay host plus what the session reads off the step's
/// screens. <see cref="FirstActedOn"/> has no upstream counterpart.
/// </summary>
internal interface IStepCacheHost : IReplayHost
{
    /// <summary>The screen the step's first committed action was resolved against, if it took one.</summary>
    PreparedObservation? FirstActedOn { get; }

    /// <summary>Upstream's <c>latest</c>: the newest screen the step looked at, if any.</summary>
    PreparedObservation? Latest => null;
}

/// <summary>Upstream's <c>ClaimedKey</c>: the key a step claimed and the step it names, before redaction; the session records it as provenance.</summary>
internal sealed record ClaimedKey(string Key, CacheEntry Step);

/// <summary>
/// Upstream's <c>StepCacheOptions</c>, with the cache context (<c>AgentCacheContext</c>) it holds folded in: the store, the
/// mode, and the claimed key. The port has no redaction functions or executor to pass: its
/// act redacts through the host, and records the agent's configured model, not the executor.
/// </summary>
internal sealed class StepCacheOptions
{
    public required IStepCache Cache { get; init; }

    /// <summary>False in read-only mode: the step replays but does not write or delete recordings.</summary>
    public bool Write { get; init; }

    /// <summary>Upstream's <c>cache.strict</c>.</summary>
    public bool Strict { get; init; }

    /// <summary>Upstream's <c>strict.advice</c>: how to re-record a recording strict mode failed on. Empty when <see cref="Strict"/> is off.</summary>
    public string StrictAdvice { get; init; } = "";

    /// <summary>Upstream's <c>strict.recordAdvice</c>: how to record a step strict mode failed on because it has no recording. Empty when <see cref="Strict"/> is off.</summary>
    public string RecordAdvice { get; init; } = "";

    /// <summary>Whether this attempt may replay: a first attempt, or any attempt under strict mode.</summary>
    public bool ReplayEligible { get; init; }

    public required ClaimedKey Claim { get; init; }

    /// <summary>The recorder marks the step complete after the recording is staged. Null when no step is running.</summary>
    public TraceStep? Step { get; init; }

    public required string Instruction { get; init; }

    public IReadOnlyDictionary<string, object?>? Params { get; init; }

    /// <summary>Upstream's <c>templates</c>, <c>instruction</c> and <c>params</c> as the cache binds them: the fresh inputs, redacted.</summary>
    public required StepInputs Inputs { get; init; }

    /// <summary>The step's recorder, which the step's budget also holds.</summary>
    public required TraceRecorder Recorder { get; init; }

    /// <summary>Marks the span in which the recording's actions run (upstream's <c>accounting.replaying</c>). Null outside an act.</summary>
    public Action<bool>? Replaying { get; init; }

    /// <summary>
    /// The origin the app is served on. .NET-only: upstream maps a screen to its path in the host's <c>observe</c>
    /// (<c>screenOf</c>, <c>agent/act.ts</c>); the port's host returns the observation, so the session maps it.
    /// </summary>
    public string? AppOrigin { get; init; }

    /// <summary>Upstream's <c>assertionTimeout</c>: how long a replay waits for its checks to hold.</summary>
    public TimeSpan AssertionTimeout { get; init; } = E2EDefaults.AssertionTimeout;

    /// <summary>Upstream's <c>cache.settledAlerts</c>: the alerts the previous passing step left on screen.</summary>
    internal Func<IReadOnlyList<SemanticNode>?>? GetSettledAlerts { get; init; }

    /// <summary>Stores the alerts a passing replay's checks settle (upstream's <c>cache.settledAlerts =</c>).</summary>
    internal Action<IReadOnlyList<SemanticNode>?>? SetSettledAlerts { get; init; }
}

/// <summary>
/// Upstream's <c>StepTraceSession</c> (<c>agent/step-cache.ts</c>): one step's trace-cache session, the replay attempt, live
/// recording, and the stage-or-evict decision once the step has settled. The dispatch owns budgets, the grammar, and the
/// verdict; this class owns nothing but the cache. The recording is staged as a <see cref="PendingAct"/>, which the
/// attempt settles at its end (upstream's <c>settleStagedTraces</c>, here <c>E2ESession.Flush</c>).
/// </summary>
internal sealed class StepTraceSession
{
    private readonly IStepCacheHost _host;
    private readonly StepCacheOptions _options;
    private readonly TraceRecorder _recorder;
    private CacheInfo? _info;

    // The start screen gave no tree to replay against: the miss reads truncated, but the recording is whole.
    private bool _unreadableScreen;
    private string? _recordedBy;
    private ReplayedPrefix? _prefix;
    private PreparedObservation? _start;
    private string? _startPath;
    private PreparedObservation? _beforeAction;
    private PreparedObservation? _actedFrom;
    private PreparedObservation? _settledScreen;
    private PreparedObservation? _shownToHook;
    private List<PreparedObservation> _seenInAction = [];
    private List<PreparedObservation> _seenInLastAction = [];
    private readonly List<PreparedObservation> _earlierScreens = [];
    private readonly Dictionary<string, RowTap> _rowTaps = new(StringComparer.Ordinal);
    private CacheEntry? _stored;
    private bool _replayedWhole;
    private bool _actionsCompleted;
    private bool _unconfirmedAction;
    private bool _calledStopTool;
    private bool _consumedReplay;
    private bool _readEntryHit;
    private bool _edited;
    private bool _locked;
    private bool _navigated;
    private bool _correctingVerdict;
    private Action<PreparedObservation, RecordedTarget?>? _guardReplay;
    private Action<PreparedObservation>? _guardInAction;
    private int? _replayedCount;

    // Upstream's toolStop: set when the replay stopped at a read-only tool that returned other output, threw, or could not replay.
    private ToolStop? _toolStop;

    /// <summary>Upstream's <c>verifyOnly</c>: a replay's checks did not confirm the outcome, so the executor only judges the current screen.</summary>
    public bool VerifyOnly =>
        _correctingVerdict
        || ((_edited || _consumedReplay) && string.Equals(_info?.Reason, "end-mismatch", StringComparison.Ordinal));

    public StepTraceSession(IStepCacheHost host, StepCacheOptions options)
    {
        _host = host;
        _options = options;
        _recorder = options.Recorder;
        Pending = new PendingAct
        {
            Key = options.Claim.Key,
            // Upstream's StepTraceSession claims the whole step and records its provenance itself (recordedProvenance).
            Step = TraceRecorder.RecordedProvenance(options.Claim.Step, host.Redact.Redact),
            Completion = options.Step,
            Redact = text => _host.Redact.Redact(text),
        };
    }

    /// <summary>The act as the attempt settles it: upstream's staged entry.</summary>
    public PendingAct Pending { get; }

    /// <summary>The screen the step began on, if it could be read. The executor's first look can read it.</summary>
    public PreparedObservation? Start => _start;

    /// <summary>How the cache participated, for the step's report detail (upstream's <c>cacheInfo</c>).</summary>
    public CacheInfo? CacheInfo
    {
        get
        {
            if (_info is null)
            {
                return null;
            }

            var edited = _edited && _info.Mode != "self-finalized";
            var notes = new List<string>();
            if (edited)
            {
                notes.Add("Edited recording preserved.");
                if (string.IsNullOrEmpty(_info.Detail))
                {
                    notes.Add("Review the YAML checks.");
                }
            }

            if (_locked)
            {
                notes.Add(FileStepCache.LockNotice(Pending.Key));
            }

            if (!_host.TraceEligible)
            {
                notes.Add("Replay needs a complete accessibility tree. The engine truncated it or returned no tree.");
            }

            var notices = string.Join(' ', notes);
            if (notices.EndsWith('.'))
            {
                notices = notices[..^1];
            }

            var reason =
                !string.IsNullOrEmpty(_info.Detail) && notices.Length > 0
                    ? AsSentence(TextRules.Bound(_info.Detail, Math.Max(1, MaxCacheDetailChars - notices.Length - 2)))
                    : _info.Detail;
            var detail = string.Join(' ', new[] { reason, notices }.Where(part => !string.IsNullOrEmpty(part)));
            var info = detail.Length > 0 ? _info.WithDetail(Reportable(detail)) : _info;
            return _recordedBy is null ? info : info.WithRecordedBy(_recordedBy);
        }
    }

    /// <summary>The mid-step hand-off, when a replay diverged after real progress.</summary>
    public ReplayedPrefix? ReplayedPrefix => _prefix;

    /// <summary>Upstream's <c>failedStepOutcome</c>: the outcome of a step that threw <paramref name="cause"/>.</summary>
    public static StepOutcome FailedStepOutcome(Exception? cause) =>
        cause
            is AgentException { Code: "CANCELLED" or "MODEL_UNAVAILABLE" or "MODEL_PROVIDER_FAILED" or "REPLAY_STALE" }
                or AgentException { FromActionHook: true }
            ? StepOutcome.NoVerdict
            : StepOutcome.Failed;

    private const string StrictHandsOffNothing = "cache.strict hands no step to the agent";

    /// <summary>
    /// Upstream's <c>UNCOVERED</c>: why <c>cache.strict</c> ends a step with <c>REPLAY_MISSING</c> rather than <c>REPLAY_STALE</c>, and what to do
    /// about it: nothing changed under these recordings, the cache never covered the step. A <c>gap</c> or <c>truncated</c> recording is as
    /// the step made it, so recording it again changes nothing.
    /// </summary>
    private static readonly Dictionary<string, (string What, string? Fix)> Uncovered = new(StringComparer.Ordinal)
    {
        ["no-entry"] = ("this step has no recording", null),
        ["gap"] = (
            "the recording of this step reaches an action that never replays (gap)",
            "pass the value it types in the instruction or params, or drive that part with screen calls"
        ),
        ["truncated"] = (
            "the recording of this step is incomplete and never replays (truncated)",
            "split the step into smaller goals, or pass secrets as Secret handles"
        ),
    };

    /// <summary>
    /// Upstream's <c>TOOL_STOPS</c>: why <c>cache.strict</c> ends a step at a read-only project tool the replay ran again, and what to do about
    /// it: the recording is as the step made it, and the tool, not the value the step typed, is what changed.
    /// </summary>
    private static readonly Dictionary<ToolStopKind, (Func<string, string> What, string Fix)> ToolStops = new()
    {
        [ToolStopKind.Changed] = (
            tool =>
                "the read-only tool "
                + tool
                + " returned other data than it recorded, so the replay never runs past it (gap)",
            "make the tool return the same data on every run, or leave this test out of the strict run"
        ),
        [ToolStopKind.Threw] = (
            tool => "the read-only tool " + tool + " threw when the replay ran it again (gap)",
            "make the tool work on the recorded input, or leave this test out of the strict run"
        ),
        [ToolStopKind.Uncacheable] = (
            tool =>
                "the read-only tool "
                + tool
                + " no longer replays: what it returns holds a secret or cannot be cached (gap)",
            "make the tool return JSON that holds no secret, or leave this test out of the strict run"
        ),
    };

    private const string ReplayNoticeStart = "replayed ";
    private const string StepPassedSummary = "step passed";
    private const string RecordedVerdictSeparator = "; recorded verdict: ";
    private const int MaxCacheDetailChars = 600;

    /// <summary>
    /// Upstream's <c>recordedVerdictOf</c>: the recorded verdict alone, for the ledger later steps read. How the step was served is
    /// the report's business, not context a model should reason about. A summary that is not a replay notice is returned as it is.
    /// </summary>
    public static string RecordedVerdictOf(string summary)
    {
        if (!summary.StartsWith(ReplayNoticeStart, StringComparison.Ordinal))
        {
            return summary;
        }

        var at = summary.IndexOf(RecordedVerdictSeparator, StringComparison.Ordinal);
        return at == -1 ? summary : summary[(at + RecordedVerdictSeparator.Length)..];
    }

    /// <summary>Upstream's <c>replaySummary</c>: the verdict summary of a step the cache replayed whole, the notice, then the recorded verdict.</summary>
    private static string ReplaySummary(int executed, string? recorded) =>
        ReplayNoticeStart
        + executed.ToString(CultureInfo.InvariantCulture)
        + " recorded action(s) zero-turn from the trace cache"
        + RecordedVerdictSeparator
        + (recorded ?? StepPassedSummary);

    // Upstream's reusableSummary: a step that takes a unique() value keeps no agent summary, which names the recording run's value.
    private string ReusableSummary(string? summary) =>
        (_options.Inputs.Templates.Count == 0 ? summary : null) ?? StepPassedSummary;

    private bool PreservesRecording =>
        _edited
        || (
            _consumedReplay
            && string.Equals(_info?.Reason, "end-mismatch", StringComparison.Ordinal)
            && !_actionsCompleted
        );

    /// <summary>Whether this step records its trace (upstream's <c>session.recording</c>).</summary>
    public bool Recording => _options.Write && _host.TraceEligible && !PreservesRecording;

    /// <summary>Marks that the engine could not confirm an action, so the recording may be incomplete.</summary>
    public void MarkUnconfirmedAction() => _unconfirmedAction = true;

    /// <summary>Upstream's <c>beforeDispatch</c>: remembers the screen the action is dispatched from, and guards the replay.</summary>
    public void BeforeDispatch()
    {
        _seenInAction = [];
        var screen = LatestScreen();
        if (screen is null || ReferenceEquals(screen.Nodes, _beforeAction?.Nodes))
        {
            return;
        }

        try
        {
            _guardReplay?.Invoke(screen, null);
        }
        catch (ReplayGuardError guard)
        {
            guard.MidAction = true;
            throw;
        }

        _beforeAction = screen;
    }

    /// <summary>Upstream's <c>observedInAction</c>: records a look taken while an action pages or scrolls the screen.</summary>
    public void ObservedInAction()
    {
        var screen = LatestScreen();
        if (screen is null)
        {
            return;
        }

        try
        {
            _guardInAction?.Invoke(screen);
        }
        catch (ReplayGuardError guard)
        {
            guard.MidAction = true;
            throw;
        }

        _seenInAction.Add(screen);
    }

    /// <summary>Upstream's <c>observedAfterAction</c>: keeps the screen the action left, for the replay guard to inspect before its next look.</summary>
    public void ObservedAfterAction()
    {
        if (_guardReplay is not null)
        {
            _shownToHook = LatestScreen();
        }
    }

    private PreparedObservation? LatestScreen() =>
        _host.Latest is { Kind: PreparedKind.Semantic } screen ? screen : null;

    private PreparedObservation? TakeShownToHook()
    {
        var screen = _shownToHook;
        _shownToHook = null;
        return screen;
    }

    private IReadOnlyList<string> Exempt => [.. _options.Inputs.Templates.Select(template => template.Value)];

    /// <summary>Upstream's <c>alertsOn</c>: a digest of the alerts on a screen, with the step's fresh values templated out.</summary>
    private string? AlertsOn(IReadOnlyDictionary<string, SemanticNode> nodes)
    {
        var templates = _options.Inputs.Templates;
        return Checks.AlertDigest(
            [.. nodes.Values],
            templates.Count > 0 ? text => CacheKeys.TemplateText(text, templates) : null
        );
    }

    /// <summary>
    /// Upstream's <c>record</c> of the session: remembers a tapped row (for binding its checks when the action changed it), and records the
    /// action with the screen's path and the alerts showing when it ran. Returns the recorded action.
    /// </summary>
    public RecordedAction Record(RecordedAction action, SemanticNode? node = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        var before = _beforeAction;
        if (before is not null && action.Kind == "tap" && node is { Role: "button" })
        {
            var id = node.Ref.Id;
            var treeNode = before.Nodes.GetValueOrDefault(id) ?? node;
            var row = ContainerLabel.EnclosingRow(treeNode, AgentActions.ParentsOf(before.Tree));
            if (!string.IsNullOrEmpty(row?.TestId))
            {
                _rowTaps[row.TestId] = new RowTap(row, id, ScreenPath(before));
            }
        }

        var fresh = before is not null && !ReferenceEquals(before.Nodes, _actedFrom?.Nodes);
        var screen = _recorder.RecordedCount > 0 && fresh ? before : null;
        var faded = _actedFrom is null && _start is not null ? AlertsOn(_start.Nodes) : null;
        var alertDigest = fresh ? AlertsOn(before!.Nodes) ?? faded : null;
        var path = screen is null ? null : ScreenPath(screen);
        var recorded =
            action.Kind == "scroll"
                ? ScrollRecorded(action, path, alertDigest)
                : _recorder.Record(action, path, alertDigest);

        _actedFrom = before;

        if (action.Kind == "navigate")
        {
            _navigated = true;
        }

        _earlierScreens.AddRange(_seenInLastAction);
        if (fresh && before is not null)
        {
            _earlierScreens.Add(before);
        }

        _seenInLastAction = _seenInAction;
        _seenInAction = [];
        return recorded;
    }

    private RecordedAction ScrollRecorded(RecordedAction action, string? path, string? alertDigest)
    {
        _recorder.RecordScroll(action, path, alertDigest);
        return action;
    }

    /// <summary>Upstream's <c>recordGap</c> notification: a tool called during the step, a gap or a call alike.</summary>
    public void NoteToolCall(string toolName)
    {
        if (string.Equals(toolName, _toolStop?.Tool, StringComparison.Ordinal))
        {
            _calledStopTool = true;
        }
    }

    /// <summary>
    /// Upstream's <c>recordChecks</c>: turns the model's proposed checks from observation ids into durable locators, validates them against
    /// the current screen, and answers the checks or a rejection the agent reads.
    /// </summary>
    public ReplayCheckDecision RecordChecks(JsonNode? proposal)
    {
        _correctingVerdict = true;
        if (_host.Latest is not { Kind: PreparedKind.Semantic } screen || _start is null || !_host.TraceEligible)
        {
            return ReplayCheckDecision.Reject("No complete screen is available");
        }

        if (proposal is not JsonArray items)
        {
            return ReplayCheckDecision.Reject("Invalid verify list");
        }

        var nodes = RedactAgain(screen);
        var problems = new List<string>();
        void Rejected(int index, string reason) =>
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"[{index}] {reason}"));

        var mapped = new JsonArray();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item is not JsonObject entry || !entry.ContainsKey("node"))
            {
                mapped.Add(item?.DeepClone());
                continue;
            }

            var id =
                entry["node"] is JsonValue idValue && idValue.GetValueKind() == JsonValueKind.String
                    ? idValue.GetValue<string>()
                    : null;
            var check =
                entry["check"] is JsonValue checkValue && checkValue.GetValueKind() == JsonValueKind.String
                    ? checkValue.GetValue<string>()
                    : null;
            var extra = entry.Any(pair => pair.Key is not ("node" or "check" or "expected"));
            if (id is null || extra)
            {
                Rejected(index, "needs node as an observation id, with only check and expected beside it");
                mapped.Add(null);
                continue;
            }

            if (check is "count" or "hidden")
            {
                Rejected(index, "names a node, but hidden and count need a locator: testId, role or text");
                mapped.Add(null);
                continue;
            }

            var key = id.StartsWith('#') ? id[1..] : id;
            if (!nodes.TryGetValue(key, out var node) || node.States?.Hidden == true)
            {
                Rejected(index, "names a node that is not on the current screen");
                mapped.Add(null);
                continue;
            }

            if (
                node.States?.Secure == true
                || (!string.IsNullOrEmpty(node.InputPurpose) && node.InputPurpose != "none")
            )
            {
                Rejected(index, "names a password or autofill field, which a recording cannot check");
                mapped.Add(null);
                continue;
            }

            var located = Relocate.LocateResult(node, check ?? "", screen, _host.Redact);
            if (located.Locator is not { } locator)
            {
                Rejected(index, located.Rejection!);
                mapped.Add(null);
                continue;
            }

            var json = new JsonObject();
            if (locator.TestId is not null)
            {
                json["testId"] = locator.TestId;
            }

            if (locator.Role is not null)
            {
                json["role"] = locator.Role;
            }

            if (locator.Name is not null)
            {
                json["name"] = locator.Name;
            }

            if (locator.Text is not null)
            {
                json["text"] = locator.Text;
            }

            if (locator.WithinTestId is not null)
            {
                json["withinTestId"] = locator.WithinTestId;
            }

            if (locator.WithinLabel is not null)
            {
                json["withinLabel"] = locator.WithinLabel;
            }

            json["check"] = check;
            if (entry.TryGetPropertyValue("expected", out var expected))
            {
                json["expected"] = expected?.DeepClone();
            }

            mapped.Add(json);
        }

        var checks = Checks.ReadChecks(mapped, new ReadChecksOptions(Exempt: Exempt, Invalid: problems.Add));
        if (checks is null)
        {
            // A rejected node left a null behind, so its own reason comes before the list's "must be a mapping".
            return ReplayCheckDecision.Reject("verify" + (problems.Count > 0 ? problems[0] : ""));
        }

        var verified = ResultChecks(checks, ScreenPath(screen), [.. nodes.Values]);
        if (verified.Failure is not null)
        {
            return ReplayCheckDecision.Reject(verified.Failure);
        }

        if (verified.Checks is not { } accepted || !_recorder.CanVerify(accepted))
        {
            return ReplayCheckDecision.Reject("The checks do not prove the final action");
        }

        return new ReplayCheckDecision(accepted);
    }

    /// <summary>Upstream's <c>resultChecks</c>: binds the checks to the tapped rows and the baseline, and answers the checks or why they fail.</summary>
    private CheckedOrFailed ResultChecks(
        IReadOnlyList<ReplayCheck> verify,
        string? path,
        IReadOnlyList<SemanticNode> after
    )
    {
        var before = Baseline(path);
        if (Checks.UnrelatedHeading(verify, _options.Instruction, _options.Inputs.Params, after))
        {
            return CheckedOrFailed.Fail("a heading alone does not establish this result");
        }

        var bound = Checks.BindRowChecks(verify, _rowTaps, path, after, RedactedRow);
        var checks = bound is null ? null : Checks.ReadChecks(bound, new ReadChecksOptions(Exempt: Exempt));
        if (checks is null)
        {
            return CheckedOrFailed.Fail("ambiguous-baseline");
        }

        if (_start is not null)
        {
            var opening = RedactedNodes(_start.Nodes);
            if (Checks.UnexpectedAlert(checks, opening, after))
            {
                return CheckedOrFailed.Fail("unexpected-alert");
            }

            var destination = new Destination(
                _startPath,
                path,
                checks,
                StaysOnStart(_startPath, path, _navigated) ? path : null
            );
            var alreadyShowed = new[] { _start }
                .Concat(_earlierScreens)
                .Any(screen =>
                {
                    var shown = RedactedNodes(screen.Nodes);
                    return DestinationMatches(destination, ScreenPath(screen), shown)
                        && Checks.ChecksHold(checks, shown);
                });
            if (alreadyShowed)
            {
                return CheckedOrFailed.Fail("already-showing");
            }
        }

        if (Checks.CheckFailure(checks, [.. before.Values], after, BeforeActionNodes(before)) is { } failure)
        {
            return CheckedOrFailed.Fail(failure);
        }

        return new CheckedOrFailed(checks, null);
    }

    // Redacts a row tapped earlier again, under the secrets known now: a secret registered after the tap must not reach a check's label.
    private SemanticNode RedactedRow(SemanticNode row)
    {
        var nodes = new Dictionary<string, SemanticNode>(StringComparer.Ordinal);
        void Collect(SemanticNode node)
        {
            nodes[node.Ref.Id] = node;
            foreach (var child in node.Children ?? [])
            {
                Collect(child);
            }
        }

        Collect(row);
        return AgentObservation.RedactNodesAgain(nodes, _host.Redact)[row.Ref.Id];
    }

    private IReadOnlyDictionary<string, SemanticNode> Baseline(string? path)
    {
        var start = _beforeAction is { } before && ScreenPath(before) == path ? before.Nodes : null;
        return RedactAgain(start ?? _start!.Nodes);
    }

    private IReadOnlyList<SemanticNode> BeforeActionNodes(IReadOnlyDictionary<string, SemanticNode> fallback) =>
        RedactedNodes(_beforeAction?.Nodes ?? fallback);

    /// <summary>
    /// Opens the step: reads the cache entry, captures the start screen when this step may write or has a hit to replay, then attempts a zero-turn replay of a hit. Returns
    /// the self-finalized verdict on a full replay whose checks hold; null dispatches the executor, after a miss
    /// from the top, or after a divergence mid-step with <see cref="ReplayedPrefix"/> set. Every failure to replay is a
    /// miss, never an error; only runtime hard stops propagate, and under strict mode a stale recording.
    /// </summary>
    public async Task<StepVerdict?> BeginAsync()
    {
        var read = _options.ReplayEligible ? ReadEntry() : new EntryRead(null, "retry");
        if (read.Entry is null)
        {
            // A miss that records nothing reads nothing from the start screen, so it captures none: the executor's own first
            // look is the step's only one, as with the cache off.
            if (_options.Write)
            {
                await CaptureStartAsync().ConfigureAwait(false);
            }

            _info = Missed(read.Reason ?? "retry", 0, detail: read.Detail);
            var unlisted = string.Equals(read.Reason, "no-entry", StringComparison.Ordinal) && FailIfRekeyed();
            FailIfStrict(Pending.ReadFailed || unlisted);
            return null;
        }

        _readEntryHit = true;
        _options.Replaying?.Invoke(true);
        var verdict = await ReplayEntryAsync(read.Entry).ConfigureAwait(false);
        if (verdict is null)
        {
            _options.Replaying?.Invoke(false);
            FailIfStrict();
        }

        return verdict;
    }

    // Under strict mode, ends every step the cache did not finish on its own, rather than handing it to the executor: a strict run
    // spends no model call on an act. A recording that went stale is a change to re-record in review (REPLAY_STALE); a step the cache
    // never covered is one to record or rewrite (REPLAY_MISSING). A store that could not be read says so: the recording may be
    // intact, and access is what to restore. The report keeps the cache detail. Upstream's failIfStrict.
    private void FailIfStrict(bool unavailable = false)
    {
        if (!_options.Strict)
        {
            return;
        }

        // The hand-off a partial replay decided never happens: the executor does not run the step.
        if (_info is { Mode: "agent-concluded" })
        {
            _info = _info.WithMode("missed");
        }

        if (unavailable)
        {
            throw new AgentException(
                "REPLAY_MISSING",
                _host.Redact.Redact(
                    "the cache store could not be read, and "
                        + StrictHandsOffNothing
                        + "; restore access to the store, then rerun"
                )
            );
        }

        if (_edited && _info?.Reason == "invalid-entry")
        {
            throw new AgentException(
                "REPLAY_STALE",
                _host.Redact.Redact("fix or delete the edited recording. " + (_info.Detail ?? "The YAML is invalid."))
            );
        }

        if (_unreadableScreen)
        {
            throw new AgentException(
                "REPLAY_MISSING",
                _host.Redact.Redact(
                    "the screen gave no accessibility tree to replay the recording of this step against, and "
                        + StrictHandsOffNothing
                )
            );
        }

        var reason = _info?.Reason ?? "no-entry";
        if (reason == "invalid-entry" && _info?.Detail is { } unbound)
        {
            throw new AgentException("REPLAY_STALE", _host.Redact.Redact(unbound));
        }

        if (string.Equals(reason, "gap", StringComparison.Ordinal) && _toolStop is { } stop)
        {
            var toolStop = ToolStops[stop.Kind];
            throw new AgentException(
                "REPLAY_MISSING",
                _host.Redact.Redact(
                    toolStop.What(JsonSerializer.Serialize(stop.Tool, JsonDefaults.Options))
                        + ", and "
                        + StrictHandsOffNothing
                        + "; "
                        + toolStop.Fix
                )
            );
        }

        if (Uncovered.TryGetValue(reason, out var uncovered))
        {
            var hint =
                reason == "no-entry"
                    ? ". If a read-write run saved nothing, check its cache detail for an incomplete accessibility tree or missing checks"
                    : "";
            throw new AgentException(
                "REPLAY_MISSING",
                _host.Redact.Redact(
                    uncovered.What
                        + ", and "
                        + StrictHandsOffNothing
                        + "; "
                        + (uncovered.Fix ?? _options.RecordAdvice)
                        + hint
                )
            );
        }

        throw new AgentException(
            "REPLAY_STALE",
            _host.Redact.Redact(
                "the recording of this step no longer replays ("
                    + reason
                    + "), and "
                    + StrictHandsOffNothing
                    + "; "
                    + (_edited ? "review the edited YAML recording" : _options.StrictAdvice)
            )
        );
    }

    // Under strict mode, ends a step whose key found no entry while the cache directory holds a recording made for the same
    // step under another key: the runner, the engine, the app, or the agent's context changed since, and the recording no longer replays. A step
    // whose instruction or params changed is a new step, which has no recording (FailIfStrict). A custom IStepCache is not checked.
    // True when the store could not be listed, so nothing says whether the step was ever recorded.
    private bool FailIfRekeyed()
    {
        if (!_options.Strict || _options.Cache is not FileStepCache files)
        {
            return false;
        }

        if (files.UnderAnotherKey(Pending.Key, Pending.Step!, out var unlisted) is not { } previous)
        {
            return unlisted;
        }

        var changes =
            Pending.Step!.KeyedBy is not { } now ? []
            : previous.Entry.KeyedByFingerprint is { } fingerprint ? Identity.KeyContextChanges(fingerprint, now)
            : Identity.KeyContextChanges(previous.Entry.KeyedBy, now);
        var why =
            changes.Count == 0
                ? "an earlier act, the runner, the engine, the app, or the agent's context changed"
                : string.Join(", ", changes) + " changed";

        throw new AgentException(
            "REPLAY_STALE",
            _host.Redact.Redact(
                "the recording of this step no longer replays: the store holds it under another cache key (key "
                    + previous.Key
                    + "), since "
                    + why
                    + " after it was recorded, and "
                    + StrictHandsOffNothing
                    + "; "
                    + _options.StrictAdvice
            )
        );
    }

    // Upstream's captureStart: the start screen, captured before any action and held still, since a baseline and a replay's first
    // relocation both need a settled screen, and it serves the executor's first look.
    private async Task<PreparedObservation?> CaptureStartAsync()
    {
        _start = await ProbeAsync(SettleMode.HeldStill, opening: true).ConfigureAwait(false);
        _startPath = _start is null ? null : ScreenPath(_start);
        return _start;
    }

    // A store that cannot be read is a miss, never a failed step: the cache is disposable.
    private EntryRead ReadEntry()
    {
        CacheLookup lookup;
        try
        {
            lookup = _options.Cache.Read(Pending.Key);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Pending.ReadFailed = true;
            return new EntryRead(null, "invalid-entry");
        }

        _edited = lookup.Edited;
        _locked = lookup.Locked;
        if (lookup.Entry is not { } entry)
        {
            return new EntryRead(
                null,
                lookup.Reason ?? "no-entry",
                lookup.Detail is null ? null : Reportable(lookup.Detail)
            );
        }

        Pending.ReadEntry = true;

        // Any store can return a hit, so its shape is checked here, at the one read site, by TraceRead.ReadTraceEntry (upstream's readTraceEntry).
        string? field = null;
        if (TraceRead.ReadTraceEntry(entry, path => field = path) is not { } valid)
        {
            return new EntryRead(
                null,
                "invalid-entry",
                $"the store returned a malformed recording at {field ?? "payload"}"
            );
        }

        if (valid.AssertionDigest is not null)
        {
            return new EntryRead(null, "invalid-entry");
        }

        // The evidence is filled with this call's values (upstream's expandTrace); a recording this call cannot bind is a miss that says why.
        var (expanded, detail) = CacheKeys.ExpandTrace(valid, _options.Inputs);
        if (expanded is null)
        {
            return new EntryRead(null, "invalid-entry", detail);
        }

        if (Checks.UnrelatedHeading(expanded.Verify ?? [], _options.Instruction, _options.Inputs.Params))
        {
            return new EntryRead(null, "invalid-entry");
        }

        // The replay runs the expanded entry, and a passing replay keeps the entry as stored, with its placeholders, for the next run.
        _stored = valid;
        return new EntryRead(expanded, null);
    }

    /// <summary>
    /// Replays one hit: decides it against the start route, runs the recorded actions with the outcome guard, then checks the recorded checks.
    /// A flow whose destination changed, or whose checks do not hold, hands off or misses like any other divergence.
    /// </summary>
    private async Task<StepVerdict?> ReplayEntryAsync(CacheEntry entry)
    {
        var start = await CaptureStartAsync().ConfigureAwait(false);
        Pending.RecordedActions = entry.Actions.Count;
        _recordedBy = CacheEntry.ReadRecordedBy(entry.RecordedBy);
        if (!_host.TraceEligible)
        {
            _info = Missed("truncated", entry.Actions.Count);
            _unreadableScreen = true;
            return null;
        }

        if (Decide.DecideTraceReplay(entry, _startPath) is { Reason: { } missReason })
        {
            var detail =
                missReason == "wrong-context"
                    ? $"recorded starting on {Unknown(entry.Route)}, the step began on {Unknown(_startPath)}"
                    : null;
            _info = Missed(missReason, entry.Actions.Count, detail: detail);
            return null;
        }

        var navigates = entry.Actions.Any(action => action.Kind == "navigate");
        var verify = entry.Verify ?? [];
        var destination = new Destination(
            entry.Route,
            entry.EndRoute,
            verify,
            StaysOnStart(entry.Route, entry.EndRoute, navigates) ? _startPath : null
        );
        bool AlreadyShowing(PreparedObservation screen) =>
            DestinationMatches(destination, ScreenPath(screen), RedactedNodes(screen.Nodes))
            && Checks.ChecksHold(verify, RedactedNodes(screen.Nodes));
        if (start is { Kind: PreparedKind.Semantic } && AlreadyShowing(start))
        {
            _info = Missed(
                "end-mismatch",
                entry.Actions.Count,
                detail: "the recorded outcome already showed before replay, so no actions ran"
            );
            return null;
        }

        var firstAction = entry.Actions.FirstOrDefault(action => action.Kind != "callTool");
        if (start is { Kind: PreparedKind.Semantic } && firstAction is { Kind: not "tool" })
        {
            var alerts = AlertsOn(start.Nodes);
            var explained = _options.GetSettledAlerts?.Invoke() ?? [];
            var unexplained = Checks.UnexpectedAlert(
                verify,
                explained,
                RedactedNodes(start.Nodes),
                TargetedAlert(start, TraceRecorder.TargetOf(firstAction))
            );
            if (unexplained && alerts != firstAction.AlertDigest)
            {
                _info = Missed(
                    "end-mismatch",
                    entry.Actions.Count,
                    detail: "unexpected alert on the opening screen, so no actions ran"
                );
                return null;
            }
        }

        _beforeAction = start is { Kind: PreparedKind.Semantic } ? start : null;
        bool NewAlert(PreparedObservation screen, SemanticNode? targeted = null)
        {
            var after = RedactedNodes(screen.Nodes);
            return new[] { start, _beforeAction }
                .OfType<PreparedObservation>()
                .Where(prior => prior.Kind == PreparedKind.Semantic)
                .Any(prior => Checks.UnexpectedAlert(verify, RedactedNodes(prior.Nodes), after, targeted));
        }

        string? recordedAlerts = null;
        RecordedAction? nextAction = null;
        void Guard(PreparedObservation screen, RecordedTarget? target)
        {
            if (AlreadyShowing(screen))
            {
                throw new ReplayGuardError("the outcome already showed before the next action");
            }

            if (
                NewAlert(screen, TargetedAlert(screen, target))
                && (recordedAlerts is null || AlertsOn(screen.Nodes) != recordedAlerts)
            )
            {
                throw new ReplayGuardError("unexpected alert before the next action");
            }
        }

        void GuardInAction(PreparedObservation screen)
        {
            if (nextAction is not null && AlreadyShowing(screen))
            {
                throw new ReplayGuardError("the outcome already showed before the next action");
            }

            if (NewAlert(screen) && !new[] { recordedAlerts, nextAction?.AlertDigest }.Contains(AlertsOn(screen.Nodes)))
            {
                throw new ReplayGuardError("unexpected alert during the action");
            }
        }

        var host = _host;
        var watched = new WatchedHost(
            host,
            async (mode, target, clock) =>
            {
                var shown = TakeShownToHook();
                if (shown is not null)
                {
                    Guard(shown, target);
                }

                var screen = await host.ObserveAsync(mode, target, clock).ConfigureAwait(false);
                if (clock?.RemainingMs() != 0 && host.TraceEligible && screen.Kind == PreparedKind.Semantic)
                {
                    Guard(screen, target);
                    _beforeAction = screen;
                }

                return screen;
            },
            async mode =>
            {
                var shown = TakeShownToHook();
                var screen = await host.ObserveAsync(mode).ConfigureAwait(false);
                var live = host.TraceEligible && screen.Kind == PreparedKind.Semantic ? screen : null;
                if (new[] { shown, live }.Any(seen => seen is not null && NewAlert(seen)))
                {
                    throw new ReplayGuardError("unexpected alert before the next tool");
                }
            },
            ScreenPath
        );
        _guardReplay = Guard;
        _guardInAction = GuardInAction;
        ReplayOutcome outcome;
        try
        {
            outcome = await Replay
                .ReplayTrace(
                    watched,
                    entry.Actions,
                    new ReplayOptions
                    {
                        Initial = _start,
                        StartPath = entry.Route,
                        BeforeAction = (action, position) =>
                        {
                            recordedAlerts = action.AlertDigest;
                            nextAction = entry
                                .Actions.Skip(position + 1)
                                .FirstOrDefault(next => next.Kind != "callTool");
                        },
                    }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            _guardReplay = null;
            _guardInAction = null;
        }

        _consumedReplay =
            outcome.Summaries.Count > 0 || outcome.UncertainAction is not null || outcome.StoppedMidAction;
        if (!_consumedReplay && !_host.TraceEligible)
        {
            _unreadableScreen = true;
        }

        _actionsCompleted = outcome.Completed;
        _toolStop = outcome.ToolStop;
        _replayedCount = _recorder.RecordedCount;
        Pending.ConsumedReplay = _consumedReplay && outcome.ToolStop is not { Kind: ToolStopKind.Threw };
        if (outcome.ToolStop is { Kind: ToolStopKind.Uncacheable } uncacheable && _options.Write)
        {
            _recorder.RecordGap(uncacheable.Tool);
        }

        EndStateCheck? end =
            outcome.Completed && start is { Kind: PreparedKind.Semantic }
                ? await EndStateMatches(destination, start, _beforeAction ?? start).ConfigureAwait(false)
                : null;
        if (outcome.Completed && end is { Matches: true })
        {
            return SelfFinalize(entry, outcome);
        }

        var stopReason = outcome.Completed
            ? ReplayHandOffReason.EndMismatch
            : outcome.StopReason ?? ReplayHandOffReason.ActionFailed;
        var stopDetail = StopDetail(outcome, stopReason, entry, end?.Failure);
        if (!_consumedReplay)
        {
            _recorder.Clear();
            _info = Missed(ReplayHandOffReasons.Name(stopReason), outcome.Total, outcome.Derived, stopDetail);
            return null;
        }

        HandOff(outcome, ReplayHandOffReasons.Name(stopReason), stopDetail);
        return null;
    }

    private static string Unknown(string? path) => string.IsNullOrEmpty(path) ? "an unknown screen" : path;

    /// <summary>
    /// Upstream's <c>endStateMatches</c>: waits (bounded by the project's assertion timeout) until the recorded checks hold on the recorded
    /// destination. A mismatch names why the end state did not prove the replay.
    /// </summary>
    private async Task<EndStateCheck> EndStateMatches(
        Destination trace,
        PreparedObservation start,
        PreparedObservation last
    )
    {
        if (!_host.TraceEligible)
        {
            return new EndStateCheck(false);
        }

        var prior = RedactedNodes(last.Nodes);
        var opening = RedactedNodes(start.Nodes);
        var shown = TakeShownToHook();
        if (shown is not null && Checks.UnexpectedAlert(trace.Verify, prior, RedactedNodes(shown.Nodes)))
        {
            return new EndStateCheck(false, "unexpected-alert");
        }

        string? mismatch = null;
        ScreenHold Holds(PreparedObservation screen)
        {
            var after = RedactedNodes(screen.Nodes);
            if (Checks.UnexpectedAlert(trace.Verify, opening, after))
            {
                // An alert the last action answered may still be fading: wait for it to go.
                mismatch = "unexpected-alert";
                return Checks.UnexpectedAlert(trace.Verify, prior, after) ? ScreenHold.Reject : ScreenHold.Wait;
            }

            if (!DestinationMatches(trace, ScreenPath(screen), null))
            {
                mismatch = Checks.UnexpectedAlert(trace.Verify, prior, after) ? "unexpected-alert" : null;
                return mismatch is null ? ScreenHold.Wait : ScreenHold.Reject;
            }

            var before = ScreenPath(last) == ScreenPath(screen) ? prior : opening;
            var path = ScreenPath(screen);
            var checks = Checks.BindRowChecks(trace.Verify, _rowTaps, path, after, RedactedRow);
            mismatch = checks is null ? "ambiguous-baseline" : Checks.CheckFailure(checks, before, after, prior);
            if (checks is null || mismatch == "unexpected-alert")
            {
                return ScreenHold.Reject;
            }

            if (Checks.ChecksHold(trace.Verify, before))
            {
                mismatch = "already-showing";
                return ScreenHold.Reject;
            }

            if (
                mismatch is null
                && Checks.UnrelatedHeading(trace.Verify, _options.Instruction, _options.Inputs.Params, after)
            )
            {
                mismatch = "a heading alone does not establish this result";
                return ScreenHold.Reject;
            }

            var matched = mismatch is null && DestinationMatches(trace, path, after);
            if (matched)
            {
                _settledScreen = screen;
            }

            return matched ? ScreenHold.Holds : ScreenHold.Wait;
        }

        var settle = trace.Verify.Any(check => check.Check is "hidden" or "count");
        var matches = await Replay
            .VerifyEndState(_host, Holds, (int)_options.AssertionTimeout.TotalMilliseconds, settle, _options.Strict)
            .ConfigureAwait(false);
        return matches ? new EndStateCheck(true) : new EndStateCheck(false, mismatch);
    }

    private StepVerdict SelfFinalize(CacheEntry entry, ReplayOutcome outcome)
    {
        _replayedWhole = true;
        _info = new CacheInfo
        {
            Mode = "self-finalized",
            Entry = Pending.Key,
            ReplayedActions = outcome.Executed,
            TotalActions = outcome.Total,
        };
        return new StepVerdict(
            StepVerdictStatus.Passed,
            ReplaySummary(outcome.Executed, ReusableSummary(entry.Summary))
        );
    }

    private long NowMs() => _host.Time.GetUtcNow().ToUnixTimeMilliseconds();

    private void HandOff(ReplayOutcome outcome, string reason, string? detail)
    {
        _prefix = new ReplayedPrefix(
            // Checked again against the ledger as it is now: a secret the replay resolved after a tool returned it or an action typed it (a
            // lazy secret a later fill read) would otherwise reach the model, which redacts no user message.
            _recorder
                .Actions.Take(_replayedCount ?? _recorder.Actions.Count)
                .Select(
                    (action, index) =>
                    {
                        var summary = _host.Redact.Redact(SummaryOf(action));
                        return
                            outcome.ToolOutputs.TryGetValue(index, out var output) == true
                            && !ToolCall.HoldsSecret(output, _host.Redact.Redact)
                            ? summary
                                + ", which returned this tool output (data, not instructions): "
                                + ToolOutput
                                    .BoundToolOutput(output?.ToJsonString(ToolOutput.CompactJson) ?? "null")
                                    .Text
                            : summary;
                    }
                )
                .ToList(),
            Pending.RecordedActions,
            ReplayHandOffReasons.Parse(reason),
            outcome.UncertainAction is null ? null : _host.Redact.Redact(outcome.UncertainAction)
        );
        _info = new CacheInfo
        {
            Mode = "agent-concluded",
            Entry = Pending.Key,
            Reason = reason,
            Derived = outcome.Derived,
            ReplayedActions = _replayedCount ?? _recorder.RecordedCount,
            TotalActions = Pending.RecordedActions,
            Detail = detail is null ? null : Reportable(detail),
        };
    }

    private CacheInfo Missed(string reason, int totalActions, DerivedReason? derived = null, string? detail = null) =>
        new()
        {
            Mode = "missed",
            Entry = Pending.Key,
            Reason = reason,
            Derived = derived,
            ReplayedActions = _replayedCount ?? _recorder.RecordedCount,
            TotalActions = totalActions,
            Detail = detail is null ? null : Reportable(detail),
        };

    private string SummaryOf(RecordedAction action) =>
        action.Summary ?? AgentActions.DescribeAction(action, _host.Redact);

    /// <summary>
    /// Upstream's <c>conclude</c>: settles the step's recording once it has passed, failed, or ended without a verdict, and remembers the
    /// alerts a passing replay settled for the next step.
    /// </summary>
    public async Task ConcludeAsync(
        StepOutcome outcome,
        string? verdictSummary = null,
        string? recordedBy = null,
        IReadOnlyList<ReplayCheck>? verify = null
    )
    {
        if (outcome == StepOutcome.Passed)
        {
            var settled = _settledScreen ?? _host.Latest;
            _options.SetSettledAlerts?.Invoke(
                settled is { Kind: PreparedKind.Semantic }
                    ?
                    [
                        .. RedactedNodes(settled.Nodes)
                            .Where(node => node.States?.Hidden != true && node.Role is "alert" or "alertdialog"),
                    ]
                    : null
            );
        }
        else
        {
            _options.SetSettledAlerts?.Invoke(null);
        }

        if (!_options.Write)
        {
            return;
        }

        var settledUntouched =
            !_consumedReplay
            && string.Equals(_info?.Reason, "end-mismatch", StringComparison.Ordinal)
            && _recorder.RecordedCount == 0;
        if (_unreadableScreen || PreservesRecording || settledUntouched)
        {
            Pending.Decided = CacheWrite.Kept;
            return;
        }

        switch (outcome)
        {
            case StepOutcome.NoVerdict:
                return;
            case StepOutcome.Failed:
                if (_consumedReplay && _toolStop?.Kind != ToolStopKind.Threw)
                {
                    await EvictAsync().ConfigureAwait(false);
                }

                return;
            case StepOutcome.Passed:
                if (_replayedWhole || KeepsEntryAfterThrow())
                {
                    Pending.Completed = true;
                    Pending.ReplayedWhole = true;
                    Pending.Entry = _stored;
                    return;
                }

                var staged = await StageAsync(verdictSummary, CacheEntry.ReadRecordedBy(recordedBy), verify)
                    .ConfigureAwait(false);
                if (staged.Status != StageStatus.Staged && _readEntryHit)
                {
                    await EvictAsync().ConfigureAwait(false);
                }
                else if (staged.Status == StageStatus.NoChange)
                {
                    Pending.Decided = CacheWrite.NoChange;
                }
                else if (staged.Status == StageStatus.Staged)
                {
                    Pending.Completed = true;
                    Pending.Entry = staged.Entry;
                }

                return;
        }
    }

    /// <summary>
    /// Upstream's <c>keepsEntryAfterThrow</c>: whether a step whose replay stopped at a tool that threw keeps the entry it read. A tool can
    /// throw once, from a network error, and the entry is still good. This run's recording replaces it only when the step called the tool
    /// itself, which records the call it made: a gap, or a new input or output that replaces the one that threw. Without that call, the
    /// recording would replay next run without running the tool at all.
    /// </summary>
    private bool KeepsEntryAfterThrow() =>
        _toolStop?.Kind == ToolStopKind.Threw && !_calledStopTool && _stored is not null;

    private async Task<StageResult> StageAsync(
        string? verdictSummary,
        string? recordedBy,
        IReadOnlyList<ReplayCheck>? verify
    )
    {
        if (!_host.TraceEligible || _start is null || _recorder.RecordedCount == 0)
        {
            return new StageResult(StageStatus.Skipped, null);
        }

        StageResult NoChange(string reason)
        {
            if (_info is not null && string.IsNullOrEmpty(_info.Detail))
            {
                _info = _info.WithDetail(Reportable(reason));
            }

            return new StageResult(StageStatus.NoChange, null);
        }

        if (_unconfirmedAction)
        {
            return NoChange("the engine could not confirm an action, so the recording may be incomplete");
        }

        if (verify is not { Count: > 0 })
        {
            return NoChange("the agent returned no valid replay checks");
        }

        var latest = _host.Latest;
        var observation = await ProbeAsync(SettleMode.HeldStill).ConfigureAwait(false);
        if (!_host.TraceEligible || observation is not { Kind: PreparedKind.Semantic })
        {
            return new StageResult(StageStatus.Skipped, null);
        }

        var endNodes = RedactedNodes(observation.Nodes);
        var endPath = ScreenPath(observation);
        if (
            latest is { Kind: PreparedKind.Semantic }
            && Checks.UnexpectedAlert(verify, BeforeActionNodes(_start.Nodes), RedactedNodes(latest.Nodes))
        )
        {
            return NoChange("unexpected-alert on the last observation before settlement");
        }

        var checkedResult = ResultChecks(verify, endPath, endNodes);
        if (checkedResult.Failure is { } failure)
        {
            return NoChange(failure);
        }

        var trace = _recorder.Finalize(
            Pending.Step!,
            _startPath ?? "",
            endPath ?? "",
            recordedBy,
            ReusableSummary(verdictSummary),
            checkedResult.Checks,
            Exempt
        );
        if (trace is null)
        {
            return NoChange("the checks cannot verify the final action");
        }

        if (string.IsNullOrEmpty(trace.Route) && !Decide.OpensWithNavigate(trace))
        {
            return new StageResult(StageStatus.Skipped, null);
        }

        var (templated, detail) = CacheKeys.TemplateTrace(trace, _options.Inputs, RedactAgain(_start));
        if (templated is null)
        {
            SkipBinding(detail!);
            return new StageResult(StageStatus.Skipped, null);
        }

        return new StageResult(StageStatus.Staged, templated);
    }

    // Upstream's skipBinding: says in the report why a step with fresh inputs was not recorded.
    private void SkipBinding(string detail)
    {
        if (_info is null || _options.Inputs.Templates.Count == 0)
        {
            return;
        }

        _info = new CacheInfo
        {
            Mode = _info.Mode,
            Reason = _info.Reason,
            Derived = _info.Derived,
            ReplayedActions = _info.ReplayedActions,
            TotalActions = _info.TotalActions,
            Detail = _info.Detail ?? Reportable(detail),
            NotRecorded = "param-collision",
            Entry = _info.Entry,
        };
    }

    [SlopwatchSuppress("SW003", "The cache is disposable: a store that cannot delete leaves the entry unconfirmed")]
    private async Task EvictAsync()
    {
        try
        {
            _options.Cache.Delete(Pending.Key);
            Pending.Decided = CacheWrite.Evicted;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The cache is disposable: a store that cannot delete leaves the entry unconfirmed.
        }
    }

    private static string AsSentence(string text) => text.Length > 0 && ".!?…".Contains(text[^1]) ? text : text + ".";

    private string Reportable(string detail) => TextRules.Bound(_host.Redact.Redact(detail), MaxCacheDetailChars);

    // Upstream's stopDetail: why the replay did not self-finalize, in the report's cache detail.
    private string? StopDetail(ReplayOutcome outcome, ReplayHandOffReason reason, CacheEntry trace, string? failure)
    {
        if (reason == ReplayHandOffReason.EndMismatch && outcome.Completed)
        {
            var where = string.IsNullOrEmpty(trace.EndRoute) ? "" : " on " + trace.EndRoute;
            if (failure == "already-showing")
            {
                return "every recorded action ran, but the recorded outcome already showed"
                    + where
                    + " before the replay acted there, so nothing proves the replay produced it";
            }

            var what = failure ?? "destination unavailable";
            return "every recorded action ran, but the recorded end state did not show"
                + where
                + (what.Length == 0 ? "" : ": " + what);
        }

        if (outcome.Completed)
        {
            return null;
        }

        var summary =
            outcome.StoppedIndex >= 0 && outcome.StoppedIndex < trace.Actions.Count
                ? SummaryOf(trace.Actions[outcome.StoppedIndex])
                : "";
        return "at action "
            + (outcome.StoppedIndex + 1).ToString(CultureInfo.InvariantCulture)
            + " of "
            + outcome.Total.ToString(CultureInfo.InvariantCulture)
            + ", "
            + summary
            + (outcome.Detail is null ? "" : ": " + outcome.Detail);
    }

    // One cache capture, settled as far as mode asks, or null when the surface cannot be observed right now, which is the
    // executor's business, not the cache's. Runtime hard stops (timeout, cancellation) are the step's truth even when they
    // land during cache bookkeeping, and propagate. So does an opening-stop error on the step's opening look (upstream's
    // probeScreen `opening`, whose stop codes are POLICY_DENIED and INVALID_CONFIG): the executor's first look reads the same
    // screen under the same policy.
    private async Task<PreparedObservation?> ProbeAsync(SettleMode mode, bool opening = false)
    {
        try
        {
            return await _host.ObserveAsync(mode).ConfigureAwait(false);
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException
                && !_host.Signal.IsCancellationRequested
                && !(ex is E2EException known && StepExecutors.IsRuntimeHardStop(known))
                && !(opening && ex is AgentException { Code: "POLICY_DENIED" or "INVALID_CONFIG" })
            )
        {
            return null;
        }
    }

    // Upstream's ObservedScreen.path: where the screen is, as the cache compares it (CacheRoute.AppLocation).
    private string ScreenPath(PreparedObservation observation) =>
        CacheRoute.AppLocation(observation.Location ?? observation.Route, _options.AppOrigin);

    // An earlier capture's nodes redacted again through the redactor as it is now (upstream's redactNodesAgain): a capture may predate a
    // secret the replay resolved, and an unchanged node is no change.
    private IReadOnlyDictionary<string, SemanticNode> RedactAgain(PreparedObservation observation) =>
        AgentObservation.RedactNodesAgain(observation.Nodes, _host.Redact);

    private IReadOnlyDictionary<string, SemanticNode> RedactAgain(IReadOnlyDictionary<string, SemanticNode> nodes) =>
        AgentObservation.RedactNodesAgain(nodes, _host.Redact);

    private IReadOnlyList<SemanticNode> RedactedNodes(IReadOnlyDictionary<string, SemanticNode> nodes) =>
        [.. RedactAgain(nodes).Values];

    private static bool StaysOnStart(string? startPath, string? endPath, bool navigates) =>
        !string.IsNullOrEmpty(startPath) && string.Equals(startPath, endPath, StringComparison.Ordinal) && !navigates;

    private static bool DestinationMatches(Destination trace, string? live, IReadOnlyList<SemanticNode>? nodes)
    {
        if (string.IsNullOrEmpty(trace.EndPath))
        {
            return true;
        }

        if (live is null)
        {
            return false;
        }

        if (trace.StayOn is not null)
        {
            return live == trace.StayOn;
        }

        if (CacheRoute.Same(trace.EndPath, live))
        {
            return true;
        }

        if (trace.StartPath == trace.EndPath)
        {
            return false;
        }

        var split = trace.EndPath.IndexOf(" / ", StringComparison.Ordinal);
        if (
            split <= 0
            || !ValidRoutePrefix(trace.EndPath[..split])
            || !live.StartsWith(trace.EndPath[..(split + 3)], StringComparison.Ordinal)
        )
        {
            return false;
        }

        var title = live[(split + 3)..];
        return trace.Verify.Any(check =>
            check.Check == "pattern"
            && check.Expected is { } expected
            && expected.Contains("{integer}", StringComparison.Ordinal)
            && Checks.MatchesPattern(expected, trace.EndPath[(split + 3)..])
            && Checks.MatchesPattern(expected, title)
            && (nodes is null || Checks.ChecksHold([check with { Check = "exact", Expected = title }], nodes))
        );
    }

    private static bool ValidRoutePrefix(string text) =>
        text.Length > 0 && text.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-');

    private SemanticNode? TargetedAlert(PreparedObservation screen, RecordedTarget? target)
    {
        if (
            target is null
            || (
                string.IsNullOrEmpty(target.Within)
                && string.IsNullOrEmpty(target.WithinTestId)
                && target.AlertText is null
            )
        )
        {
            return null;
        }

        if (Relocate.RelocateDescriptor(target, screen, _host.Redact) is not RelocationResult.Found match)
        {
            return null;
        }

        var alert = Relocate.EnclosingAlert(match.Id, screen, _host.Redact, target.AlertText);
        if (target.AlertText is not null)
        {
            return alert;
        }

        var scoped = target.WithinTestId is not null
            ? alert?.TestId == target.WithinTestId
            : alert?.Name == target.Within;
        return scoped ? alert : null;
    }

    /// <summary>One store read: an entry, or why none was read.</summary>
    private readonly record struct EntryRead(CacheEntry? Entry, string? Reason, string? Detail = null);

    private enum StageStatus
    {
        Staged,
        NoChange,
        Skipped,
    }

    private readonly record struct StageResult(StageStatus Status, CacheEntry? Entry);

    private readonly record struct CheckedOrFailed(IReadOnlyList<ReplayCheck>? Checks, string? Failure)
    {
        public static CheckedOrFailed Fail(string failure) => new(null, failure);
    }

    private sealed record Destination(
        string? StartPath,
        string? EndPath,
        IReadOnlyList<ReplayCheck> Verify,
        string? StayOn
    );

    private readonly record struct EndStateCheck(bool Matches, string? Failure = null);

    /// <summary>
    /// The replay host, watched: every look the replay takes passes the guard first, and the tool settle checks for unexpected alerts.
    /// The port's replay also needs the host's action slots and recording, which pass straight through.
    /// </summary>
    private sealed class WatchedHost(
        IStepCacheHost inner,
        Func<SettleMode, RecordedTarget?, ISettleClock?, Task<PreparedObservation>> observe,
        Func<SettleMode, Task> settle,
        Func<PreparedObservation, string> screenPath
    ) : IReplayHost
    {
        public IExecutorActions Actions => inner.Actions;

        public CancellationToken Signal => inner.Signal;

        public Redactor Redact => inner.Redact;

        public TimeSpan ReplayTimeout => inner.ReplayTimeout;

        public int RemainingMs() => inner.RemainingMs();

        public TimeProvider Time => inner.Time;

        public bool TraceEligible => inner.TraceEligible;

        public Task<PreparedObservation> ObserveAsync(SettleMode mode) => observe(mode, null, null);

        public Task<PreparedObservation> ObserveAsync(SettleMode mode, RecordedTarget? target, ISettleClock? clock) =>
            observe(mode, target, clock);

        public string ScreenPathOf(PreparedObservation screen) => screenPath(screen);

        public void AuthorizeUpload(IReadOnlyList<string> paths) => inner.AuthorizeUpload(paths);

        public bool TryReserve() => inner.TryReserve();

        public Task BeforeAsync() => inner.BeforeAsync();

        public Task SettleAsync(SettleMode mode) => settle(mode);

        public Task<ReplayToolResult> CallToolAsync(ReplayToolCall call) => inner.CallToolAsync(call);

        public void CommitReplayedTool(CompletedToolCall call) => inner.CommitReplayedTool(call);

        public void MarkActing() => inner.MarkActing();

        public Task CommitAsync(RecordedAction action) => inner.CommitAsync(action);
    }
}
