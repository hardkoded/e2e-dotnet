// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The step that owns an artifact, captured when the artifact was produced, and the <see cref="Attach"/> that attaches to that step
/// however late the write lands (upstream's return of <c>captureAttachment</c>, <c>run/steps.ts</c>).
/// </summary>
/// <param name="StepId">The captured step's id, or null when no step owned the artifact then.</param>
/// <param name="Attach">Attaches an artifact id to the captured step, or nowhere when there was none.</param>
internal sealed record CapturedAttachment(string? StepId, Action<string> Attach);

/// <summary>
/// Upstream's <c>StepRecorder</c> (<c>run/steps.ts</c>): the attempt-scoped step timeline. Every public API call that touches the app
/// runs as one recorded step, whose record keeps what it was, where the test called it from, how long it took, and how it ended.
/// Work a step starts is attributed to it through an <see cref="AsyncLocal{T}"/>, so overlapping steps and nested ones keep their
/// own events and artifacts. Not ported yet: the turns of an agent step.
/// </summary>
internal sealed partial class StepRecorder : IStepReport
{
    /// <summary>Characters of a step label an error message quotes before clipping it.</summary>
    private const int MaxQuotedLabelChars = 80;

    /// <summary>Characters of an event's detail the report admits.</summary>
    internal const int MaxEventDetailChars = 300;

    private readonly string _attemptId;
    private readonly (string Id, int Index) _attempt;
    private readonly int _maxEventsPerStep;
    private readonly Action<StepProgress>? _onProgress;
    private readonly Action<StepProgress, StepRecord>? _mirror;
    private readonly string? _projectRoot;
    private readonly Func<string, string>? _redact;
    private readonly Func<string, string>? _redactCut;
    private readonly CancellationToken _cancellation;
    private readonly Func<CancellationToken>? _signal;
    private readonly Func<Exception?>? _reason;
    private Exception? _timedOutWith;
    private IPhaseTimeout? _phaseTimeout;
    private readonly Func<string?, AiTraceActiveScope?>? _aiTrace;
    private readonly bool _redactThrown;
    private readonly int? _retainSteps;
    private readonly Func<bool>? _testFailed;
    private readonly Lock _gate = new();
    private readonly List<StepRecord> _steps = [];
    private readonly AsyncLocal<StepRecord?> _scope = new();

    // The Step this code runs inside, with the ones around it. Apart from _scope: a step called in a Step is still a top-level step, held and verified as one.
    private readonly AsyncLocal<ActiveGroup?> _groups = new();

    // Steps opened so far, the next step's index: _steps may have dropped its oldest.
    private int _opened;

    private string _owner = "the test body";

    // The owner each running step was started by, as the error for one left running names it.
    private readonly Dictionary<string, string> _owners = [];

    // The call site of each step still running, which the error of one left un-awaited is thrown at (upstream's <c>step.stack</c>).
    private readonly Dictionary<string, StackTrace> _stacks = [];

    // IDs of steps whose bodies are still executing.
    private readonly HashSet<string> _running = [];

    // The task each running step returned to its caller, to observe when the caller did not.
    private readonly Dictionary<string, Task> _pending = [];

    // Steps the body returned without awaiting: recorded as failed already, whatever they do next.
    private readonly HashSet<string> _abandoned = [];
    private readonly Dictionary<string, CancellationToken> _reading = [];

    // The tasks of abandoned steps, for the wait before teardown.
    private readonly List<Task> _abandonedTasks = [];

    // What held steps and pauses wait at; null never waits (upstream's `hold`).
    private readonly RecorderHold? _hold;

    // Step calls waiting at their hold, in call order (upstream's `held`).
    private readonly List<HeldCall> _held = [];

    // Pauses waiting at the hold, ordered by when they were called (upstream's `pauses`).
    private readonly List<HeldPause> _pauses = [];

    // Whether a top-level step started now waits at the hold, and whether a pause may wait at all (upstream's `holdable`).
    private bool _holdable;

    // What each step named by NameRunning fails with once the cancellation it was named for reaches it.
    private readonly Dictionary<string, Exception> _named = [];

    // The reason a close aborts with, once NameRunning was called before any other abort reached the signal; null when none did.
    private Exception? _closeReason;

    // Completes with a step's name when NameRunning reaches it, so a step whose work ignores the cancellation is cut at once.
    private readonly Dictionary<string, TaskCompletionSource<Exception>> _cutsOnClose = [];

    // The steps staged recordings are tracked by, until each step passes (upstream's ActiveStep.completion).
    private readonly Dictionary<string, TraceStep> _completions = [];

    // The running steps that check state (upstream's ActiveStep.verifies): their end progress says so, so a failure implies the recordings before it.
    private readonly HashSet<string> _verifies = [];

    // Where the steps of this recorder count when a test's record counts them (a made context's), or null when this recorder is the report.
    private readonly IStepReport? _report;

    // A failure and an action can finish in either order without another step starting between them.
    private int _completedAgents;

    // Highest timeline index among passed verification steps, or -1 when none has.
    private int _lastVerified = -1;

    // Upstream's lastVerifiedAtFailure (run/execute.ts): the index of the last verification when the test first failed, or when its teardown began.
    private int _lastVerifiedAtFailure = int.MinValue;
    private readonly Lock _freeze = new();
    private bool _frozenByStep;
    private int _survivedSteps;

    // What the app logged this attempt, within AppLogLimits: redacted when it arrived, and cut only to KeptAppLogChars, so AppLog() can redact it again before its own cut.
    private readonly List<AppLogRecord> _logged = [];

    /// <summary>What <c>app.Logs</c> and <c>app.Errors</c> read: the console entries and errors, whole, apart from the trace's app log (upstream's <c>appLogs</c>).</summary>
    public AppLogStore AppLogs { get; }

    /// <summary>
    /// Characters of an app log line the trace keeps until it is read (upstream's <c>KEPT_APP_LOG_CHARS</c>): far past the cut the report makes,
    /// so a secret learned later that starts before that cut is still whole when it redacts again, and bounded, so an app that logs megabytes
    /// holds no more than this per line.
    /// </summary>
    private const int KeptAppLogChars = 4_096;

    // App log entries of each kind AppLogLimits counts, kept so far: errors and warnings, then info.
    private int _loggedErrorsAndWarnings;
    private int _loggedInfo;

    // Where the app went before the attempt's first step, told under it once it starts.
    private readonly List<(string Line, DateTimeOffset At)> _earlyNavigations = [];

    /// <summary>Upstream's <c>MAX_NETWORK_URL_CHARS</c>.</summary>
    internal const int MaxNetworkUrlChars = 1_024;

    private const int MaxNetworkMetaChars = 128;

    // What the recorder knows of each network event and app log line beyond what it shows: the fields it cut, and the line's parts.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        StepEvent,
        HashSet<NetworkField>
    > _networkCuts = [];
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, NetworkLine> _networkLines = [];

    // The requests made before the attempt's first step, told under it once it starts.
    private readonly List<(AppNetworkEvent Network, DateTimeOffset At)> _earlyNetwork = [];

    // What the attempt kept of its requests, on the recorder that is the report; guarded by its _networkGate, taken before _gate.
    private readonly Lock _networkGate = new();
    private int _networkErrorCount;
    private int _networkInfoCount;
    private int _networkBodyChars;

    // The last screen each running step saw, read only when the step ends.
    private readonly Dictionary<string, Func<ScreenText?>> _seenScreens = [];

    // The last screen a finished step saw, the one the next step's is compared with.
    private (int Step, ScreenText Screen)? _lastScreen;

    public StepRecorder(string attemptId, StepRecorderOptions? options = null)
    {
        options ??= new StepRecorderOptions();
        _attemptId = attemptId;
        _attempt = options.Attempt ?? (attemptId, 0);
        _maxEventsPerStep = options.MaxEventsPerStep;
        _onProgress = options.OnProgress;
        _mirror = options.Mirror;
        _projectRoot = options.ProjectRoot;
        _redact = options.Redact;
        _redactCut = options.RedactCut ?? options.Redact;
        AppLogs = new AppLogStore(RedactText, text => _redactCut?.Invoke(text) ?? text);
        _cancellation = options.Cancellation;
        _signal = options.Signal;
        _reason = options.Reason;
        _aiTrace = options.AiTrace;
        _redactThrown = options.RedactThrown;
        _retainSteps = options.RetainSteps;
        _testFailed = options.TestFailed;
        _hold = options.Hold;
        _report = options.Report;
    }

    /// <summary>
    /// Whether a top-level step started now waits at the hold: in <c>beforeEach</c> and the body, never in launch or teardown. A pause
    /// fails outside these parts of the attempt, and after the body ends. Upstream's <c>holdable</c>.
    /// </summary>
    internal bool Holdable
    {
        get => Volatile.Read(ref _holdable);
        set => Volatile.Write(ref _holdable, value);
    }

    /// <summary>
    /// The code that starts steps from now on, as the error for one it leaves running names it: it completes "... returned before", as in
    /// <c>the beforeEach hook</c>. Upstream's <c>owner</c>.
    /// </summary>
    public string Owner
    {
        get => Volatile.Read(ref _owner);
        set => Volatile.Write(ref _owner, value);
    }

    /// <summary>
    /// The hook steps run in from now on; null while the test body runs. A step recorded while this is null runs in the hook its
    /// call stack names, when a test framework's setup or teardown method called it (see <see cref="StepHooks"/>).
    /// </summary>
    public StepPhase? Phase { get; set; }

    /// <summary>The root step sources are read against.</summary>
    public string? ProjectRoot => _projectRoot;

    /// <summary>Whether a step is still executing.</summary>
    public bool Busy
    {
        get
        {
            lock (_gate)
            {
                return _running.Count > 0;
            }
        }
    }

    /// <summary>The step currently executing, when inside <see cref="RunAsync{T}"/>.</summary>
    public string? CurrentStepId => Current()?.Id;

    /// <summary>
    /// A staged trace outlives the step. Until it passes, no check can confirm it. Upstream's <c>trackCompletion</c>. Null when no step is running.
    /// </summary>
    public TraceStep? TrackCompletion()
    {
        var record = Current();
        if (record is null)
        {
            return null;
        }

        lock (_gate)
        {
            if (!_completions.TryGetValue(record.Id, out var step))
            {
                step = new TraceStep
                {
                    Index = record.Index,
                    ReportWriteFailure = detail =>
                    {
                        if (record.Cache is not { } cache)
                        {
                            return;
                        }

                        var message = RedactText(detail);
                        var punctuated = message.EndsWith('.') ? message[..^1] : message;
                        record.Cache = cache.WithDetail(
                            cache.Detail is null
                                ? TextRules.Bound(message, 600)
                                : TextRules.Bound(punctuated + ". " + cache.Detail, 600)
                        );
                    },
                };
                _completions[record.Id] = step;
            }

            return step;
        }
    }

    /// <summary>Agent steps that have passed across this report's sessions. Upstream's <c>completedAgentSteps</c>.</summary>
    public int CompletedAgentSteps => _report?.CompletedAgentSteps ?? Volatile.Read(ref _completedAgents);

    /// <summary>Steps opened so far: the next step's index.</summary>
    public int Opened
    {
        get
        {
            lock (_gate)
            {
                return _opened;
            }
        }
    }

    /// <summary>Counts one more passed agent step, and returns how many have passed.</summary>
    public int CompleteAgentStep() => Interlocked.Increment(ref _completedAgents);

    /// <summary>Highest timeline index among passed verification steps, or -1 when none has.</summary>
    public int LastVerifiedStepIndex => Volatile.Read(ref _lastVerified);

    /// <summary>
    /// The last verification when the test first failed (upstream's <c>lastVerifiedAtFailure</c>): checks that pass later, in teardown, never confirm what the
    /// failed flow recorded. When no failure was seen, the last verification so far.
    /// </summary>
    public int LastVerifiedAtFailure =>
        Volatile.Read(ref _lastVerifiedAtFailure) is var frozen && frozen != int.MinValue
            ? frozen
            : LastVerifiedStepIndex;

    /// <summary>Freezes <see cref="LastVerifiedAtFailure"/> at the last verification so far; the first call wins. A test failure holds it for good.</summary>
    public void FreezeLastVerified()
    {
        lock (_freeze)
        {
            _frozenByStep = false;
            TryFreeze();
        }
    }

    /// <summary>
    /// Lifts a freeze a failed step set, once a soft assertion shows the test goes on past its failures (.NET-only: upstream sets
    /// <c>lastVerifiedAtFailure</c> only where the test fails, so its steps never freeze it). The soft assertion's own steps, or the
    /// caught ones before it, are what failed.
    /// </summary>
    public void Survive()
    {
        var opened = Opened;
        lock (_freeze)
        {
            // A step opened by now may still report its failure: a cut toPass try lands after the assertion that keeps it.
            _survivedSteps = Math.Max(_survivedSteps, opened);
            if (_frozenByStep)
            {
                _frozenByStep = false;
                Volatile.Write(ref _lastVerifiedAtFailure, int.MinValue);
            }
        }
    }

    private void FreezeAtStep(int index)
    {
        lock (_freeze)
        {
            if (index >= _survivedSteps && TryFreeze())
            {
                _frozenByStep = true;
            }
        }
    }

    private bool TryFreeze() =>
        Interlocked.CompareExchange(ref _lastVerifiedAtFailure, LastVerifiedStepIndex, int.MinValue) == int.MinValue;

    // A check that passes after the test has already failed proves nothing: freeze the boundary where the failure met it.
    private void MarkVerified(int index)
    {
        if (_testFailed?.Invoke() == true)
        {
            FreezeLastVerified();
            return;
        }

        InterlockedMax(ref _lastVerified, index);
    }

    /// <summary>Replaces secret values in text the way every record is redacted; the text as it is without a redactor.</summary>
    public string RedactText(string text) => _redact?.Invoke(text) ?? text;

    /// <summary>Every step so far, in timeline order, each network event redacted again with what the attempt has learned since.</summary>
    public IReadOnlyList<StepRecord> All()
    {
        RedactNetworkAgain();
        lock (_gate)
        {
            return [.. _steps];
        }
    }

    /// <summary>The steps earlier members of a serial group ran on the shared session, which later members read as the steps before their own (upstream's <c>priorSteps</c> of <c>SharedSerialSession</c>).</summary>
    public IReadOnlyList<StepRecord> Prior { get; set; } = [];

    /// <summary>Steps of the test's own session whose execution has finished, e.g. as prior-step prompt context.</summary>
    public IReadOnlyList<StepRecord> Completed()
    {
        lock (_gate)
        {
            return [.. Prior, .. _steps.Where(step => OwnSteps.IsOwnStep(step) && !_running.Contains(step.Id))];
        }
    }

    /// <summary>
    /// Files a step another session runs (<see cref="GuestSteps"/>) and tells reporters it started. The step takes the next index, so the report tells
    /// both sessions' steps in the order they began. It is the other session's in every other way: never the running step here, so it is not held and
    /// it verifies nothing. Upstream's <c>guest</c>.
    /// </summary>
    public GuestRecord Guest(StepKind kind, string api, string label, string actor, SourceLocation? source)
    {
        StepRecord record;
        var group = EnclosingGroup();
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            record = File(kind, api, RedactText(label), actor, source, null, null, group?.Record.Index);
        }

        RunsInside(group, ended.Task);

        Publish(
            record,
            new StepProgress
            {
                Phase = StepProgressPhase.Start,
                Api = record.Api,
                Kind = record.Kind,
                Label = record.Label,
                Source = record.Source,
            }
        );
        return new GuestRecord(
            record.Id,
            record.Index,
            () =>
            {
                MarkVerified(record.Index);
            },
            artifactId =>
            {
                lock (_gate)
                {
                    record.Artifacts.Add(artifactId);
                }
            },
            progress =>
            {
                if (progress.Phase == StepProgressPhase.Event && progress.Event is { } stepEvent)
                {
                    Push(record, stepEvent);
                }
                else
                {
                    Publish(record, progress);
                }
            },
            result =>
            {
                lock (_gate)
                {
                    result.ApplyTo(record);
                }

                PublishEnd(record);
                ended.TrySetResult();
            }
        );
    }

    // The last call on the test's own session, the one an event with no running step belongs to; a Step is a name over calls, not one.
    private StepRecord? LastOwnLocked() =>
        _steps.LastOrDefault(step => OwnSteps.IsOwnStep(step) && step.Kind != StepKind.Step);

    // Mints a step's record at the next index, started now in the running phase. Upstream's `file`. Holds _gate.
    private StepRecord File(
        StepKind kind,
        string api,
        string label,
        string? actor,
        SourceLocation? source,
        string? agent,
        StepPhase? phase,
        int? parent
    )
    {
        var index = _opened++;
        var record = new StepRecord
        {
            Id = _attemptId + ":" + index.ToString(CultureInfo.InvariantCulture),
            Index = index,
            Kind = kind,
            Api = api,
            Label = label,
            Actor = actor,
            Parent = parent,
            Source = source,
            StartedAt = DateTimeOffset.UtcNow,
            Agent = agent,
            Phase = phase ?? Phase,
        };
        _steps.Add(record);
        return record;
    }

    /// <summary>Runs one public API call as a recorded top-level step.</summary>
    public Task<T> RunAsync<T>(
        StepKind kind,
        string api,
        string rawLabel,
        Func<Task<T>> body,
        StepRunOptions? options = null
    )
    {
        options ??= new StepRunOptions();

        if (RefuseInAbortedRead<T>() is { } refused)
        {
            return refused;
        }

        // A body (not a suite hook) that calls after its phase was cut reaches the engine with the ended signal, as upstream's does, and fails with the cut's reason;
        // the timeline keeps the steps that ran, so the call is not recorded.
        // A closed context or session is not a cut phase: a step called on it is recorded as cancelled, as upstream records it.
        if (
            (PollScopes.LeftRunning() || TestTimeout.CurrentSuiteHook() is null)
            && Volatile.Read(ref _closeReason) is null
            && ReadSignal() is { IsCancellationRequested: true } cut
        )
        {
            return RunLeftRunning(body, cut);
        }

        // The label is published, reported, and traced as is: a secret the test spelled into an instruction or a locator stops here, once.
        var label = RedactText(rawLabel);
        var group = EnclosingGroup();
        // Every step pays the capture, since the failing one is not known until it fails, and a report that names the line is worth it.
        var stack = new StackTrace(1, fNeedFileInfo: true);

        // A step inside another (an `onAction` hook's) or inside an `expect.poll` read or a `toPass` block is part of what holds it, so only a top-level step waits.
        if (_hold is { Steps: true } && Holdable && Current() is null && !PollScopes.InsidePollRead())
        {
            return RunHeldAsync(kind, api, label, stack, body, options, group);
        }

        return Start(kind, api, label, stack, body, options, group);
    }

    /// <summary>
    /// Waits at each <c>screen.pause()</c> call until the hold releases it. Without a hold, as in a program or an MCP session, it
    /// returns right away. With one, the call fails outside a holdable part of the attempt or inside another step or an
    /// <c>expect.poll</c> read or a <c>toPass</c> block. Upstream's <c>pause</c>.
    /// </summary>
    public async Task PauseAsync(CancellationToken cancellationToken = default)
    {
        if (_hold is null)
        {
            return;
        }

        var stack = new StackTrace(1, fNeedFileInfo: true);
        var source = _projectRoot is null ? null : Source.Locate(stack, _projectRoot);
        var pause = new HeldPause
        {
            Owner = Owner,
            Stack = stack,
            Cancel = new CancellationTokenSource(),
        };

        try
        {
            // Teardown's separate timer would count time spent paused.
            // Code the test didn't await would pause a test that has ended.
            if (!Holdable)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    TextRules.WithHint(
                        "screen.pause() was called after the test body ended (in an afterEach hook, a fixture teardown, or code the test did not await)",
                        "call it in fixture setup, a beforeEach hook, or the test body, and await it"
                    )
                );
            }

            // Another step or an `expect.poll` read or a `toPass` block has a separate timer that counts the pause.
            if (Current() is not null || PollScopes.InsidePollRead())
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    TextRules.WithHint(
                        "screen.pause() was called inside another step (an onAction hook or a project tool), an expect.poll read, or a toPass block",
                        "call it between steps in fixture setup, a beforeEach hook, or the test body"
                    )
                );
            }

            lock (_gate)
            {
                _pauses.Add(pause);
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(pause.Cancel.Token, cancellationToken);
            pause.Promise = _hold.Ask(
                new StepHoldRequest(StepHoldKind.Pause, 0, "screen.pause", "", source),
                linked.Token
            );
            await pause.Promise.ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            AbandonedWork.RelocateStack(cause, stack);

            // Only `AbandonRunning` cancels a pause and records its failure.
            if (pause.Cancel.IsCancellationRequested)
            {
                AbandonedWork.MarkRejection(cause);
            }

            throw;
        }
        finally
        {
            lock (_gate)
            {
                _pauses.Remove(pause);
            }
        }
    }

    /// <summary>
    /// Waits at the hold, then starts the step as if it were called now: its index, start, and verification boundary are those of its
    /// release, so steps called together keep their call order. Upstream's <c>runHeld</c>.
    /// </summary>
    private Task<T> RunHeldAsync<T>(
        StepKind kind,
        string api,
        string label,
        StackTrace stack,
        Func<Task<T>> body,
        StepRunOptions options,
        ActiveGroup? group
    )
    {
        var source = _projectRoot is null ? null : Source.Locate(stack, _projectRoot);
        var call = new HeldCall
        {
            Kind = kind,
            Api = api,
            Label = label,
            Stack = stack,
            Options = options,
            Group = group,
            Cancel = new CancellationTokenSource(),
        };
        int number;
        lock (_gate)
        {
            _held.Add(call);
            number = _opened + _held.Count;
        }

        var promise = HeldAsync();
        call.Promise = promise;
        RunsInside(group, promise);
        return promise;

        async Task<T> HeldAsync()
        {
            try
            {
                await _hold!
                    .Ask(new StepHoldRequest(StepHoldKind.Step, number, api, label, source), call.Cancel.Token)
                    .ConfigureAwait(false);
                // Released in the same turn the body abandoned it: it must not run.
                call.Cancel.Token.ThrowIfCancellationRequested();
            }
            catch (Exception cause)
            {
                // Only `AbandonRunning` cancels a call: its failure is recorded, so whatever wrapped the call must not reach the worker as a stray.
                if (call.Cancel.IsCancellationRequested)
                {
                    AbandonedWork.MarkRejection(cause);
                }

                throw;
            }
            finally
            {
                lock (_gate)
                {
                    _held.Remove(call);
                }
            }

            return await Start(kind, api, label, stack, body, options, group).ConfigureAwait(false);
        }
    }

    /// <summary>A step call waiting at its hold, kept so a body that returns without awaiting it still fails as <c>STEP_NOT_AWAITED</c>. Upstream's <c>HeldCall</c>.</summary>
    private sealed class HeldCall
    {
        public required StepKind Kind { get; init; }

        public required string Api { get; init; }

        public required string Label { get; init; }

        public required StackTrace Stack { get; init; }

        public required StepRunOptions Options { get; init; }

        public required ActiveGroup? Group { get; init; }

        public required CancellationTokenSource Cancel { get; init; }

        public Task? Promise { get; set; }
    }

    /// <summary>A pause waiting at the hold. If the body returns without awaiting it, the test fails with <c>STEP_NOT_AWAITED</c>. Upstream's <c>HeldPause</c>.</summary>
    private sealed class HeldPause
    {
        /// <summary>The <c>Owner</c> the pause was started by.</summary>
        public required string Owner { get; init; }

        public required StackTrace Stack { get; init; }

        public required CancellationTokenSource Cancel { get; init; }

        public Task? Promise { get; set; }
    }

    /// <summary>
    /// Runs <paramref name="body"/> as one step the test names (<c>Step</c>). The steps <paramref name="body"/> starts are recorded as they would be
    /// outside it, each with this step as its <see cref="StepRecord.Parent"/>, so the group itself is never held and verifies nothing. It fails with
    /// what <paramref name="body"/> throws, keeping the error only when no step inside it already did. Upstream's <c>group</c>.
    /// </summary>
    public Task<T> GroupAsync<T>(string rawTitle, Func<Task<T>> body, StepGroupOptions? options = null)
    {
        options ??= new StepGroupOptions();
        if (RefuseInAbortedRead<T>() is { } refused)
        {
            return refused;
        }

        var stack = new StackTrace(1, fNeedFileInfo: true);
        var signal = ReadSignal();
        var enclosing = EnclosingGroup();
        var record = Open(
            StepKind.Step,
            StepApis.TestStepApi,
            RedactText(rawTitle),
            stack,
            new StepRunOptions(),
            enclosing
        );
        var group = new ActiveGroup(record, enclosing);
        var task = ExecuteGroupAsync(group, body, options, signal);
        lock (_gate)
        {
            if (_running.Contains(record.Id))
            {
                _pending[record.Id] = task;
            }
        }

        RunsInside(enclosing, task);
        return task;
    }

    /// <inheritdoc cref="GroupAsync{T}(string, Func{Task{T}}, StepGroupOptions?)"/>
    public Task GroupAsync(string rawTitle, Func<Task> body, StepGroupOptions? options = null) =>
        GroupAsync(
            rawTitle,
            async () =>
            {
                await body().ConfigureAwait(false);
                return true;
            },
            options
        );

    /// <summary>The running phase's signal now (upstream's <c>budget.signal</c>), which a fixture call reads before it starts its code.</summary>
    internal CancellationToken PhaseSignal => ReadSignal();

    // The running phase's signal. A phase that ended for a reason of its own (a closed session) has no signal to give: it reads as cancelled, and the step the
    // body starts fails with that reason when it reads the signal itself, recorded as cancelled (upstream's closed-session signal is an aborted one).
    private CancellationToken ReadSignal()
    {
        try
        {
            return _signal?.Invoke() ?? default;
        }
        catch (E2EException) when (_closeReason is not null)
        {
            return new CancellationToken(canceled: true);
        }
    }

    // The rejection of a step called in an expect.poll read or a toPass block that already ended, or null when the step may start. A hook or test may
    // set a provider key after the session opened, so a step that starts takes them in before its label is redacted. Upstream's refuseInAbortedRead.
    private Task<T>? RefuseInAbortedRead<T>()
    {
        if (PollScopes.PollReadSignal() is { IsCancellationRequested: true } reading)
        {
            var error = new TestException(ErrorSerializer.Cancelled, "operation cancelled");
            AbandonedWork.MarkRejection(error);
            return Task.FromException<T>(error);
        }

        Secrecy.RegisterProviderKeys();
        return null;
    }

    private Task<T> RunLeftRunning<T>(Func<Task<T>> body, CancellationToken cut)
    {
        var work = body();
        Observe(work);
        Exception? reason;
        lock (_gate)
        {
            reason = _closeReason;
        }

        reason ??= ReadReason();
        return reason is null ? Task.FromCanceled<T>(cut) : Task.FromException<T>(reason);
    }

    private async Task<T> ExecuteGroupAsync<T>(
        ActiveGroup group,
        Func<Task<T>> body,
        StepGroupOptions options,
        CancellationToken signal
    )
    {
        var record = group.Record;
        var started = Stopwatch.GetTimestamp();
        try
        {
            // The change stays with this call and what it starts: the caller's own context is restored when the call yields.
            _groups.Value = group;
            return await CutGroupAsync(group, body(), signal, options.Signal).ConfigureAwait(false);
        }
        catch (Exception thrown)
        {
            // The body may have set a provider key since the step started, and quote it in what it threw.
            Secrecy.RegisterProviderKeys();
            var cause = NamedFailure(record, thrown);
            if (PollScopes.PollReadSignal() is { IsCancellationRequested: true })
            {
                AbandonedWork.MarkRejection(thrown);
            }

            if (IsAbandoned(record))
            {
                AbandonedWork.MarkRejection(cause);
                if (ReferenceEquals(cause, thrown))
                {
                    throw;
                }

                ExceptionDispatchInfo.Throw(cause);
            }

            if (options.PassesThrough?.Invoke(thrown) != true)
            {
                var recorded = Recorded(cause);
                record.Status = FailedStatus(recorded);
                bool again;
                lock (_gate)
                {
                    again = group.Rethrown.Contains(thrown);
                }

                if (!again)
                {
                    record.Error = ErrorSerializer.Serialize(
                        recorded,
                        _projectRoot,
                        _redact,
                        IsNamed(record, cause) ? record.Source : null
                    );
                }
            }

            Rethrown(group.Group, thrown);
            if (!ReferenceEquals(cause, thrown))
            {
                Rethrown(group.Group, cause);
                ExceptionDispatchInfo.Throw(cause);
            }

            throw;
        }
        finally
        {
            bool wasAbandoned;
            lock (_gate)
            {
                _running.Remove(record.Id);
                _owners.Remove(record.Id);
                _stacks.Remove(record.Id);
                _pending.Remove(record.Id);
                _reading.Remove(record.Id);
                _named.Remove(record.Id);
                _cutsOnClose.Remove(record.Id);
                wasAbandoned = _abandoned.Remove(record.Id);
            }

            // An abandoned step reported its end when the body returned; what it did since is not the test's.
            if (!wasAbandoned)
            {
                record.DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                PublishEnd(record);
            }
        }
    }

    // Waits for the group's work, or cuts it once the recorder's cancellation or the running phase's signal has fired and the calls running inside
    // the group have ended. Their engine calls are cut by the same abort, and each keeps its own outcome: a group that ended first would leave them
    // running past the body, to be recorded as not awaited. A group that waited for such a call does not record the cancellation again.
    private async Task<T> CutGroupAsync<T>(
        ActiveGroup group,
        Task<T> work,
        CancellationToken signal,
        CancellationToken also
    )
    {
        TaskCompletionSource<Exception>? closed;
        lock (_gate)
        {
            _cutsOnClose.TryGetValue(group.Record.Id, out closed);
        }

        if (!_cancellation.CanBeCanceled && !signal.CanBeCanceled && !also.CanBeCanceled && closed is null)
        {
            return await work.ConfigureAwait(false);
        }

        var cancelled = new TestException(ErrorSerializer.Cancelled, group.Record.Api + " cancelled");
        var cut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cutting = 0;
        void Cut()
        {
            if (Interlocked.Exchange(ref cutting, 1) == 0)
            {
                _ = CutAfterCallsInsideAsync(group, cancelled, cut);
            }
        }

        using var own = _cancellation.Register(Cut);
        using var session = signal.Register(Cut);
        using var phase = also.Register(Cut);
        var first = await Task.WhenAny(work, cut.Task, closed?.Task ?? cut.Task).ConfigureAwait(false);
        if (first == work)
        {
            return await work.ConfigureAwait(false);
        }

        Observe(work);
        throw closed is { Task.IsCompletedSuccessfully: true } ? await closed.Task.ConfigureAwait(false) : cancelled;
    }

    private async Task CutAfterCallsInsideAsync(ActiveGroup group, Exception cancelled, TaskCompletionSource cut)
    {
        Rethrown(group, cancelled, onlyWhenInside: true);

        // A body may answer a cut call by starting another.
        while (true)
        {
            Task[] inside;
            lock (_gate)
            {
                inside = [.. group.Inside];
            }

            if (inside.Length == 0)
            {
                // .NET-only: the body's own continuation after the call it awaited can run after this one (on a synchronization context, or a
                // pool thread that is busy), where upstream's microtask order puts it first. Give it a moment, so a call it starts in answer to the
                // cut is seen. Only a cut group waits.
                await Task.Delay(20).ConfigureAwait(false);
                lock (_gate)
                {
                    if (group.Inside.Count == 0)
                    {
                        break;
                    }
                }

                continue;
            }

            await Task.WhenAll(inside).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        cut.TrySetResult();
    }

    // Keeps what a step inside the group threw, so the group does not record that error again.
    private void Rethrown(ActiveGroup? group, object thrown, bool onlyWhenInside = false)
    {
        if (group is null)
        {
            return;
        }

        lock (_gate)
        {
            if (!onlyWhenInside || group.Inside.Count > 0)
            {
                group.Rethrown.Add(thrown);
            }
        }
    }

    // Keeps `call` among what runs inside `group` until it settles.
    private void RunsInside(ActiveGroup? group, Task call)
    {
        if (group is null)
        {
            return;
        }

        lock (_gate)
        {
            group.Inside.Add(call);
        }

        _ = call.ContinueWith(
            finished =>
            {
                lock (_gate)
                {
                    group.Inside.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    // The innermost Step still running that this call is inside; one that ended is no parent to work it left behind.
    private ActiveGroup? EnclosingGroup()
    {
        for (var group = _groups.Value; group is not null; group = group.Group)
        {
            lock (_gate)
            {
                if (_running.Contains(group.Record.Id) && !_abandoned.Contains(group.Record.Id))
                {
                    return group;
                }
            }
        }

        return null;
    }

    /// <summary>Names what times the running phase out, until the returned registration is disposed. One at a time: a phase has one timeout (upstream's <c>timedBy</c>).</summary>
    public IDisposable TimedBy(IPhaseTimeout timeout)
    {
        Volatile.Write(ref _phaseTimeout, timeout);
        return new Untimed(this, timeout);
    }

    internal void Untime(IPhaseTimeout timeout) => Interlocked.CompareExchange(ref _phaseTimeout, null, timeout);

    // How a step that threw ended. A blocked verdict is a distinct outcome, not a product failure: the step's error names what stood in the way.
    // A call the test's own timeout cut ends cancelled with the code CANCELLED; the timeout is the test's verdict, not the call's (upstream aborts the
    // calls with a plain abort and rejects the test with TestTimeoutError).
    private Exception Recorded(Exception cause) =>
        (_reason?.Invoke() ?? Volatile.Read(ref _timedOutWith)) is { } timedOut && ReferenceEquals(timedOut, cause)
            ? new TestException(ErrorSerializer.Cancelled, "operation cancelled")
            : cause;

    // The error the test's own timeout aborts with, remembered when a step first reads it: the running phase moves on to a teardown's budget, which has no such
    // reason, before a step it cut has recorded its end.
    private Exception? ReadReason()
    {
        var reason = _reason?.Invoke();
        if (reason is not null)
        {
            Volatile.Write(ref _timedOutWith, reason);
        }

        return reason;
    }

    private static StepStatus FailedStatus(Exception cause) =>
        string.Equals(ErrorSerializer.Classify(cause).Code, ErrorSerializer.Cancelled, StringComparison.Ordinal)
            ? StepStatus.Cancelled
        : cause is AgentException { Blocked: true } ? StepStatus.Blocked
        : StepStatus.Failed;

    // Upstream's modelFailure (run/steps.ts): a failed model call, rebuilt as this copy's own agent error with its code, blocked flag, and
    // screenshot path redacted, and no cause. The provider SDK's error fields are not reachable by redaction, and a provider may quote the key
    // back in them. Every other error is left to the caller. .NET-only: there is one copy of the assembly, so there is no foreign brand;
    // AgentException is the only agent error. The rebuilt error carries no stack: a .NET exception gets the runtime's when thrown.
    internal Exception? ModelFailure(Exception cause)
    {
        if (
            cause is not AgentException agent
            || agent.Code is not ("MODEL_PROVIDER_FAILED" or "CONTEXT_OVERFLOW" or "MODEL_OUTPUT_INVALID")
        )
        {
            return null;
        }

        var redact = _redact ?? Secrecy.Redact;
        return new AgentException(agent.Code, redact(agent.Explanation), agent.Blocked)
        {
            Screenshot = agent.Screenshot is null ? null : redact(agent.Screenshot),
        };
    }

    /// <summary>Records the step as started now and runs its body (upstream's <c>start</c>); <paramref name="group"/> is the <c>Step</c> it runs inside.</summary>
    private Task<T> Start<T>(
        StepKind kind,
        string api,
        string label,
        StackTrace stack,
        Func<Task<T>> body,
        StepRunOptions options,
        ActiveGroup? group
    )
    {
        // The signal is read once, before the step registers for close: a session that closes after that has its named error win in CutAsync.
        var signal = ReadSignal();
        // A step inside an `expect.poll` read or a `toPass` block is cut when that read or try is (upstream's `cutSignal(readSignal())`).
        var reading = PollScopes.PollReadSignal() ?? default;
        var record = Open(kind, api, label, stack, options, group);
        if (reading.CanBeCanceled)
        {
            lock (_gate)
            {
                _reading[record.Id] = reading;
            }
        }

        var task = ExecuteAsync(record, body, options, signal, reading, group);
        RunsInside(group, task);
        lock (_gate)
        {
            // A step that settled already has nothing to observe.
            if (_running.Contains(record.Id))
            {
                _pending[record.Id] = task;
            }
        }

        return task;
    }

    /// <summary>Mints a step's record as started now and tells reporters (upstream's <c>open</c>).</summary>
    private StepRecord Open(
        StepKind kind,
        string api,
        string label,
        StackTrace stack,
        StepRunOptions options,
        ActiveGroup? group
    )
    {
        var source = _projectRoot is null ? null : Source.Locate(stack, _projectRoot);
        var phase = Phase ?? StepHooks.PhaseOf(stack);
        StepRecord record;
        lock (_gate)
        {
            record = File(kind, api, label, null, source, options.Agent, phase, group?.Record.Index);

            // Only a finished step is dropped, and only from the front, so a long-running one keeps its record.
            while (
                _retainSteps is { } retain
                && _steps.Count > retain
                && !ReferenceEquals(_steps[0], record)
                && !_running.Contains(_steps[0].Id)
            )
            {
                _steps.RemoveAt(0);
            }

            _running.Add(record.Id);
            _owners[record.Id] = Owner;
            _stacks[record.Id] = stack;
            if (options.Verifies)
            {
                _verifies.Add(record.Id);
            }

            _cutsOnClose[record.Id] = new TaskCompletionSource<Exception>(
                TaskCreationOptions.RunContinuationsAsynchronously
            );
        }

        Publish(
            record,
            new StepProgress
            {
                Phase = StepProgressPhase.Start,
                Api = api,
                Kind = kind,
                Label = label,
                Source = record.Source,
            }
        );
        FileEarlyNavigations(record);
        FileEarlyNetwork(record);
        return record;
    }

    /// <inheritdoc cref="RunAsync{T}(StepKind, string, string, Func{Task{T}}, StepRunOptions?)"/>
    public Task RunAsync(StepKind kind, string api, string rawLabel, Func<Task> body, StepRunOptions? options = null) =>
        RunAsync(
            kind,
            api,
            rawLabel,
            async () =>
            {
                await body().ConfigureAwait(false);
                return true;
            },
            options
        );

    // The step recorder fills in the status after the body settles, including cancellation.
    private static AiTraceVerdict AiTraceVerdictOf(StepRecord record) =>
        new(
            record.Status switch
            {
                StepStatus.Passed => "passed",
                StepStatus.Failed => "failed",
                StepStatus.Blocked => "blocked",
                StepStatus.TimedOut => "timed-out",
                _ => "cancelled",
            },
            record.Error?.Code,
            record.Error?.Message
        );

    private async Task<T> ExecuteAsync<T>(
        StepRecord record,
        Func<Task<T>> body,
        StepRunOptions options,
        CancellationToken signal,
        CancellationToken reading,
        ActiveGroup? group
    )
    {
        var started = Stopwatch.GetTimestamp();
        AiTraceActiveScope? stepTrace = null;
        try
        {
            // The change stays with this call and what it starts: the caller's own context is restored when the call yields.
            _scope.Value = record;
            // Model calls made inside the body are attributed to this step.
            var work = _aiTrace?.Invoke(options.Agent) is { } attempt
                ? AiTraceScopes.WithAiTraceScope(attempt, () =>
                    AiTraceScopes.WithAiTraceStep(
                        record.Api,
                        record.Label,
                        body,
                        () => AiTraceVerdictOf(record),
                        scope => stepTrace = scope
                    )
                )
                : body();
            var result = await CutAsync(work, record, signal, reading).ConfigureAwait(false);
            if (IsAbandoned(record))
            {
                return result;
            }

            record.DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            TraceStep? completion;
            lock (_gate)
            {
                _completions.Remove(record.Id, out completion);
            }

            if (completion is not null)
            {
                var report = _report ?? this;
                completion.FirstCheck = report.Opened;
                completion.CompletionOrder = report.CompleteAgentStep();
            }

            if (options.Verifies)
            {
                MarkVerified(record.Index);
            }

            return result;
        }
        catch (Exception thrown)
        {
            // A step the runner cut is over for the trace too, whatever its detached body does next.
            stepTrace?.EndMs ??= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Secrecy.RegisterProviderKeys();
            // A step that failed on its own keeps that failure: only the cancellation a close caused is replaced by the name.
            var cause = NamedFailure(record, thrown);
            var failure = ModelFailure(cause);
            if (IsAbandoned(record))
            {
                var rejection = failure ?? cause;
                AbandonedWork.MarkRejection(rejection);
                if (ReferenceEquals(rejection, thrown))
                {
                    throw;
                }

                ExceptionDispatchInfo.Throw(rejection);
            }

            // A failed step never completes, so its tracker is dropped: the failure settles its recording by the step's index.
            lock (_gate)
            {
                _completions.Remove(record.Id);
            }

            record.DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            FreezeAtStep(record.Index);

            // A blocked verdict is a distinct outcome, not a product failure: the step's error names what stood in the way, and the report says so.
            var recorded = Recorded(cause);

            // A step that fails as its phase's deadline arrives lost to the deadline: it is cut, as the timeout cuts a step still running.
            Exception? cut = null;
            if (
                !string.Equals(
                    ErrorSerializer.Classify(recorded).Code,
                    ErrorSerializer.Cancelled,
                    StringComparison.Ordinal
                )
                && !(_reason?.Invoke() is { } already && ReferenceEquals(already, cause))
                && Volatile.Read(ref _phaseTimeout)?.TimeOutIfDue() == true
            )
            {
                // A cancellation over what the step failed with: the timeout is the test's verdict, not the call's.
                cut = new InfrastructureException(ErrorSerializer.Cancelled, "operation cancelled", failure ?? cause);
                recorded = cut;
            }

            record.Status = FailedStatus(recorded);
            // The try that started the step gave up on it: whoever never awaited it must not have the failure charged to a later test.
            if (reading.IsCancellationRequested && record.Status == StepStatus.Cancelled)
            {
                AbandonedWork.MarkRejection(thrown);
            }

            record.Error = ErrorSerializer.Serialize(
                recorded,
                _projectRoot,
                _redact,
                IsNamed(record, cause) ? record.Source : null
            );
            if (cut is not null)
            {
                // A cut is built here, so it is copied as any other error a program with no report around it reads.
                var onward =
                    _redactThrown && _redact is not null && cut is E2EException
                        ? OpeningRedaction.RedactedCopy(cut, _redact)
                        : cut;
                Rethrown(group, onward);
                ExceptionDispatchInfo.Throw(onward);
            }

            if (failure is not null)
            {
                Rethrown(group, failure);
                ExceptionDispatchInfo.Throw(failure);
            }

            if (!ReferenceEquals(cause, thrown))
            {
                Rethrown(group, cause);
                ExceptionDispatchInfo.Throw(cause);
            }

            if (!_redactThrown || _redact is null || record.Status == StepStatus.Cancelled)
            {
                Rethrown(group, thrown);
                throw;
            }

            // A cancellation stays one; any other error is rebuilt from its sanitized fields, classified, with its text redacted and without its cause.
            if (cause is OperationCanceledException)
            {
                Rethrown(group, thrown);
                throw;
            }

            var safe = OpeningRedaction.RedactedCopy(cause, _redact);
            Rethrown(group, safe);
            ExceptionDispatchInfo.Throw(safe);
            throw safe;
        }
        finally
        {
            bool wasAbandoned;
            lock (_gate)
            {
                _running.Remove(record.Id);
                _owners.Remove(record.Id);
                _stacks.Remove(record.Id);
                _pending.Remove(record.Id);
                _reading.Remove(record.Id);
                _named.Remove(record.Id);
                _cutsOnClose.Remove(record.Id);
                _completions.Remove(record.Id);

                // An abandoned step reported its end when the body returned; what it did since is not the test's.
                wasAbandoned = _abandoned.Remove(record.Id);
                if (wasAbandoned)
                {
                    _seenScreens.Remove(record.Id);
                }
            }

            if (!wasAbandoned)
            {
                SettleScreen(record);
                PublishEnd(record);
            }
        }
    }

    /// <summary>Window reads leave no step record, but their failures still reach the caller. Upstream's <c>unrecorded</c>.</summary>
    public async Task<T> UnrecordedAsync<T>(Func<Task<T>> read)
    {
        try
        {
            return await read().ConfigureAwait(false);
        }
        catch (Exception cause) when (_redactThrown && _redact is not null && cause is not OperationCanceledException)
        {
            Secrecy.RegisterProviderKeys();
            throw OpeningRedaction.RedactedCopy(cause, _redact);
        }
    }

    // Waits for the step's work, or cuts it when the recorder's cancellation fires: the step fails and its body is abandoned.
    private async Task<T> CutAsync<T>(
        Task<T> work,
        StepRecord record,
        CancellationToken signal,
        CancellationToken reading
    )
    {
        TaskCompletionSource<Exception>? closed;
        lock (_gate)
        {
            _cutsOnClose.TryGetValue(record.Id, out closed);
        }

        // Either the recorder's own cancellation or the signal its session gives it cuts the step (upstream's `this.signal`, which `execute` races the work against).
        if (!_cancellation.CanBeCanceled && !signal.CanBeCanceled && !reading.CanBeCanceled && closed is null)
        {
            return await work.ConfigureAwait(false);
        }

        var cut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var own = _cancellation.Register(() => cut.TrySetResult());
        using var session = signal.Register(() => cut.TrySetResult());
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var read = reading.Register(() => aborted.TrySetResult());
        // A step called after the cut fails with it however fast its work ended, as upstream's `withAbort` over an aborted signal does.
        var cutAtCall = signal.IsCancellationRequested;
        var first = cutAtCall
            ? cut.Task
            : await Task.WhenAny(work, cut.Task, aborted.Task, closed?.Task ?? cut.Task).ConfigureAwait(false);
        if (first == work)
        {
            return await work.ConfigureAwait(false);
        }

        Observe(work);

        // A close names the step and cuts it, though its work never looks at the cancellation.
        if (closed is { Task.IsCompletedSuccessfully: true })
        {
            throw await closed.Task.ConfigureAwait(false);
        }

        // A step called after a close cut the signal fails with the close's own reason, as upstream's signal carries it.
        Exception? reason = null;
        if (cutAtCall)
        {
            lock (_gate)
            {
                reason = _closeReason;
            }
        }

        // A caller's own cancel before the call surfaces as cancellation, as it did when such a step was refused.
        if (cutAtCall && (reason ?? ReadReason()) is null)
        {
            throw new OperationCanceledException(signal);
        }

        throw reason ?? ReadReason() ?? new TestException(ErrorSerializer.Cancelled, record.Api + " cancelled");
    }

    /// <summary>
    /// .NET-only: waits, for at most <paramref name="limit"/>, for the steps <see cref="NameRunning"/> named to end. A step the cancellation reached is cut a moment
    /// later (<c>CutAfterCallsInsideAsync</c>), where upstream's microtask order ends it first; a close that read <see cref="AbandonRunning"/> in between
    /// would record a step the timeout cut as not awaited. With <paramref name="named"/> false it waits for every running step: the owner of a test
    /// whose own timeout fired, whose steps the timeout's signal cut. Never throws what a step threw.
    /// </summary>
    public async Task WaitForRunningAsync(TimeSpan limit, bool named = true)
    {
        // A step is running from `Open`, but its task is registered a moment later, on the thread that called it: under load that thread can be
        // preempted in between, and a step with no task yet would be skipped and then recorded as not awaited. Wait (bounded) for the task to appear.
        var registration = Stopwatch.StartNew();
        var tasks = new HashSet<Task>();
        while (true)
        {
            var unregistered = false;
            lock (_gate)
            {
                var running = _steps.Where(step =>
                    _running.Contains(step.Id) && (!named || _named.ContainsKey(step.Id))
                );
                foreach (var step in running)
                {
                    if (_pending.TryGetValue(step.Id, out var pending))
                    {
                        tasks.Add(pending);
                    }
                    else
                    {
                        unregistered = true;
                    }
                }
            }

            if (!unregistered || registration.Elapsed >= limit)
            {
                break;
            }

            await Task.Delay(1).ConfigureAwait(false);
        }

        if (tasks.Count == 0)
        {
            return;
        }

        async Task AllEndedAsync() => await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // The registration wait and this one share the limit.
        TimeSpan Left()
        {
            // Read the clock once: two reads can straddle the limit and go negative, which Task.Delay turns into an infinite wait or a throw.
            var remaining = limit - registration.Elapsed;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        using var bound = new CancellationTokenSource();
        var ended = AllEndedAsync();
        if (await Task.WhenAny(ended, Task.Delay(Left(), bound.Token)).ConfigureAwait(false) == ended)
        {
            await bound.CancelAsync().ConfigureAwait(false);
        }
    }

    // .NET-only: a step whose read or try was given up on is cancelled already, though the continuation that records it may not have run yet:
    // upstream's microtask order runs it first. It is recorded as cancelled here, so it is not told as not awaited.
    private void CancelAbortedReads()
    {
        List<StepRecord> aborted;
        lock (_gate)
        {
            aborted =
            [
                .. _steps.Where(step =>
                    _running.Contains(step.Id)
                    && !_abandoned.Contains(step.Id)
                    && _reading.TryGetValue(step.Id, out var reading)
                    && reading.IsCancellationRequested
                ),
            ];
        }

        foreach (var step in aborted)
        {
            var error = new TestException(ErrorSerializer.Cancelled, step.Api + " cancelled");
            Task? task;
            lock (_gate)
            {
                _abandoned.Add(step.Id);
                _pending.TryGetValue(step.Id, out task);
                if (task is not null)
                {
                    _abandonedTasks.Add(task);
                }
            }

            step.Status = StepStatus.Cancelled;
            step.DurationMs = (long)Math.Max(0, (DateTimeOffset.UtcNow - step.StartedAt).TotalMilliseconds);
            step.Error = ErrorSerializer.Serialize(error, _projectRoot, _redact);
            if (task is not null)
            {
                Observe(task);
            }

            PublishEnd(step);
        }
    }

    /// <summary>
    /// Fails every step still running once the test body has settled, and returns the error that names them, or null when every step
    /// was awaited. Each such step is recorded as failed at the line it was called on, its later outcome is dropped, and its failure
    /// is observed here: a step the body abandoned must not take the process down as an unobserved task exception.
    /// </summary>
    public TestException? AbandonRunning()
    {
        CancelAbortedReads();

        List<HeldCall> held;
        List<HeldPause> pauses;
        lock (_gate)
        {
            held = [.. _held];
            _held.Clear();
            pauses = [.. _pauses];
            _pauses.Clear();
        }

        // A step still held never ran: it is recorded here, at its call, so it fails like one the body left running, and its hold is let go.
        var heldRecords = new List<StepRecord>();
        foreach (var call in held)
        {
            call.Cancel.Cancel();
            var record = Open(call.Kind, call.Api, call.Label, call.Stack, call.Options, call.Group);
            if (call.Promise is not null)
            {
                lock (_gate)
                {
                    _pending[record.Id] = call.Promise;
                }
            }

            heldRecords.Add(record);
        }

        // A pause doesn't record a step, so it's cancelled here.
        foreach (var pause in pauses)
        {
            pause.Cancel.Cancel();
            if (pause.Promise is not null)
            {
                lock (_gate)
                {
                    _abandonedTasks.Add(pause.Promise);
                }
            }
        }

        List<StepRecord> running;
        lock (_gate)
        {
            running = [.. _steps.Where(step => _running.Contains(step.Id) && !_abandoned.Contains(step.Id))];
        }

        var count = running.Count + pauses.Count;
        TestException? first = null;
        if (pauses.Count > 0)
        {
            var pause = pauses[0];
            var more = count > 1 ? " and " + (count - 1).ToString(CultureInfo.InvariantCulture) + " more" : "";
            first = new TestException(
                "STEP_NOT_AWAITED",
                TextRules.WithHint(
                    $"{pause.Owner} returned before screen.pause(){more} finished",
                    "put `await` in front of screen.pause()"
                )
            );
            AbandonedWork.RelocateStack(first, pause.Stack);
        }
        foreach (var step in running)
        {
            var more =
                first is null && count > 1
                    ? " and " + (count - 1).ToString(CultureInfo.InvariantCulture) + " more"
                    : "";
            string owner;
            lock (_gate)
            {
                owner = _owners.GetValueOrDefault(step.Id) ?? Owner;
            }

            var error = new TestException(
                "STEP_NOT_AWAITED",
                TextRules.WithHint(
                    owner + " returned before " + CallName(step) + more + " finished",
                    step.Kind == StepKind.Step
                        ? "put `await` in front of Step(); a fixture can't call use() inside one"
                        : "put `await` in front of every step call"
                )
            );
            first ??= error;
            Task? task;
            lock (_gate)
            {
                AbandonedWork.RelocateStack(error, _stacks.GetValueOrDefault(step.Id));
                _abandoned.Add(step.Id);
                _pending.TryGetValue(step.Id, out task);
                if (task is not null)
                {
                    _abandonedTasks.Add(task);
                }
            }

            step.Status = StepStatus.Failed;
            step.DurationMs = (long)Math.Max(0, (DateTimeOffset.UtcNow - step.StartedAt).TotalMilliseconds);

            // The line the step was called on stands in for the frames of the failure, which the runner raises from its own.
            step.Error = ErrorSerializer.Serialize(error, _projectRoot, _redact, step.Source);
            if (task is not null)
            {
                Observe(task);
            }

            PublishEnd(step);
        }

        // No body runs for a held step, so nothing else ends what it started.
        lock (_gate)
        {
            foreach (var record in heldRecords)
            {
                _running.Remove(record.Id);
                _owners.Remove(record.Id);
                _stacks.Remove(record.Id);
                _pending.Remove(record.Id);
                _reading.Remove(record.Id);
                _named.Remove(record.Id);
                _cutsOnClose.Remove(record.Id);
            }
        }

        return first;
    }

    /// <summary>
    /// Names every step still running in the error it fails with once the cancellation the session's close causes reaches it: what
    /// <paramref name="error"/> builds for the call, whose argument is the step's api and, when it has one, its quoted label. Call it right before
    /// that cancellation. <paramref name="reason"/> is what the close aborts with: a step started after it fails with the reason itself, and when
    /// another abort reached the signal first, no step is named and each keeps its failure. Unlike <see cref="AbandonRunning"/>, nothing is recorded as not awaited and no rejection is observed: a program closes a
    /// session to cancel what runs on it, and the calls it cut are its own to handle. Upstream's <c>nameRunning</c>.
    /// </summary>
    public void NameRunning(Exception reason, Func<string, Exception> error)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(error);
        List<StepRecord> running;
        lock (_gate)
        {
            if (_signal?.Invoke().IsCancellationRequested == true)
            {
                return;
            }

            _closeReason = reason;
            running = [.. _steps.Where(step => _running.Contains(step.Id))];
        }

        foreach (var step in running)
        {
            var named = error(CallName(step));
            TaskCompletionSource<Exception>? cut;
            lock (_gate)
            {
                _named[step.Id] = named;
                _cutsOnClose.TryGetValue(step.Id, out cut);
            }

            cut?.TrySetResult(named);
        }
    }

    /// <summary>Completes once every abandoned step has settled, however it did; the caller bounds the wait.</summary>
    public async Task SettleAbandonedAsync()
    {
        Task[] tasks;
        lock (_gate)
        {
            tasks = [.. _abandonedTasks];
        }

        await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>
    /// Attaches an artifact ID to the running step, or to the most recent step when none is running. The running step wins so a step
    /// that ran a nested step (a fixture call that clicked a link, say) still owns what it produced.
    /// </summary>
    public void AttachArtifact(string artifactId)
    {
        // Cleanup outside a scope may attach to the last step. Work inherited from a closed scope must never attach to a newer step.
        lock (_gate)
        {
            var target = _scope.Value is null ? LastOwnLocked() : CurrentLocked();
            target?.Artifacts.Add(artifactId);
        }
    }

    /// <summary>The id of the step <see cref="AttachArtifact"/> would attach to, which a store is told produced the artifact; null when there is none.</summary>
    public string? ArtifactStepId() => CaptureAttachment().StepId;

    /// <summary>
    /// Captures the step that owns an artifact right now, so an asynchronous write (such as a streamed download) still attaches to
    /// the step that triggered it after that step returns. Cleanup outside a scope may attach to the last step. Work inherited from a
    /// closed scope must never attach to a newer step. Upstream's <c>captureAttachment</c>.
    /// </summary>
    public CapturedAttachment CaptureAttachment()
    {
        lock (_gate)
        {
            var target = _scope.Value is null ? LastOwnLocked() : CurrentLocked();
            return new CapturedAttachment(target?.Id, artifactId =>
            {
                lock (_gate)
                {
                    target?.Artifacts.Add(artifactId);
                }
            });
        }
    }

    /// <summary>Records one child event of the running step.</summary>
    public void RecordEvent(StepEvent stepEvent)
    {
        if (Current() is not { } current)
        {
            return;
        }

        if (stepEvent.Network is { } network)
        {
            var safeUrl = AppLogRoute.NetworkUrlLabel(RedactText(network.Url)).Trim();
            if (safeUrl.Length == 0)
            {
                return;
            }

            Push(
                current,
                safeUrl == network.Url ? stepEvent : stepEvent with { Network = network with { Url = safeUrl } }
            );
            return;
        }

        Push(current, stepEvent);
    }

    /// <summary>
    /// Keeps one thing the app did on its own, with the step running in this async context, else the step that started last: an
    /// engine reports from its own event callbacks, outside any step's context, so a request that fails after a tap resolved lands
    /// with the tap. A log line goes to the attempt's app log (<see cref="AppLog"/>), within <see cref="AppLogLimits"/>; where the
    /// app went and each request it made are events of a step, and one before the first step waits for it. A request goes with the
    /// step running when it started.
    /// </summary>
    public void RecordAppEvent(AppEvent appEvent, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(appEvent);
        var when = at ?? DateTimeOffset.UtcNow;
        StepRecord? target;
        lock (_gate)
        {
            target = CurrentLocked() ?? LastOwnLocked();
            if (appEvent is AppEvent.Navigation waiting && target is null)
            {
                // A step takes no more events than this, so no more wait for one.
                if (_earlyNavigations.Count < _maxEventsPerStep)
                {
                    _earlyNavigations.Add((waiting.Line, when));
                }

                return;
            }
        }

        switch (appEvent)
        {
            case AppEvent.Navigation went:
                FileNavigation(target!, went.Line, when);
                break;
            case AppEvent.Network { Request: var request }:
                RecordNetwork(request, target, when);
                break;
            case AppEvent.Log { Entry: var entry }:
                PushAppLog(entry, when, target);
                break;
        }
    }

    private void RecordNetwork(AppNetworkEvent request, StepRecord? current, DateTimeOffset at)
    {
        var redactedUrl = RedactText(request.Url).Trim();
        var safeUrl = AppLogRoute.NetworkUrlLabel(redactedUrl).Trim();
        if (safeUrl.Length == 0)
        {
            return;
        }

        var urlCut = request.UrlCut || safeUrl != redactedUrl;
        var network =
            safeUrl == request.Url && urlCut == request.UrlCut
                ? request
                : request with
                {
                    Url = safeUrl,
                    UrlCut = urlCut,
                };
        var target = StepForTime(network.StartedAt) ?? current;
        if (network.IsErrorOrWarning)
        {
            var level = network.Error is not null || network.Status >= 500 ? AppLogLevel.Error : AppLogLevel.Warning;
            var line = NetworkLineOf(network);
            PushAppLog(new AppLogEntry(AppLogSource.Network, level, NetworkLineText(line)), at, target, line);
        }

        if (target is null)
        {
            lock (_gate)
            {
                if (_earlyNetwork.Count < NetworkLogLimits.PerStep * 2)
                {
                    _earlyNetwork.Add((network, at));
                }
                else if (network.IsErrorOrWarning)
                {
                    var oldestInfo = _earlyNetwork.FindIndex(held => !held.Network.IsErrorOrWarning);
                    if (oldestInfo >= 0)
                    {
                        _earlyNetwork.RemoveAt(oldestInfo);
                        _earlyNetwork.Add((network, at));
                    }
                }
            }

            return;
        }

        FileNetwork(target, network, at);
    }

    // Keeps one line of the app's own in app.Logs and in the trace's app log. Upstream's pushAppLog.
    private void PushAppLog(AppLogEntry entry, DateTimeOffset at, StepRecord? target, NetworkLine? networkLine = null)
    {
        AppLogs.Push(entry, at);
        // The report's app log has no debug level: debug entries are for app.Logs alone.
        if (entry.Level == AppLogLevel.Debug)
        {
            return;
        }

        // Redacted now, while a session beside this one still shares its secrets, and cut only to KeptAppLogChars until read.
        var line = TextRules.Normalize(entry.Text);
        var raw = entry is { Source: AppLogSource.Console, Location: { Url.Length: > 0 } place }
            ? $"{line} (at {place.Url}{(place.Line is { } number ? ":" + number.ToString(CultureInfo.InvariantCulture) : "")})"
            : line;
        Secrecy.RegisterProviderKeys();
        var text = TextRules.Bound(RedactText(raw), KeptAppLogChars);
        var info = entry.Level == AppLogLevel.Info;
        lock (_gate)
        {
            if (
                (info ? _loggedInfo : _loggedErrorsAndWarnings)
                >= (info ? AppLogLimits.Info : AppLogLimits.ErrorsAndWarnings)
            )
            {
                return;
            }

            if (info)
            {
                _loggedInfo++;
            }
            else
            {
                _loggedErrorsAndWarnings++;
            }

            var record = new AppLogRecord(entry.Source, entry.Level, text, at, target?.Index);
            if (networkLine is not null)
            {
                Root._networkLines.AddOrUpdate(record, networkLine);
            }

            _logged.Add(record);
        }
    }

    /// <summary>
    /// What the app logged this attempt, oldest first. Redacted again with what the attempt has learned since each line arrived, before it is
    /// cut, so no cut leaves the head of a secret behind.
    /// </summary>
    public IReadOnlyList<AppLogRecord> AppLog()
    {
        AppLogRecord[] logged;
        lock (_gate)
        {
            logged = [.. _logged];
        }

        Secrecy.RegisterProviderKeys();
        return
        [
            .. logged.Select(record =>
                record with
                {
                    Text = Root._networkLines.TryGetValue(record, out var line)
                        ? NetworkLineText(line)
                        : TextRules.Bound(RedactText(record.Text), MaxEventDetailChars),
                }
            ),
        ];
    }

    private void FileEarlyNavigations(StepRecord record)
    {
        List<(string Line, DateTimeOffset At)> waiting;
        lock (_gate)
        {
            waiting = [.. _earlyNavigations];
            _earlyNavigations.Clear();
        }

        foreach (var (line, at) in waiting)
        {
            FileNavigation(record, line, at);
        }
    }

    private void FileEarlyNetwork(StepRecord record)
    {
        List<(AppNetworkEvent Network, DateTimeOffset At)> waiting;
        lock (_gate)
        {
            waiting = [.. _earlyNetwork];
            _earlyNetwork.Clear();
        }

        foreach (var (network, at) in waiting)
        {
            FileNetwork(record, network, at);
        }
    }

    private void FileNavigation(StepRecord target, string line, DateTimeOffset at) =>
        Push(
            target,
            new StepEvent
            {
                Kind = StepEventKind.Navigation,
                StartedAt = at,
                Status = StepEventStatus.Passed,
                Detail = TextRules.Normalize(line),
            }
        );

    /// <summary>
    /// Tells reporters the trace cache has the running step (<c>true</c>), or has handed it to the model (<c>false</c>). Nothing is
    /// recorded: the step's cache detail says how the replay went. Outside a running step this does nothing.
    /// </summary>
    public void Replaying(bool active)
    {
        if (Current() is { } current)
        {
            Publish(
                current,
                new StepProgress
                {
                    Phase = StepProgressPhase.Replay,
                    Api = current.Api,
                    Active = active,
                }
            );
        }
    }

    /// <summary>
    /// Tells reporters what the running step waits on now; the phase's event later reports how it went. Nothing is recorded.
    /// Outside a running step this does nothing.
    /// </summary>
    public void Activity(StepActivity activity)
    {
        if (Current() is { } current)
        {
            Publish(
                current,
                new StepProgress
                {
                    Phase = StepProgressPhase.Activity,
                    Api = current.Api,
                    Activity = activity,
                }
            );
        }
    }

    /// <summary>Merges agent metrics, cache detail, and the judgment's explanation into the running step.</summary>
    public void AttachAgentDetails(StepAgentDetails details)
    {
        if (Current() is not { } current)
        {
            return;
        }

        // The step keeps the largest observation it read, whichever of the two carries it.
        var largest = Math.Max(current.Metrics?.ObservationBytes ?? 0, details.ObservationBytes ?? 0);
        current.Metrics =
            details.Metrics is { } metrics
                ? metrics with
                {
                    ObservationBytes = Math.Max(metrics.ObservationBytes, largest),
                }
            : details.ObservationBytes is null ? current.Metrics
            : (current.Metrics ?? new StepMetrics()) with { ObservationBytes = largest };
        if (details.Model is { } model)
        {
            lock (_gate)
            {
                var before = current.Model;
                MergeModel(
                    current,
                    model with
                    {
                        Provider = before?.Provider ?? model.Provider,
                        Model = before?.Model ?? model.Model,
                    },
                    Math.Max(1, before?.Calls ?? 0)
                );
            }
        }

        current.ObservationRevision = details.ObservationRevision ?? current.ObservationRevision;
        current.Cache = details.Cache ?? current.Cache;
        current.Turns = details.Turns ?? current.Turns;
        if (details.ObservationTruncated is { } truncated)
        {
            current.ObservationTruncated = truncated;
        }

        if (details.VisionInput is { } visionInput)
        {
            current.VisionInput = visionInput;
        }

        if (details.VisionDegraded is { } degraded)
        {
            current.VisionDegraded = degraded;
        }

        if (details.Explanation is not null)
        {
            current.Explanation = RedactText(details.Explanation);
        }
    }

    /// <summary>
    /// Counts one model call of the running step before the model is called (upstream's <c>consumeModelCall</c> of
    /// <c>agent/invocation.ts</c>), so a call that throws still leaves the adapter's provenance and its call count on the step.
    /// Outside a running step this does nothing.
    /// </summary>
    public void CountModelCall(StepModelInfo provenance)
    {
        lock (_gate)
        {
            if (CurrentLocked() is not { } current)
            {
                return;
            }

            var metrics = current.Metrics ?? new StepMetrics();
            current.Metrics = metrics with { ModelCalls = metrics.ModelCalls + 1 };
            MergeModel(current, provenance, (current.Model?.Calls ?? 0) + 1);
        }
    }

    /// <summary>
    /// Adds one model call to the running step's usage (upstream's <c>StepAccounting.usage</c>, which the step's model info reports),
    /// and records it as a <c>model</c> event, as upstream's <c>recordModelCall</c> does. With <paramref name="counted"/> the call was
    /// already counted by <see cref="CountModelCall"/>, so only its usage and provenance are recorded. Outside a running step this does nothing.
    /// </summary>
    public void AddModelCall(
        ExecutorModelCall? call,
        E2E.Reports.TokenAccounting? accounting = null,
        StepModelInfo? provenance = null,
        bool counted = false
    )
    {
        StepRecord current;
        long tokens;
        (long? InputTokens, long? OutputTokens) fields;
        lock (_gate)
        {
            if (CurrentLocked() is not { } running)
            {
                return;
            }

            current = running;
            var before = current.Model;
            var usage = new ModelUsage.Usage(
                call?.InputTokens,
                call?.OutputTokens,
                call?.CacheReadTokens,
                call?.CacheWriteTokens,
                accounting,
                call?.EstimatedCostUsd
            );
            tokens = current.Usage.Record(usage);
            fields = ModelUsage.TokenFields(usage);
            MergeModel(
                current,
                provenance ?? new StepModelInfo { Provider = call?.Provider, Model = call?.ModelId },
                counted ? Math.Max(1, before?.Calls ?? 0) : (before?.Calls ?? 0) + 1
            );
        }

        Push(
            current,
            new StepEvent
            {
                Kind = StepEventKind.Model,
                StartedAt = call?.StartedAt ?? DateTimeOffset.UtcNow,
                DurationMs = Math.Max(0, call?.DurationMs ?? 0),
                Name = "executor",
                Count = tokens,
                InputTokens = fields.InputTokens,
                OutputTokens = fields.OutputTokens,
                Reasoning = ModelUsage.ReasoningField(call?.Reasoning, RedactText),
            }
        );
    }

    // Merges a model call's provenance into the step's record and reports its usage with that call count. IAgentModel.Name spells
    // provider and model id together, so a name with a slash splits at its first slash when no provider is named; a step's own
    // provenance and model label are redacted like any other text the report holds.
    private void MergeModel(StepRecord current, StepModelInfo provenance, int calls)
    {
        var before = current.Model;
        var provider = provenance.Provider is { } named ? RedactText(named) : null;
        // Redacted whole, before the split: a secret that holds a slash would match neither half.
        var model = provenance.Model is { } label ? RedactText(label) : null;
        if (provider is null && model is not null && model.IndexOf('/') is var slash and > 0)
        {
            provider = model[..slash];
            model = model[(slash + 1)..];
        }

        var merged = new StepModelInfo
        {
            Provider = provider ?? before?.Provider,
            Model = model ?? before?.Model,
            Endpoint = provenance.Endpoint ?? before?.Endpoint,
            AdapterVersion = provenance.AdapterVersion is not null
                ? RedactText(provenance.AdapterVersion)
                : before?.AdapterVersion,
            PolicyVersion = provenance.PolicyVersion is not null
                ? RedactText(provenance.PolicyVersion)
                : before?.PolicyVersion,
        };
        current.Model = current.Usage.Report(merged, calls);
    }

    /// <summary>
    /// Notes a screen the running step saw; the newest one stands. <paramref name="read"/> renders it, redacted, and runs once, when
    /// the step ends, so a step that observes many times pays for one. A screen no step is running for (the failure evidence, a
    /// launch) is the trace's only through the screen at failure.
    /// </summary>
    public void RecordScreen(Func<ScreenText?> read)
    {
        lock (_gate)
        {
            if (CurrentLocked() is { } target)
            {
                _seenScreens[target.Id] = read;
            }
        }
    }

    // Compares the last screen a step saw with the one before it, once the step has ended.
    private void SettleScreen(StepRecord record)
    {
        Func<ScreenText?>? read;
        lock (_gate)
        {
            if (!_seenScreens.Remove(record.Id, out read))
            {
                return;
            }
        }

        ScreenText? screen;
        try
        {
            screen = read();
        }
        catch (Exception)
        {
            return;
        }

        if (screen is null)
        {
            return;
        }

        lock (_gate)
        {
            record.Screen = StepScreens.CompareScreens(_lastScreen, screen);
            _lastScreen = (record.Index, screen);
        }
    }

    /// <summary>Records the viewport a step established.</summary>
    public void AttachViewport(StepViewport viewport)
    {
        if (Current() is { } current)
        {
            current.Viewport = viewport;
        }
    }

    // The recorder that is the report, which counts and remembers the requests of every recorder that reports to it. Upstream's this.report.
    private StepRecorder Root => _report as StepRecorder ?? this;

    private string RedactMethod(string raw)
    {
        var trimmed = TextRules.Normalize(raw);
        var redacted = RedactText(trimmed);
        return TextRules.Bound(
            redacted == trimmed && redacted.Length > 0 && redacted.All(char.IsAsciiLetter)
                ? redacted.ToUpperInvariant()
                : redacted,
            MaxNetworkMetaChars
        );
    }

    private static (string Text, bool Cut) CutTo(string text, int maxChars)
    {
        var kept = TextRules.Bound(text, maxChars);
        return (kept, kept != text);
    }

    // `text`, which was cut and ends in the marker's ellipsis, cut again: a `<secret:...>` marker at its end stays whole.
    private static string CutAgain(string text, int maxChars)
    {
        if (text.Length + 1 <= maxChars)
        {
            return text + "…";
        }

        var marker = SecretMarkerAtEnd().Match(text);
        if (!marker.Success || maxChars - marker.Length - 1 < 0)
        {
            return TextRules.Bound(text + "…", maxChars);
        }

        var before = text[..marker.Index];
        var end = Math.Min(before.Length, maxChars - marker.Length - 1);
        if (end > 0 && end < before.Length && char.IsHighSurrogate(before[end - 1]))
        {
            end--;
        }

        return string.Concat(before.AsSpan(0, end), marker.Value, "…");
    }

    [GeneratedRegex(@"<secret:[^<>]*>\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SecretMarkerAtEnd();

    private (StepEventNetwork Network, HashSet<NetworkField> Cuts) Redacted(StepEventNetwork network, bool urlCut)
    {
        var cuts = new HashSet<NetworkField>();
        if (urlCut)
        {
            cuts.Add(NetworkField.Url);
        }

        string? Clean(NetworkField field, string? text, int max, bool normalize = true)
        {
            if (text is null)
            {
                return null;
            }

            var (kept, cut) = CutTo(RedactText(normalize ? TextRules.Normalize(text) : text).Trim(), max);
            if (cut)
            {
                cuts.Add(field);
            }

            return kept;
        }

        var method = RedactMethod(network.Method);
        if (method.EndsWith('…'))
        {
            cuts.Add(NetworkField.Method);
        }

        var body =
            network.Status >= 400
                ? Clean(
                    NetworkField.ResponseBody,
                    network.ResponseBody,
                    NetworkLogLimits.ErrorBodyChars,
                    normalize: false
                )
                : null;
        return (
            new StepEventNetwork(
                method,
                Clean(NetworkField.Url, network.Url, MaxNetworkUrlChars) ?? "",
                network.Status,
                Clean(NetworkField.Error, network.Error, MaxEventDetailChars),
                Clean(NetworkField.ResourceType, network.ResourceType, MaxNetworkMetaChars),
                Clean(NetworkField.ContentType, network.ContentType, MaxNetworkMetaChars),
                network.ResponseBytes,
                string.IsNullOrEmpty(body) ? null : body
            ),
            cuts
        );
    }

    // The step running when a request that started at `startedAt` went out, else the last one before it.
    private StepRecord? StepForTime(DateTimeOffset? startedAt)
    {
        if (startedAt is not { } started)
        {
            return null;
        }

        lock (_gate)
        {
            StepRecord? fallback = null;
            for (var index = _steps.Count - 1; index >= 0; index--)
            {
                var candidate = _steps[index];
                if (!OwnSteps.IsOwnStep(candidate) || candidate.Kind == StepKind.Step || candidate.StartedAt > started)
                {
                    continue;
                }

                if (
                    _running.Contains(candidate.Id)
                    || started <= candidate.StartedAt.AddMilliseconds(candidate.DurationMs)
                )
                {
                    return candidate;
                }

                fallback ??= candidate;
            }

            return fallback;
        }
    }

    private NetworkLine NetworkLineOf(AppNetworkEvent network)
    {
        var reason = string.IsNullOrEmpty(network.StatusText) ? "" : " " + network.StatusText;
        var status = network.Status is { } code ? code.ToString(CultureInfo.InvariantCulture) + reason : null;
        var outcome = string.Join(' ', new[] { status, network.Error }.Where(part => !string.IsNullOrEmpty(part)));
        var (url, cut) = CutTo(RedactText(TextRules.Normalize(network.Url)), MaxNetworkUrlChars);
        return new NetworkLine
        {
            Method = RedactMethod(network.Method),
            Url = url,
            UrlCut = network.UrlCut || cut,
            Outcome = outcome.Length == 0 ? "" : " " + TextRules.Bound(RedactText(outcome), KeptAppLogChars),
        };
    }

    private string NetworkLineText(NetworkLine line)
    {
        lock (line)
        {
            (line.Url, line.UrlCut) = RedactKept(line.Url, MaxNetworkUrlChars, line.UrlCut);
            return TextRules.Bound(
                RedactText(TextRules.Normalize($"{line.Method} {line.Url}{line.Outcome}")),
                MaxEventDetailChars
            );
        }
    }

    private static int CountOf(StepRecord step, out int oldestInfo)
    {
        var count = 0;
        oldestInfo = -1;
        for (var index = 0; index < step.Events.Count; index++)
        {
            var existing = step.Events[index];
            if (existing.Kind != StepEventKind.Network)
            {
                continue;
            }

            count++;
            if (
                oldestInfo < 0
                && existing.Network is { } kept
                && !AppLogRoute.IsNetworkErrorOrWarning(kept.Status, kept.Error)
            )
            {
                oldestInfo = index;
            }
        }

        return count;
    }

    // Files a request on a step, within the per-step and per-attempt limits; an error takes the place of the oldest success. A request
    // that repeats the one before it is counted on that event.
    private void FileNetwork(StepRecord target, AppNetworkEvent raw, DateTimeOffset at)
    {
        var root = Root;
        var isError = raw.IsErrorOrWarning;
        StepEvent added;
        lock (root._networkGate)
        {
            lock (_gate)
            {
                var last =
                    target.Events.Count > 0 && target.Events[^1].Kind == StepEventKind.Network
                        ? target.Events[^1]
                        : null;
                var stepNetworkCount = CountOf(target, out var oldestInfo);
                var mightFold =
                    last?.Network is { } previous
                    && previous.Status == raw.Status
                    && (previous.Error is null) == (raw.Error is null);
                var full = stepNetworkCount >= NetworkLogLimits.PerStep || target.Events.Count >= _maxEventsPerStep;
                var quotaSpent = isError
                    ? root._networkErrorCount >= NetworkLogLimits.Errors
                    : root._networkInfoCount >= NetworkLogLimits.Info;
                if (!mightFold && (quotaSpent || (full && (!isError || oldestInfo < 0))))
                {
                    return;
                }

                var (redacted, cuts) = Redacted(
                    new StepEventNetwork(
                        raw.Method,
                        raw.Url,
                        raw.Status,
                        raw.Error,
                        raw.ResourceType,
                        raw.ContentType,
                        raw.ResponseBytes,
                        raw.ResponseBody
                    ),
                    raw.UrlCut
                );
                var line = NetworkLineOf(raw);
                var detail = NetworkLineText(line);
                var durationMs = raw.DurationMs ?? 0;

                bool Folds(StepEventNetwork network)
                {
                    if (last?.Network != network || last.Detail != detail)
                    {
                        return false;
                    }

                    last.Count = (last.Count ?? 1) + 1;
                    last.DurationMs = durationMs;
                    return true;
                }

                if (Folds(redacted))
                {
                    return;
                }

                var stored = target.DiscardsResponseBodies ? redacted with { ResponseBody = null } : redacted;
                var bodyChars = 0;
                if (stored.ResponseBody is { } body)
                {
                    if (root._networkBodyChars + body.Length <= NetworkLogLimits.ErrorBodyBudgetChars)
                    {
                        bodyChars = body.Length;
                    }
                    else
                    {
                        stored = redacted with { ResponseBody = null };
                    }
                }

                if ((!ReferenceEquals(stored, redacted) && Folds(stored)) || quotaSpent)
                {
                    return;
                }

                if (full)
                {
                    if (!isError || oldestInfo < 0)
                    {
                        return;
                    }

                    target.Events.RemoveAt(oldestInfo);
                    root._networkInfoCount = Math.Max(0, root._networkInfoCount - 1);
                }

                if (target.Events.Count >= _maxEventsPerStep)
                {
                    return;
                }

                root._networkBodyChars += bodyChars;
                if (isError)
                {
                    root._networkErrorCount++;
                }
                else
                {
                    root._networkInfoCount++;
                }

                added = new StepEvent
                {
                    Kind = StepEventKind.Network,
                    StartedAt = raw.StartedAt ?? at,
                    DurationMs = durationMs,
                    Status =
                        redacted.Error is not null || redacted.Status >= 500
                            ? StepEventStatus.Failed
                            : StepEventStatus.Passed,
                    Count = 1,
                    Detail = detail,
                    Network = stored,
                };
                root._networkLines.AddOrUpdate(added, line);
                if (cuts.Count > 0)
                {
                    root._networkCuts.AddOrUpdate(added, cuts);
                }

                target.Events.Add(added);
            }
        }

        Tell(target, added);
    }

    // Appends an event to a step, its prose redacted, within the per-step cap.
    private void Push(StepRecord step, StepEvent stepEvent)
    {
        // Redacted before it is cut, so no cut leaves the head of a secret behind.
        (string Text, bool Cut)? detail = stepEvent.Detail is { } prose
            ? CutTo(RedactText(prose), MaxEventDetailChars)
            : null;
        var redactedNetwork = stepEvent.Network is { } network ? Redacted(network, urlCut: false) : default;
        var redacted =
            detail is null && stepEvent.Network is null
                ? stepEvent
                : stepEvent with
                {
                    Detail = detail?.Text,
                    Network = redactedNetwork.Network,
                };
        var root = Root;
        if (redactedNetwork.Cuts is { } cuts)
        {
            if (detail?.Cut == true)
            {
                cuts.Add(NetworkField.Detail);
            }

            if (cuts.Count > 0)
            {
                root._networkCuts.AddOrUpdate(redacted, cuts);
            }
        }

        lock (_gate)
        {
            if (step.Events.Count >= _maxEventsPerStep)
            {
                return;
            }

            step.Events.Add(redacted);
        }

        Tell(step, redacted);
    }

    // Tells reporters of an event, without the response body: a report keeps it only when the attempt keeps its trace.
    private void Tell(StepRecord step, StepEvent stepEvent) =>
        Publish(
            step,
            new StepProgress
            {
                Phase = StepProgressPhase.Event,
                Api = step.Api,
                Event = stepEvent,
            }
        );

    /// <summary>
    /// Takes the response bodies off the network events of an attempt whose trace is discarded, and keeps any later one off them (upstream's
    /// <c>dropDiscardedResponseBodies</c>). .NET-only: taken under the lock that redacts again, so a read on another thread cannot put a body back.
    /// </summary>
    public void DropDiscardedResponseBodies(IReadOnlyList<StepRecord> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var root = Root;
        lock (root._networkGate)
        {
            foreach (var step in steps)
            {
                step.DiscardsResponseBodies = true;
                foreach (var stepEvent in step.Events)
                {
                    if (stepEvent.Network is { ResponseBody: not null } network)
                    {
                        stepEvent.Network = network with { ResponseBody = null };
                    }
                }
            }
        }
    }

    /// <summary>
    /// Gives the next member of a serial group its own network quotas, as upstream's member does with a recorder of its own. .NET-only: the
    /// members of an adapter's group share one recorder.
    /// </summary>
    public void ResetNetworkQuotas()
    {
        var root = Root;
        lock (root._networkGate)
        {
            root._networkErrorCount = 0;
            root._networkInfoCount = 0;
            root._networkBodyChars = 0;
        }
    }

    private void RedactNetworkAgain()
    {
        var root = Root;
        Secrecy.RegisterProviderKeys();
        lock (root._networkGate)
        {
            StepRecord[] steps;
            lock (_gate)
            {
                steps = [.. _steps];
            }

            foreach (var step in steps)
            {
                foreach (var stepEvent in step.Events)
                {
                    if (stepEvent is { Kind: StepEventKind.Network, Network: { } network })
                    {
                        RedactAgain(root, stepEvent, network);
                    }
                }
            }
        }
    }

    private void RedactAgain(StepRecorder root, StepEvent stepEvent, StepEventNetwork network)
    {
        var cuts = root._networkCuts.TryGetValue(stepEvent, out var known) ? known : [];

        string? Again(NetworkField field, string? text, int maxChars)
        {
            if (text is null)
            {
                return null;
            }

            var (kept, cut) = RedactKept(text, maxChars, cuts.Contains(field));
            if (cut)
            {
                cuts.Add(field);
            }

            return kept;
        }

        stepEvent.Network = network with
        {
            Method = Again(NetworkField.Method, network.Method, MaxNetworkMetaChars)!,
            Url = Again(NetworkField.Url, network.Url, MaxNetworkUrlChars)!,
            Error = Again(NetworkField.Error, network.Error, MaxEventDetailChars),
            ResourceType = Again(NetworkField.ResourceType, network.ResourceType, MaxNetworkMetaChars),
            ContentType = Again(NetworkField.ContentType, network.ContentType, MaxNetworkMetaChars),
            ResponseBody = Again(NetworkField.ResponseBody, network.ResponseBody, NetworkLogLimits.ErrorBodyChars),
        };
        var detail = root._networkLines.TryGetValue(stepEvent, out var line)
            ? NetworkLineText(line)
            : Again(NetworkField.Detail, stepEvent.Detail, MaxEventDetailChars);
        if (detail is not null)
        {
            stepEvent.Detail = detail;
        }

        if (cuts.Count > 0)
        {
            root._networkCuts.AddOrUpdate(stepEvent, cuts);
        }
    }

    private (string Text, bool Cut) RedactKept(string text, int maxChars, bool cut)
    {
        if (!cut)
        {
            return CutTo(RedactText(text), maxChars);
        }

        if (!text.EndsWith('…'))
        {
            return (TextRules.Bound(_redactCut?.Invoke(text) ?? text, maxChars), true);
        }

        var head = text[..^1];
        return (CutAgain(_redactCut?.Invoke(head) ?? head, maxChars), true);
    }

    /// <summary>The fields of a network event the recorder cut.</summary>
    private enum NetworkField
    {
        Detail,
        Method,
        Url,
        Error,
        ResourceType,
        ContentType,
        ResponseBody,
    }

    /// <summary>The parts of a request's app log line, redacted again when the line is read.</summary>
    private sealed class NetworkLine
    {
        public required string Method { get; init; }

        public required string Url { get; set; }

        public required bool UrlCut { get; set; }

        public required string Outcome { get; init; }
    }

    private StepRecord? Current()
    {
        lock (_gate)
        {
            return CurrentLocked();
        }
    }

    private StepRecord? CurrentLocked() =>
        _scope.Value is { } record && _running.Contains(record.Id) && !_abandoned.Contains(record.Id) ? record : null;

    // The name a close cut the step by, when what the step threw is the cancellation: a step that failed on its own keeps its failure.
    private Exception NamedFailure(StepRecord record, Exception thrown)
    {
        Exception? named;
        lock (_gate)
        {
            _named.TryGetValue(record.Id, out named);
        }

        return
            named is not null
            && (
                thrown is OperationCanceledException
                || string.Equals(
                    ErrorSerializer.Classify(thrown).Code,
                    ErrorSerializer.Cancelled,
                    StringComparison.Ordinal
                )
            )
            ? named
            : thrown;
    }

    // Whether the failure is the name a close gave the step: the line it was called on stands in for the frames of the failure.
    private bool IsNamed(StepRecord record, Exception cause)
    {
        lock (_gate)
        {
            return _named.TryGetValue(record.Id, out var named) && ReferenceEquals(named, cause);
        }
    }

    private bool IsAbandoned(StepRecord record)
    {
        lock (_gate)
        {
            return _abandoned.Contains(record.Id);
        }
    }

    private void PublishEnd(StepRecord record)
    {
        bool verifies;
        lock (_gate)
        {
            verifies = _verifies.Remove(record.Id);
        }

        Publish(
            record,
            new StepProgress
            {
                Phase = StepProgressPhase.End,
                Api = record.Api,
                Kind = record.Kind,
                Label = record.Label,
                Status = record.Status,
                Verifies = verifies,
                DurationMs = record.DurationMs,
                ModelCalls = record.Events.Count(item => item.Kind == StepEventKind.Model),
                Cache = record.Cache is { } cache ? new StepProgressCache(cache.Mode, cache.Reason) : null,
                Error = record.Error,
                Explanation = record.Explanation,
            }
        );
    }

    // Publishes a phase with the owning record's identity, including nested and finishing steps.
    private void Publish(StepRecord record, StepProgress fact)
    {
        if (_onProgress is null && _mirror is null)
        {
            return;
        }

        var progress = fact with
        {
            Identity = new StepProgressIdentity(
                _attempt.Id,
                _attempt.Index,
                record.Id,
                record.Index,
                record.Actor,
                record.Parent is { } parent ? _attemptId + ":" + parent.ToString(CultureInfo.InvariantCulture) : null
            ),
        };
        _onProgress?.Invoke(
            progress.Event?.Network is { ResponseBody: not null } network
                ? progress with
                {
                    Event = progress.Event with { Network = network with { ResponseBody = null } },
                }
                : progress
        );
        _mirror?.Invoke(progress, record);
    }

    // A step as an error message names it: its api, and its quoted label when it has one.
    private static string CallName(StepRecord step) =>
        step.Label.Length == 0 ? step.Api : step.Api + " " + Quoted(step.Label);

    private static string Quoted(string label) =>
        "\"" + (label.Length > MaxQuotedLabelChars ? label[..(MaxQuotedLabelChars - 3)] + "..." : label) + "\"";

    // A task nobody awaits must not fault unobserved.
    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref target);
        } while (value > seen && Interlocked.CompareExchange(ref target, value, seen) != seen);
    }
}

/// <summary>A running <c>Step</c>: what the recorder keeps about it while its body runs (upstream's <c>ActiveGroup</c>).</summary>
internal sealed class ActiveGroup(StepRecord record, ActiveGroup? group)
{
    public StepRecord Record { get; } = record;

    /// <summary>The <c>Step</c> this one runs inside.</summary>
    public ActiveGroup? Group { get; } = group;

    /// <summary>What the steps that failed inside it threw. Each is that step's error, which this one does not record again.</summary>
    public HashSet<object> Rethrown { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>The calls still running directly inside it, a made context's included.</summary>
    public HashSet<Task> Inside { get; } = [];
}

/// <summary>Per-call options for <see cref="StepRecorder.GroupAsync{T}"/> (upstream's <c>StepGroupOptions</c>).</summary>
internal sealed record StepGroupOptions
{
    /// <summary>Whether a thrown value ends the test without failing it (a skip): the step it passes through then passes.</summary>
    public Func<Exception, bool>? PassesThrough { get; init; }

    /// <summary>Cuts the step when it aborts, as the engine cuts the calls inside it, beside what cuts any step.</summary>
    public CancellationToken Signal { get; init; }
}

/// <summary>The registration <see cref="StepRecorder.TimedBy"/> returns: disposing it names no timeout, unless another has been named since.</summary>
internal sealed class Untimed(StepRecorder steps, IPhaseTimeout timeout) : IDisposable
{
    public void Dispose() => steps.Untime(timeout);
}
