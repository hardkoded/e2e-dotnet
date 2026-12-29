// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>One member of a serial group the runner finished, with the title and method that name its test.</summary>
/// <param name="Title">The member's title (its NUnit full name).</param>
/// <param name="Method">The member's test method, which its test id is made of.</param>
/// <param name="Member">The member's record in the group's attempt.</param>
/// <param name="Source">The line that declares the member's test; null when the host knows none.</param>
internal sealed record SerialMemberEntry(
    string Title,
    string? Method,
    ReportSerialMember Member,
    SourceLocation? Source
);

/// <summary>
/// What the tests of one serial class share while the framework builds a fixture instance for each test (.NET-only: xUnit v3 and TUnit; NUnit keeps
/// the session on its one fixture instance): the session the first member started, the first failure of the group, and how many members are done.
/// </summary>
internal sealed class SerialGroupState
{
    public E2ESession? Session { get; set; }

    /// <summary>The first member failure: it is the verdict of the group, and the later members skip.</summary>
    public Exception? Failure { get; set; }

    public int Finished { get; set; }

    /// <summary>The members the class holds; the group ends when the last one finishes.</summary>
    public int Members { get; set; }

    /// <summary>Guards the state: members run one at a time, but the end of the run can complete the group from another thread.</summary>
    public Lock Gate { get; } = new();

    /// <summary>Ends the group: completes the session the members shared with the first failure of the group, if any, and disposes it.</summary>
    public async Task EndAsync(CancellationToken cancellationToken)
    {
        E2ESession? session;
        Exception? failure;
        lock (Gate)
        {
            session = Session;
            failure = Failure;
            Session = null;
            Failure = null;
        }

        if (session is null)
        {
            return;
        }

        try
        {
            session.Complete(failure, cancellationToken);
        }
        finally
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }
}

/// <summary>The identity of a group attempt, known from its start (upstream's <c>SerialAttemptStart</c>).</summary>
internal sealed record SerialAttemptStart(string Id, int Index, DateTimeOffset StartedAt);

/// <summary>
/// One shared session for a serial-group attempt: members preserve app state, so a screen an earlier member reached stays current for later
/// members (upstream's <c>SharedSerialSession</c>).
/// </summary>
/// <param name="Session">The group attempt's session. Upstream's <c>session</c>, a <c>TargetSession</c>.</param>
/// <param name="AttemptId">The group attempt's report id. Member artifacts are filed under this attempt in the report.</param>
/// <param name="ArtifactSegments">Report segments of the group attempt directory, which the shared session writes every artifact to.</param>
/// <param name="PriorSteps">Steps completed by earlier members, so later members see them as prior context.</param>
/// <param name="Memory">Executor scratch memory shared by every member, as the ledger is.</param>
internal sealed record SharedSerialSession(
    LaunchedSession Session,
    string AttemptId,
    IReadOnlyList<string> ArtifactSegments,
    List<StepRecord> PriorSteps,
    Dictionary<string, object?> Memory
);

/// <summary>
/// What an attempt runs in (upstream's <c>AttemptContext</c>, <c>run/execute.ts</c>, which the port has no file for): the serial arm, a member of
/// a group attempt on its shared session.
/// </summary>
/// <param name="MemberId">The member's id in the report, which its artifact ids are minted from.</param>
/// <param name="Shared">The group attempt's shared session.</param>
internal sealed record AttemptContext(SharedSerialSession Shared, string MemberId)
{
    /// <summary>The arm's <c>kind</c>.</summary>
    public string Kind => "serial";
}

/// <summary>
/// Executor capabilities the serial runner borrows (upstream's <c>SerialHost</c>; the <c>I</c> prefix and the <c>Async</c> suffixes are .NET
/// conventions).
/// </summary>
internal interface ISerialHost
{
    ResolvedTarget Target { get; }

    string ArtifactsRoot { get; }

    /// <summary>See <c>TargetExecutorOptions.rerunDir</c>.</summary>
    string? RerunDir { get; }

    string RunId { get; }

    /// <summary>The configured artifact store, so group-owned artifacts (the shared trace) upload like any other.</summary>
    IArtifactStore? ArtifactStore { get; }

    CancellationToken InterruptSignal { get; }

    /// <summary>
    /// Why the run was interrupted, when the interrupt carried a reason, such as the limit that stopped it. .NET-only: upstream reads it from
    /// <c>interruptSignal.reason</c>, which a <see cref="CancellationToken"/> has no counterpart of.
    /// </summary>
    SkipInfo? InterruptReason { get; }

    /// <summary>See <c>EngineSessions.canRetry</c>.</summary>
    bool CanRetry { get; }

    RealmManager Realms { get; }

    Task<LaunchedSession> LaunchSessionAsync(
        SessionPlan plan,
        string attemptId,
        string artifactsDir,
        CancellationToken signal
    );

    Task CloseSessionAsync(
        LaunchedSession session,
        SessionClose close,
        ClosingRecord record,
        IArtifactSink sink,
        List<Exception> secondaryErrors
    );

    /// <summary>
    /// The attempt a serial group's suite hooks run on, built over the group's session (.NET-only: upstream passes <c>shared.session</c>, a
    /// <c>TargetSession</c>, to <c>RealmManager</c>; the port's suite hooks read an <see cref="ISuiteAttemptSession"/>, which the host builds from its
    /// session). Null runs the hooks as they run for a test, on the host's own attempt.
    /// </summary>
    ISuiteAttemptSession? SuiteAttemptFor(LaunchedSession session);

    Task<ReportAttempt> RunAttemptAsync(
        TestTargetPair pair,
        RegisteredTest registered,
        Realm realm,
        int attemptIndex,
        AttemptContext context
    );

    void Emit(ReportResult result);

    /// <summary>Announces one member about to execute; the previous member is done by then.</summary>
    void PairStarted(TestTargetPair pair);

    /// <summary>
    /// Announces the finished group before its members' results go out. Member results carry no attempts of their own, so a consumer reads each
    /// member's steps, duration, and error from the group it has already seen.
    /// </summary>
    void EmitSerialGroup(ReportSerialGroup group);

    /// <summary>Streams one member that finished in the group attempt running now, so a worker that dies before the group ends does not take it along.</summary>
    void SerialMemberFinished(string groupId, SerialAttemptStart attempt, ReportSerialMember member);

    /// <summary>Streams one finished group attempt, for the same reason.</summary>
    void SerialAttemptFinished(string groupId, ReportSerialAttempt attempt);
}

/// <summary>The serial group of a run (upstream's <c>run/serial.ts</c>).</summary>
internal static class Serial
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, SerialGroupState> Groups = new();

    /// <summary>The state of the serial class <paramref name="fixture"/>, made with <paramref name="members"/> members the first time it is asked for.</summary>
    public static SerialGroupState GroupOf(Type fixture, Func<int> members) =>
        Groups.GetOrAdd(fixture, _ => new SerialGroupState { Members = members() });

    /// <summary>Removes the group of <paramref name="fixture"/> and returns it, or null when it has none.</summary>
    public static SerialGroupState? Take(Type fixture) => Groups.TryRemove(fixture, out var group) ? group : null;

    /// <summary>Every class that still holds a group, for the end of a run to complete the ones whose last member never came.</summary>
    public static IReadOnlyList<Type> OpenGroups() => [.. Groups.Keys];

    /// <summary>The report id of one serial group variant: a group runs once per agent and per repeat (upstream's <c>serialGroupId</c>).</summary>
    public static string SerialGroupId(string serialId, string targetName, string agent, int repeat)
    {
        var value = new JsonObject
        {
            ["serialId"] = serialId,
            ["targetId"] = targetName,
            ["agent"] = agent,
        };
        if (repeat != 0)
        {
            value["repeat"] = repeat;
        }

        return Ids.CanonicalDigest(value);
    }

    /// <summary>
    /// The skip of a member a failed predecessor kept from running (upstream's <c>predecessorFailed</c>). The reason names the failed test,
    /// whose title is given, in quotes, or says a member failed when none is known.
    /// </summary>
    public static ReportSkip PredecessorFailed(string? failedTitle) =>
        new(
            "serial-predecessor-failed",
            failedTitle is null
                ? "a member failed in this group attempt"
                : $"\"{failedTitle}\" failed in this group attempt"
        );

    /// <summary>
    /// The status of each member's result once its group is decided (upstream's <c>memberResults</c>). A member carries no attempts of its own: its
    /// verdict is its record in the last attempt that counts. A member that skipped itself stays skipped whatever the group did.
    /// </summary>
    public static (ResultStatus Status, ReportSkip? Skip) MemberVerdict(ReportSerialGroup group, string testId)
    {
        ReportSerialMember? record = null;
        foreach (var attempt in group.Attempts.Where(attempt => !attempt.CutRetry))
        {
            record = attempt.Members.FirstOrDefault(member => member.TestId == testId) ?? record;
        }

        if (record?.Status == AttemptStatus.Skipped)
        {
            return (ResultStatus.Skipped, record.Skip);
        }

        if (group.Status is ResultStatus.Passed or ResultStatus.Flaky)
        {
            return (group.Status, null);
        }

        return record is null
            ? (
                ResultStatus.Skipped,
                new ReportSkip("serial-predecessor-failed", "group attempt did not reach this member")
            )
            : (ResultOf(record.Status), null);
    }

    /// <summary>Runs one serial unit to completion and emits every member result (upstream's <c>runSerialUnit</c>).</summary>
    public static async Task<ReportSerialGroup> RunSerialUnitAsync(
        ISerialHost host,
        IReadOnlyList<TestTargetPair> members,
        FileRef file
    )
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(file);
        var group = NewSerialGroup(members, host.Target);
        List<ReportSerialAttempt> attempts = [];
        var finalStatus = await Retry
            .RunWithRetriesAsync(
                members[0].Options.Retries + 1,
                host.InterruptSignal,
                async attemptIndex =>
                {
                    var attempt = await RunSerialAttemptAsync(host, group.Id, members, file, attemptIndex)
                        .ConfigureAwait(false);
                    attempts.Add(attempt);
                    host.SerialAttemptFinished(group.Id, attempt);

                    // A beforeAll failure is not retry-eligible: the attempt stands as recorded and the retry loop stops here.
                    return attempt.Error?.Code == "HOOK_FAILED" ? null : RetryAttemptOf(attempt);
                },
                () => host.CanRetry
            )
            .ConfigureAwait(false);

        group =
            attempts.Count == 0
                ? group with
                {
                    Status = ResultStatus.Skipped,
                    Skip = SkipOf(Units.InterruptedSkip(host.InterruptSignal, null, host.InterruptReason)),
                }
                : group with
                {
                    Status = finalStatus,
                    Attempts = attempts,
                };

        host.EmitSerialGroup(group);
        foreach (var result in MemberResults(group, members))
        {
            host.Emit(result);
        }

        return group;
    }

    /// <summary>A group record with no attempts yet (upstream's <c>newSerialGroup</c>).</summary>
    private static ReportSerialGroup NewSerialGroup(IReadOnlyList<TestTargetPair> members, ResolvedTarget target)
    {
        var first = members[0];
        var serialId = first.Test.SerialId!;

        // Every member of a unit runs as the same agent (selection guarantees it), so the group is one variant of the flow and is identified as such.
        return new ReportSerialGroup
        {
            Id = SerialGroupId(serialId, target.Name, first.Agent, first.Repeat),
            SerialId = serialId,
            DeclarationIndex = first.Test.DeclarationIndex,
            File = first.Test.File,
            TitlePath = SerialTitlePath(first.Test),
            TargetId = target.Name,
            Platform = target.Platform,
            Agent = first.Agent,
            Repeat = first.Repeat,
            MemberTestIds = [.. members.Select(member => member.Test.Id)],
            Status = ResultStatus.Failed,
            Attempts = [],
        };
    }

    /// <summary>
    /// Each member's result once its group is decided (upstream's <c>memberResults</c>). Members carry no attempts of their own; the verdict is
    /// the member's record in the last attempt that counts (<see cref="MemberVerdict"/>).
    /// </summary>
    private static List<ReportResult> MemberResults(ReportSerialGroup group, IReadOnlyList<TestTargetPair> members) =>
        [
            .. members.Select(member =>
            {
                var (status, skip) = MemberVerdict(group, member.Test.Id);
                return Units.PairResult(member, status, skip, serialGroupId: group.Id);
            }),
        ];

    /// <summary>What a group attempt records while it runs; the finished record is made once its verdict is reached.</summary>
    private sealed class AttemptBuilder(string id, int index, DateTimeOffset startedAt)
    {
        public string Id { get; } = id;

        public int Index { get; } = index;

        public DateTimeOffset StartedAt { get; } = startedAt;

        public AttemptStatus Status { get; set; } = AttemptStatus.Passed;

        public long DurationMs { get; set; }

        public List<ReportSerialMember> Members { get; } = [];

        public List<ReportArtifact> Artifacts { get; } = [];

        public ReportError? Error { get; set; }

        public List<ReportError> SecondaryErrors { get; } = [];

        public IReadOnlyDictionary<string, string>? Environment { get; set; }

        public AttemptCleanup Cleanup { get; set; } = AttemptCleanup.Complete;

        public Keep? Trace { get; set; }

        /// <summary>The record, with the retry decision on it before it is streamed or consumed (upstream's <c>finishedSerialAttempt</c>).</summary>
        public ReportSerialAttempt Finish(bool reachedMembers) =>
            new()
            {
                Id = Id,
                CutRetry = Retry.IsCutSerialRetry(Status, Index, reachedMembers),
                Status = Status,
                StartedAt = StartedAt,
                DurationMs = DurationMs,
                Members = [.. Members],
                Artifacts = [.. Artifacts],
                Error = Error,
                SecondaryErrors = [.. SecondaryErrors],
                Environment = Environment,
                Cleanup = Cleanup,
                Trace = Trace,
            };
    }

    private static async Task<ReportSerialAttempt> RunSerialAttemptAsync(
        ISerialHost host,
        string groupId,
        IReadOnlyList<TestTargetPair> members,
        FileRef file,
        int attemptIndex
    )
    {
        var attemptId = Ids.Uuidv7();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var record = new AttemptBuilder(attemptId, attemptIndex, DateTimeOffset.UtcNow);
        var first = members[0];
        var recordings = Selector.PairRecordings(first, attemptIndex);
        record.Trace = recordings.Trace;
        var artifactSegments = ArtifactPaths.AttemptSegments(
            host.RerunDir,
            // The group's own directory, named like a result's from the group's id and describe titles: one session ran every member.
            ArtifactPaths.ResultSegment(groupId, first.Test.File, SerialTitlePath(first.Test)),
            attemptIndex
        );
        var artifacts = ArtifactPaths.CreateAttemptArtifacts(
            new AttemptArtifactsOptions
            {
                ArtifactsRoot = host.ArtifactsRoot,
                Segments = artifactSegments,
                AttemptId = attemptId,
                Store = host.ArtifactStore,
                CancellationToken = host.InterruptSignal,

                // A group-owned artifact is identified by the group, the same identity its report path uses.
                Identity = new ArtifactIdentity(host.RunId, first.Test.SerialId!, attemptId),
            }
        );
        var start = new SerialAttemptStart(attemptId, attemptIndex, record.StartedAt);

        // Records one member and streams it, so a worker that dies later in the attempt does not take it along.
        void FinishMember(ReportSerialMember member)
        {
            record.Members.Add(member);
            host.SerialMemberFinished(groupId, start, member);
        }

        Realm realm;
        try
        {
            realm = await host.Realms.CreateAsync(file).ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException || host.InterruptSignal.IsCancellationRequested)
        {
            EndBeforeMembers(
                record,
                members,
                ReportError.Of(ErrorSerializer.Serialize(cause), "collection"),
                host,
                FinishMember
            );
            record.DurationMs = clock.ElapsedMilliseconds;
            await SettleAsync(artifacts, record).ConfigureAwait(false);
            return record.Finish(false);
        }

        LaunchedSession launched;
        try
        {
            launched = await host.LaunchSessionAsync(
                    // Members share the group's session and recordings, which selection resolved alike for each.
                    new SessionPlan
                    {
                        Session = first.Options.Session,
                        Video = recordings.Video,
                        Traced = recordings.Trace is not null,
                    },
                    attemptId,
                    artifacts.Dir,
                    host.InterruptSignal
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is not OperationCanceledException || host.InterruptSignal.IsCancellationRequested)
        {
            EndBeforeMembers(
                record,
                members,
                ReportError.Of(ErrorSerializer.Serialize(cause), "launch"),
                host,
                FinishMember
            );
            record.DurationMs = clock.ElapsedMilliseconds;
            await host.Realms.LeaveAsync(realm).ConfigureAwait(false);
            await SettleAsync(artifacts, record).ConfigureAwait(false);
            return record.Finish(false);
        }

        var shared = new SharedSerialSession(launched, attemptId, artifactSegments, [], []);
        var hookSession = host.SuiteAttemptFor(launched);
        var secondaryErrors = new List<Exception>();
        var closed = false;
        try
        {
            SkipInfo? skipRemaining = null;
            ReportError? hookFailure = null;
            for (var memberIndex = 0; memberIndex < members.Count; memberIndex++)
            {
                var member = members[memberIndex];
                var memberId = $"{attemptId}:member:{memberIndex}";
                if (skipRemaining is null && host.InterruptSignal.IsCancellationRequested)
                {
                    skipRemaining = InterruptedMemberSkip(host);
                }

                if (skipRemaining is not null)
                {
                    FinishMember(SkippedMember(attemptId, memberIndex, member.Test.Id, skipRemaining));
                    continue;
                }

                var registered = RealmManager.FindRegistered(realm, member.Test.TitlePath);
                if (registered is null)
                {
                    FinishMember(
                        new ReportSerialMember
                        {
                            Id = memberId,
                            Index = memberIndex,
                            TestId = member.Test.Id,
                            Status = AttemptStatus.Failed,
                            StartedAt = DateTimeOffset.UtcNow,
                            Error = ReportError.Of(
                                ErrorSerializer.Serialize(
                                    new ConfigurationException("COLLECTION_ERROR", "member disappeared on re-import")
                                )
                            ),
                        }
                    );
                    skipRemaining = PredecessorFailedSkip(member.Test.Title);
                    continue;
                }

                // Suite scopes enter per member, exactly as for ordinary tests: a beforeAll failure skips this member and, since later members
                // build on its screen, every member after it.
                if (
                    await host
                        .Realms.EnterScopesAsync(realm, registered, host.InterruptSignal, hookSession)
                        .ConfigureAwait(false) is
                    { } enterFailure
                )
                {
                    hookFailure = RealmManager.HookFailureError("beforeAll", enterFailure, ErrorRedaction.Redact);
                    skipRemaining = new SkipInfo("hook-failed", hookFailure.Message);
                    FinishMember(SkippedMember(attemptId, memberIndex, member.Test.Id, skipRemaining));
                    continue;
                }

                host.PairStarted(member);
                var memberAttempt = await host.RunAttemptAsync(
                        member,
                        registered,
                        realm,
                        attemptIndex,
                        new AttemptContext(shared, memberId)
                    )
                    .ConfigureAwait(false);

                // What a later member's agent reads as the steps before its own is the shared session's alone.
                shared.PriorSteps.AddRange(memberAttempt.Steps.Where(OwnSteps.IsOwnStep));

                // A member's failed cleanup fails the group attempt's, and the run with it, as an ordinary test's does. Its errors stay on the member,
                // whose page alone shows them.
                if (memberAttempt.Cleanup == AttemptCleanup.Failed)
                {
                    record.Cleanup = AttemptCleanup.Failed;
                }

                FinishMember(
                    new ReportSerialMember
                    {
                        Id = memberId,
                        Index = memberIndex,
                        TestId = member.Test.Id,
                        Status = memberAttempt.Status,
                        StartedAt = memberAttempt.StartedAt,
                        DurationMs = memberAttempt.DurationMs,
                        Steps = memberAttempt.Steps,
                        AppLog = memberAttempt.AppLog,
                        Error = memberAttempt.Error,
                        Failure = memberAttempt.Failure,
                        Skip = memberAttempt.Skip,
                        SecondaryErrors = memberAttempt.SecondaryErrors,
                    }
                );
                record.Artifacts.AddRange(memberAttempt.Artifacts);
                if (memberAttempt.Environment is not null)
                {
                    record.Environment = memberAttempt.Environment;
                }

                // A member that skipped itself decided nothing about the shared state; the rest run on.
                if (memberAttempt.Status is AttemptStatus.Failed or AttemptStatus.TimedOut)
                {
                    skipRemaining = PredecessorFailedSkip(member.Test.Title);
                }

                // Nested scopes close when their last member is done, as for ordinary tests. A failed afterAll discards the suite instance, and
                // the group attempt is that instance: remaining members skip, as after a failed beforeAll, and the attempt fails without a retry.
                var teardownFailure = await host
                    .Realms.LeaveFinishedAsync(
                        realm,
                        members.Skip(memberIndex + 1).Select(each => each.Test.TitlePath),
                        hookSession
                    )
                    .ConfigureAwait(false);
                if (teardownFailure is not null && skipRemaining is null)
                {
                    hookFailure = RealmManager.HookFailureError("afterAll", teardownFailure, ErrorRedaction.Redact);
                    skipRemaining = new SkipInfo("hook-failed", hookFailure.Message);
                }
            }

            // Suite hooks run on the group's session while it is open: an engine runs one attempt at a time.
            await host.Realms.LeaveAsync(realm, hookSession).ConfigureAwait(false);

            // The group's verdict is reached before its session closes: the close reads it to decide what the shared recording is worth.
            var failedMember = record.Members.Find(member =>
                member.Status is AttemptStatus.Failed or AttemptStatus.TimedOut
            );
            if (host.InterruptSignal.IsCancellationRequested)
            {
                record.Status = AttemptStatus.Interrupted;
            }
            else if (failedMember is null && hookFailure is not null)
            {
                // No member failed, but a suite hook did: the attempt is a failure the hook explains, never a pass over skipped members.
                record.Status = AttemptStatus.Failed;
                record.Error = hookFailure;
            }
            else if (failedMember is null)
            {
                record.Status = AttemptStatus.Passed;
            }
            else
            {
                record.Status = failedMember.Status;
                record.Error = failedMember.Error;
            }

            closed = true;
            await CloseAsync(host, launched, attemptId, record, artifacts.Sink, secondaryErrors).ConfigureAwait(false);
            await SettleAsync(artifacts, record).ConfigureAwait(false);
        }
        finally
        {
            if (!closed)
            {
                // A member threw: the realm's scopes and the session still end, and the failure that got us here is the one thrown.
                record.Status = AttemptStatus.Failed;
                try
                {
                    await host.Realms.LeaveAsync(realm, hookSession).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // The failure that got us here is the one thrown; the rest of the cleanup goes on.
                catch (Exception leaveFailure)
#pragma warning restore CA1031
                {
                    secondaryErrors.Add(leaveFailure);
                }

                await CloseAsync(host, launched, attemptId, record, artifacts.Sink, secondaryErrors)
                    .ConfigureAwait(false);
                await SettleAsync(artifacts, record).ConfigureAwait(false);
            }
        }

        record.DurationMs = clock.ElapsedMilliseconds;
        return record.Finish(true);
    }

    /// <summary>
    /// Waits for the group's own artifacts (the shared trace and video) to be measured and puts them before the members' on the attempt, as
    /// upstream's <c>artifacts.records</c> holds them.
    /// </summary>
    private static async Task SettleAsync(AttemptArtifacts artifacts, AttemptBuilder record)
    {
        await artifacts.SettleAsync().ConfigureAwait(false);
        record.Artifacts.InsertRange(0, artifacts.Records.Select(AttemptReport.Artifact));
    }

    /// <summary>Closes the group attempt's session; what it could not clean up is a secondary error of the attempt, and the attempt's cleanup failed.</summary>
    private static async Task CloseAsync(
        ISerialHost host,
        LaunchedSession launched,
        string attemptId,
        AttemptBuilder record,
        IArtifactSink sink,
        List<Exception> secondaryErrors
    )
    {
        var closing = new ClosingRecord { Status = record.Status };
        try
        {
            await host.CloseSessionAsync(
                    launched,
                    new SessionClose(attemptId, launched.Video),
                    closing,
                    sink,
                    secondaryErrors
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The close recorded its failure in secondaryErrors; a failure to end the session does not change the verdict.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            secondaryErrors.Add(ex);
            closing.CleanupFailed = true;
        }

        if (closing.CleanupFailed)
        {
            record.Cleanup = AttemptCleanup.Failed;
        }

        record.SecondaryErrors.AddRange(
            secondaryErrors.Select(cause => ReportError.Of(ErrorSerializer.Serialize(cause), "cleanup"))
        );
        secondaryErrors.Clear();
    }

    /// <summary>
    /// Ends a group attempt that stopped before any member ran (its file would not load, its session would not launch; upstream's
    /// <c>endBeforeMembers</c>). The first member fails with the attempt's error, as an ordinary test whose attempt failed the same way would, and the
    /// rest skip behind it. When the run's interrupt is what stopped it, the attempt is interrupted and every member skips.
    /// </summary>
    private static void EndBeforeMembers(
        AttemptBuilder record,
        IReadOnlyList<TestTargetPair> members,
        ReportError error,
        ISerialHost host,
        Action<ReportSerialMember> finishMember
    )
    {
        record.Error = error;
        if (host.InterruptSignal.IsCancellationRequested)
        {
            record.Status = AttemptStatus.Interrupted;
            var skip = InterruptedMemberSkip(host);
            for (var memberIndex = 0; memberIndex < members.Count; memberIndex++)
            {
                finishMember(SkippedMember(record.Id, memberIndex, members[memberIndex].Test.Id, skip));
            }

            return;
        }

        record.Status = AttemptStatus.Failed;
        for (var memberIndex = 0; memberIndex < members.Count; memberIndex++)
        {
            finishMember(
                memberIndex == 0
                    ? MemberFailedWith(record, 0, members[0].Test.Id, error, AttemptStatus.Failed)
                    : SkippedMember(
                        record.Id,
                        memberIndex,
                        members[memberIndex].Test.Id,
                        PredecessorFailedSkip(members[0].Test.Title)
                    )
            );
        }
    }

    /// <summary>A member that failed with an error of its group attempt's, having run no step of its own (upstream's <c>memberFailedWith</c>).</summary>
    private static ReportSerialMember MemberFailedWith(
        AttemptBuilder record,
        int index,
        string testId,
        ReportError error,
        AttemptStatus status
    ) =>
        new()
        {
            Id = $"{record.Id}:member:{index}",
            Index = index,
            TestId = testId,
            Status = status,
            StartedAt = record.StartedAt,
            Error = error,
        };

    /// <summary>Why a member the run's interrupt kept from running in this group attempt skipped (upstream's <c>interruptedMemberSkip</c>).</summary>
    private static SkipInfo InterruptedMemberSkip(ISerialHost host) =>
        Units.InterruptedSkip(
            host.InterruptSignal,
            new SkipInfo("infrastructure-unavailable", "run interrupted during this group attempt"),
            host.InterruptReason
        );

    private static SkipInfo PredecessorFailedSkip(string? failedTitle)
    {
        var skip = PredecessorFailed(failedTitle);
        return new SkipInfo(skip.Cause, skip.Reason);
    }

    private static ReportSerialMember SkippedMember(string attemptId, int index, string testId, SkipInfo skip) =>
        new()
        {
            Id = $"{attemptId}:member:{index}",
            Index = index,
            TestId = testId,
            Status = AttemptStatus.Skipped,
            StartedAt = DateTimeOffset.UtcNow,
            Skip = SkipOf(skip),
        };

    private static ReportSkip SkipOf(SkipInfo skip) => new(skip.Cause, skip.Reason, skip.Filter, skip.RelatedId);

    private static IReadOnlyList<string> SerialTitlePath(CollectedTest test)
    {
        var titles = Registry.GroupTitles(test.SerialRoot);
        return titles.Count == 0 ? [test.Title] : titles;
    }

    /// <summary>The retry policy's view of a finished group attempt.</summary>
    private static RetryAttempt RetryAttemptOf(ReportSerialAttempt attempt) =>
        new(
            attempt.Status,
            attempt.Error is { } error
                ? new SerializedError(
                    error.Category,
                    error.Code,
                    error.Message,
                    error.Retryable,
                    error.Source,
                    error.Details
                )
                : null
        );

    private static ResultStatus ResultOf(AttemptStatus status) =>
        status switch
        {
            AttemptStatus.Passed => ResultStatus.Passed,
            AttemptStatus.TimedOut => ResultStatus.TimedOut,
            AttemptStatus.Interrupted => ResultStatus.Interrupted,
            AttemptStatus.Skipped => ResultStatus.Skipped,
            _ => ResultStatus.Failed,
        };
}
