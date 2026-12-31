// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Serialization;

namespace E2E.Reports;

/// <summary>
/// Structured run events: the run's single event spine (upstream's <c>run/events.ts</c>), as a <see cref="Reporter"/> sees it through
/// <see cref="Reporter.OnEvent"/>. The list reporter consumes the same stream (<c>ListReporter.Handle</c>), so no two consumers can drift. The
/// port's test run fixtures and sessions emit them: the run's start, plan, notices, setup steps, started tests, step progress, finished tests, errors,
/// interrupts, and end. An exploration (<see cref="Explore.ExploreAsync"/>) emits its progress as <see cref="ExploreEvent"/>. What a test writes to <see cref="Console.Out"/> or <see cref="Console.Error"/> is told as <c>output</c>. A new event type may be added, so a reporter handles the ones it
/// knows and ignores the rest.
/// </summary>
/// <param name="Seq">The event's place in the run's order, from 1. Upstream's <c>seq</c>.</param>
/// <param name="At">When the event was emitted. Upstream's <c>at</c>.</param>
/// <param name="Fact">What happened. Upstream spreads the fact into the event; a C# record keeps it as a member.</param>
public sealed record RunEvent(long Seq, DateTimeOffset At, RunEventFact Fact);

/// <summary>One fact about the run; the emitter wraps it in the <see cref="RunEvent"/> envelope. One record per upstream event type.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RunStartedEvent), "run-started")]
[JsonDerivedType(typeof(PlanEvent), "plan")]
[JsonDerivedType(typeof(CollectedEvent), "collected")]
[JsonDerivedType(typeof(NoticeEvent), "notice")]
[JsonDerivedType(typeof(OutputEvent), "output")]
[JsonDerivedType(typeof(SetupEvent), "setup")]
[JsonDerivedType(typeof(TestStartedEvent), "test-started")]
[JsonDerivedType(typeof(StepProgressEvent), "step")]
[JsonDerivedType(typeof(ExploreEvent), "explore")]
[JsonDerivedType(typeof(AttemptStartedEvent), "attempt-started")]
[JsonDerivedType(typeof(AttemptFinishedEvent), "attempt-finished")]
[JsonDerivedType(typeof(TestFinishedEvent), "test-finished")]
[JsonDerivedType(typeof(SerialGroupEvent), "serial-group")]
[JsonDerivedType(typeof(RunErrorEvent), "run-error")]
[JsonDerivedType(typeof(RunInterruptedEvent), "run-interrupted")]
[JsonDerivedType(typeof(RunStoppedEvent), "run-stopped")]
[JsonDerivedType(typeof(RunFinishedEvent), "run-finished")]
public abstract record RunEventFact
{
    private protected RunEventFact() { }
}

/// <summary>Upstream's <c>run-started</c> fact.</summary>
public sealed record RunStartedEvent : RunEventFact
{
    public required string RunId { get; init; }

    public required string ProjectId { get; init; }

    public required string ProjectRoot { get; init; }

    /// <summary>Absolute directory the report's artifact paths are relative to.</summary>
    public required string ArtifactsRoot { get; init; }

    /// <summary>The e2e that runs, as the report's <c>run.runner</c>: its version says which events and fields to expect.</summary>
    public required ReportRunner Runner { get; init; }

    /// <summary>The machine the run executes on, as the report's <c>run.environment</c> has it.</summary>
    public required MachineInfo Environment { get; init; }

    /// <summary>The commit, branch, and cleanliness of the checkout, as the report's <c>run.git</c>; null outside git and CI.</summary>
    public GitInfo? Git { get; init; }

    /// <summary>The CI run, as the report's <c>run.ci</c>: present whenever the run is in CI.</summary>
    public CiInfo? Ci { get; init; }

    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>The configured agents unpinned tests run as, when they are not <c>default</c> alone; null otherwise.</summary>
    public IReadOnlyList<string>? Agents { get; init; }

    /// <summary>The run agent's model as <c>provider/model-id</c>; null when none is configured or the run names several agents.</summary>
    public string? Model { get; init; }

    /// <summary>The run agent's judge, in the same form; null when judgments use <see cref="Model"/>.</summary>
    public string? Judge { get; init; }
}

/// <summary>
/// Upstream's <c>plan</c> fact: what the run will execute, emitted once collection, selection, and every target's setup are done.
/// From here the run executes, so the list reporter's clock starts with it. <c>Files</c> is upstream's inline <c>{ file, target, tests }</c> list, one tuple per test file on one target.
/// </summary>
public sealed record PlanEvent(
    int Total,
    [property: JsonConverter(typeof(PlannedFilesJsonConverter))]
        IReadOnlyList<(string File, string Target, int Tests)> Files
) : RunEventFact;

/// <summary>
/// Upstream's <c>collected</c> fact: the tests the run collected, emitted once right after <c>plan</c>. <c>Total</c> and <c>Files</c> are
/// <c>plan</c>'s; <c>Tests</c> lists every collected test of every target, the ones left out included. <c>RepeatEach</c> is how many times each test runs.
/// </summary>
public sealed record CollectedEvent(
    int Total,
    [property: JsonConverter(typeof(PlannedFilesJsonConverter))]
        IReadOnlyList<(string File, string Target, int Tests)> Files,
    int RepeatEach,
    IReadOnlyList<CollectedTestInfo> Tests
) : RunEventFact;

/// <summary>Upstream's <c>CollectedTestInfo</c>: one test on one target, as the <c>collected</c> fact lists it.</summary>
public sealed record CollectedTestInfo
{
    /// <summary>Stable test id (<c>&lt;file&gt;::&lt;titles&gt;</c>), the id of this test's events and results.</summary>
    public required string TestId { get; init; }

    public required string Target { get; init; }

    /// <summary>The configured agent this pair runs as.</summary>
    public string Agent { get; init; } = "default";

    /// <summary>The test file; the full name of the test class under a test framework.</summary>
    public required string File { get; init; }

    public required TestKind Kind { get; init; }

    public required string Title { get; init; }

    /// <summary>The describe titles, then the test title.</summary>
    public required IReadOnlyList<string> TitlePath { get; init; }

    /// <summary>Declared tags with registered secrets masked.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Where the test is declared; null when it recorded none.</summary>
    public Reports.ReportSource? Source { get; init; }

    /// <summary>Set when the test belongs to a serial group.</summary>
    public string? SerialId { get; init; }

    public required Disposition Disposition { get; init; }

    /// <summary>Why it is skipped or filtered, when the run gave a reason.</summary>
    public string? Reason { get; init; }
}

/// <summary>Severity of a <see cref="NoticeEvent"/> (upstream's <c>NoticeLevel</c>).</summary>
public enum NoticeLevel
{
    Info,
    Warning,
}

/// <summary>Where a <see cref="NoticeEvent"/> came from (upstream's <c>NoticeSource</c>).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ServiceNoticeSource), "service")]
[JsonDerivedType(typeof(FilterNoticeSource), "filter")]
[JsonDerivedType(typeof(PrepareNoticeSource), "prepare")]
[JsonDerivedType(typeof(CollectNoticeSource), "collect")]
[JsonDerivedType(typeof(WorkerNoticeSource), "worker")]
[JsonDerivedType(typeof(RunNoticeSource), "run")]
public abstract record NoticeSource
{
    private protected NoticeSource() { }
}

/// <summary>A service, by its name (upstream's <c>{ kind: 'service', name }</c>).</summary>
public sealed record ServiceNoticeSource(string Name) : NoticeSource;

/// <summary>
/// A test filter (upstream's <c>{ kind: 'filter', name? }</c>). <paramref name="Name"/> is null when the line is about the filters as a whole, such
/// as the count of changed files.
/// </summary>
public sealed record FilterNoticeSource(string? Name = null) : NoticeSource;

/// <summary>An engine getting <paramref name="Target"/> ready before the tests (upstream's <c>{ kind: 'prepare', target }</c>).</summary>
public sealed record PrepareNoticeSource(string Target) : NoticeSource;

/// <summary>A test file the run skipped because it failed to load (upstream's <c>{ kind: 'collect' }</c>).</summary>
public sealed record CollectNoticeSource : NoticeSource;

/// <summary>A worker while tests run (upstream's <c>{ kind: 'worker', target }</c>).</summary>
public sealed record WorkerNoticeSource(string Target) : NoticeSource;

/// <summary>The run itself (upstream's <c>{ kind: 'run' }</c>).</summary>
public sealed record RunNoticeSource : NoticeSource;

/// <summary>
/// Upstream's <c>notice</c> fact: one line of run-level progress or a warning from outside the tests. <paramref name="Target"/> is the target the
/// line is about, <c>service</c> for a service and <c>filter</c> for a test filter. <paramref name="Source"/> says where the line came from, and
/// <paramref name="Message"/> is the line without that name or its <paramref name="Level"/> in front.
/// </summary>
public sealed record NoticeEvent(string Target, NoticeLevel Level, NoticeSource Source, string Message) : RunEventFact;

/// <summary>A notice before it is an event (upstream's <c>RunNotice</c>).</summary>
internal sealed record RunNotice(NoticeSource Source, NoticeLevel Level, string Message);

/// <summary>Which stream a test wrote to (upstream's <c>stream</c> of the <c>output</c> fact).</summary>
public enum OutputStream
{
    Stdout,
    Stderr,
}

/// <summary>The test executing when output was written (upstream's inline <c>pair</c> of the <c>output</c> fact): its id, agent, and repeat.</summary>
public sealed record OutputPair(string TestId, string Agent, int Repeat);

/// <summary>
/// Upstream's <c>output</c> fact: text user code wrote to <see cref="Console.Out"/> or <see cref="Console.Error"/> while a reporter listens,
/// redacted. <paramref name="Text"/> is a chunk of the redacted stream, whose boundaries need not match the writes: what could be the start of a
/// secret is held until the next write. A test's is what it wrote on <paramref name="Target"/>; <paramref name="Pair"/> is the test executing at
/// the time, or null for output between tests. The runner process's own while the run is underway (a test filter's, a reporter's while it is
/// told of an event) has no <paramref name="Target"/> and no pair; what a reporter prints while it is told of output reaches only the
/// interactive reporters. The list reporter prints both above its live window. The test framework still gets a test's text as it was written.
/// What is written outside an e2e session in a test framework's process, other than by a reporter or a test filter, is not told.
/// </summary>
public sealed record OutputEvent(string? Target, OutputPair? Pair, OutputStream Stream, string Text) : RunEventFact;

/// <summary>
/// What one setup step is about (upstream's <c>SetupStep</c>, <c>run/events.ts</c>). <c>collect</c> loads the test files; <c>filter</c> is one test
/// filter, by its name; <c>prepare</c> is one target's engine provisioning; <c>service</c> and <c>app</c> are the processes the run owns, labelled
/// the way the runner names them (<c>service "postgres"</c>).
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CollectSetupStep), "collect")]
[JsonDerivedType(typeof(FilterSetupStep), "filter")]
[JsonDerivedType(typeof(PrepareSetupStep), "prepare")]
[JsonDerivedType(typeof(ServiceSetupStep), "service")]
public abstract record SetupStep
{
    private protected SetupStep() { }
}

/// <summary>Upstream's <c>{ kind: 'collect' }</c> step.</summary>
public sealed record CollectSetupStep : SetupStep;

/// <summary>Upstream's <c>{ kind: 'filter' }</c> step.</summary>
public sealed record FilterSetupStep(string Name) : SetupStep;

/// <summary>Upstream's <c>{ kind: 'prepare' }</c> step.</summary>
public sealed record PrepareSetupStep(string Target, string Engine) : SetupStep;

/// <summary>Upstream's <c>{ kind: 'service' }</c> step.</summary>
public sealed record ServiceSetupStep(string Name, string Label) : SetupStep;

/// <summary>
/// How a setup step ended other than plainly done (upstream's <c>SetupOutcome</c>): <c>Failed</c> and <c>TimedOut</c> for a test filter
/// (upstream's <c>FilterOutcome</c>).
/// </summary>
public enum SetupOutcome
{
    Failed,
    TimedOut,
}

/// <summary>Whether a <see cref="SetupEvent"/> opens its step or closes it.</summary>
public enum SetupState
{
    Started,
    Finished,
}

/// <summary>
/// Upstream's <c>setup</c> fact: the work before the tests start. Upstream has two members of one type, <c>started</c> and <c>finished</c>; here
/// <see cref="DurationMs"/> and <see cref="Outcome"/> are set only when <see cref="State"/> is <see cref="SetupState.Finished"/>. Several
/// <c>service</c> steps can run at the same time. A step that fails ends as a run error instead, and a step cut short by an interrupt or
/// another step's failure emits no further event.
/// </summary>
public sealed record SetupEvent(SetupStep Step, SetupState State, long DurationMs = 0, SetupOutcome? Outcome = null)
    : RunEventFact;

/// <summary>Who a test is (upstream's <c>TestIdentity</c>, <c>collect/collect.ts</c>).</summary>
public sealed record TestIdentity(IReadOnlyList<string> TitlePath, string Id, string File, int DeclarationIndex);

/// <summary>Upstream's <c>RunEventResult</c>: a test's result with its target's identity. The attempts are the report's.</summary>
public sealed record RunEventResult
{
    public required TestIdentity Test { get; init; }

    /// <summary>The target the result ran on, by its stable identity: upstream's inline <c>{ name, platform }</c>.</summary>
    [JsonConverter(typeof(EventTargetJsonConverter))]
    public required (string Name, string Platform) Target { get; init; }

    /// <summary>The report id of the result, which keys its trace page in <see cref="RunFinishedEvent.Traces"/>.</summary>
    public required string ResultId { get; init; }

    /// <summary>The configured agent the test ran as.</summary>
    public string Agent { get; init; } = "default";

    /// <summary>Which run of the test this is under repeat-each, 0 for the first.</summary>
    public int Repeat { get; init; }

    public required ResultStatus Status { get; init; }

    public bool Selected { get; init; } = true;

    public SkipInfo? Skip { get; init; }

    /// <summary>Every attempt the test has had so far, as the report tells them.</summary>
    public IReadOnlyList<ReportAttempt> Attempts { get; init; } = [];

    /// <summary>
    /// .NET-only: the port's own record of the result, which the list reporter renders from (the report's public tree carries the same facts, in
    /// types the reporter's helpers do not read). Set by the producer in this process; null for an event built from the public members alone.
    /// </summary>
    internal global::E2E.ReportResult? Recorded { get; init; }
}

/// <summary>
/// Upstream's <c>test-started</c> fact: a test began executing. A test that runs as several agents, on several targets, or under repeat-each
/// starts once per pair. <c>SerialId</c> is the test's serial group, null for a test outside one; each member of a serial group starts on its own with the group's id, and the list reporter reads it to hold a member's group.
/// </summary>
public sealed record TestStartedEvent(
    string TestId,
    string Agent,
    int Repeat,
    string Title,
    string File,
    string? SerialId,
    string Target
) : RunEventFact;

/// <summary>
/// Upstream's <c>step</c> fact: one moment of a running test's step, routed to its pair by test id, agent, target, and repeat. .NET-only name:
/// <c>StepEvent</c> is the report's model-turn record.
/// </summary>
public sealed record StepProgressEvent(string TestId, string Agent, int Repeat, string Target, StepProgress Progress)
    : RunEventFact;

/// <summary>
/// Upstream's <c>explore</c> fact: one moment of an <c>e2e explore</c> run, the exploration starting as its test begins, the step in progress, each
/// finding the moment it is reported, and the end. The record is <c>run.explore</c> in the report.
/// </summary>
public sealed record ExploreEvent(ExploreProgress Progress) : RunEventFact;

/// <summary>
/// Upstream's <c>attempt-started</c> fact: an attempt of an ordinary or setup test began, the first or a retry, after <c>test-started</c>. A
/// serial group's members report through <see cref="SerialGroupEvent"/> instead. <paramref name="Index"/> is counted from 0, as the attempt's
/// <c>Index</c> in the result.
/// </summary>
public sealed record AttemptStartedEvent(string TestId, string Agent, int Repeat, string Target, int Index)
    : RunEventFact;

/// <summary>What <see cref="AttemptFinishedEvent"/> carries of the attempt: its outcome, not its steps or artifacts (upstream's <c>RunEventAttempt</c>).</summary>
public sealed record RunEventAttempt(
    string Id,
    int Index,
    AttemptStatus Status,
    DateTimeOffset StartedAt,
    long DurationMs,
    ReportError? Error = null
)
{
    /// <summary>The outcome of a finished attempt, as <c>attempt-finished</c> carries it (upstream's <c>toEventAttempt</c>).</summary>
    public static RunEventAttempt Of(ReportAttempt attempt)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        return new RunEventAttempt(
            attempt.Id,
            attempt.Index,
            attempt.Status,
            attempt.StartedAt,
            attempt.DurationMs,
            attempt.Error
        );
    }
}

/// <summary>
/// Upstream's <c>attempt-finished</c> fact: an attempt of an ordinary or setup test ended, before the next retry starts and before the test's
/// <c>test-finished</c>, which carries every attempt in full. An attempt has none when it never began, as when a <c>beforeAll</c> hook
/// failed before the test's session opened; the final report records that skip.
/// </summary>
public sealed record AttemptFinishedEvent(
    string TestId,
    string Agent,
    int Repeat,
    string Target,
    RunEventAttempt Attempt
) : RunEventFact;

/// <summary>Upstream's <c>test-finished</c> fact.</summary>
public sealed record TestFinishedEvent(RunEventResult Result) : RunEventFact;

/// <summary>
/// Upstream's <c>serial-group</c> fact: a finished serial group, emitted before its members' <c>test-finished</c> results. Member results carry
/// <c>SerialGroupId</c> and no attempts of their own: their steps, durations, and errors live in the group record.
/// </summary>
public sealed record SerialGroupEvent(ReportSerialGroup Group) : RunEventFact
{
    /// <summary>
    /// .NET-only: the port's own record of the group, which the list reporter renders from (see <see cref="RunEventResult"/>'s <c>Recorded</c>).
    /// Set by the producer in this process; null for an event built from the public members alone.
    /// </summary>
    internal global::E2E.ReportSerialGroup? Recorded { get; init; }
}

/// <summary>Upstream's <c>run-error</c> fact: a run-level error, which aborts before, between, or after test execution.</summary>
public sealed record RunErrorEvent(ReportError Error) : RunEventFact;

/// <summary>How an interrupt landed: the running test is interrupted and its teardown runs, or (a second interrupt) every worker is torn down at once.</summary>
public enum InterruptMode
{
    Graceful,
    Forced,
}

/// <summary>Upstream's <c>run-interrupted</c> fact.</summary>
public sealed record RunInterruptedEvent(InterruptMode Mode) : RunEventFact;

/// <summary>Upstream's <c>run-stopped</c> fact: the run reached its failure limit.</summary>
public sealed record RunStoppedEvent(int Failures, int Limit) : RunEventFact;

/// <summary>Upstream's <c>run-finished</c> fact.</summary>
public sealed record RunFinishedEvent : RunEventFact
{
    public required ReportRunStatus Status { get; init; }

    public int ExitCode { get; init; }

    public string? ReportPath { get; init; }

    /// <summary>Where the run's model calls were written, once the file exists.</summary>
    public string? AiTracePath { get; init; }

    /// <summary>The trace page written for each test that kept a trace, by report result id, as a path from the project root.</summary>
    public IReadOnlyDictionary<string, string>? Traces { get; init; }
}
