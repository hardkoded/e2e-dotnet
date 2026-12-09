// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.OpenSession;

namespace E2E.Tests.SerialRecord;

/// <summary>
/// The <c>SerialHost</c> object literal of <c>tests/unit/serial-record.test.ts</c>: a host over a stub engine whose attempt, announcements and
/// records the test supplies. The session it launches and closes is a real one over <see cref="HostFakeEngine"/>
/// (upstream's <c>createEngineSession({ engine: stubEngine('web') })</c>).
/// </summary>
internal sealed class SerialTestHost(
    ResolvedTarget target,
    string artifactsRoot,
    string runId,
    CancellationToken interruptSignal,
    RealmManager realms
) : ISerialHost
{
    private readonly EngineSessions _sessions = new(
        new EngineSessionsOptions
        {
            Handle = E2E.Engine.EngineHandleAdapter.ToHandle(new HostFakeEngine()),
            TargetName = target.Name,
            RunId = runId,
            Start = new EngineStartOptions { TargetName = target.Name, RunId = runId },
        }
    );

    public ResolvedTarget Target => target;

    public string ArtifactsRoot => artifactsRoot;

    public string? RerunDir => null;

    public string RunId => runId;

    public IArtifactStore? ArtifactStore => null;

    public CancellationToken InterruptSignal => interruptSignal;

    public SkipInfo? InterruptReason => null;

    public bool CanRetry => true;

    public RealmManager Realms => realms;

    /// <summary>Runs before the session of an attempt launches; throw to fail the launch.</summary>
    public Action? OnLaunch { get; init; }

    public required Func<
        TestTargetPair,
        RegisteredTest,
        E2E.Realm,
        int,
        Task<ReportAttempt>
    > OnRunAttempt { get; init; }

    public ISuiteAttemptSession? SuiteAttemptFor(LaunchedSession session) => null;

    public required Action<ReportResult> OnEmit { get; init; }

    public required Action<ReportSerialGroup> OnEmitSerialGroup { get; init; }

    public required Action<string, ReportSerialAttempt> OnSerialAttemptFinished { get; init; }

    public async Task<LaunchedSession> LaunchSessionAsync(
        SessionPlan plan,
        string attemptId,
        string artifactsDir,
        CancellationToken signal
    )
    {
        OnLaunch?.Invoke();
        return await _sessions
            .LaunchSessionAsync(
                plan,
                attemptId,
                artifactsDir,
                new EngineAttemptSinks
                {
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                    Ledger = [],
                },
                signal
            )
            .ConfigureAwait(false);
    }

    public Task CloseSessionAsync(
        LaunchedSession session,
        SessionClose close,
        ClosingRecord record,
        IArtifactSink sink,
        List<Exception> secondaryErrors
    ) => _sessions.CloseSessionAsync(session, close, record, sink, secondaryErrors);

    public Task<ReportAttempt> RunAttemptAsync(
        TestTargetPair pair,
        RegisteredTest registered,
        E2E.Realm realm,
        int attemptIndex,
        AttemptContext context
    ) => OnRunAttempt(pair, registered, realm, attemptIndex);

    public void Emit(ReportResult result) => OnEmit(result);

    public void PairStarted(TestTargetPair pair) { }

    public void EmitSerialGroup(ReportSerialGroup group) => OnEmitSerialGroup(group);

    public void SerialMemberFinished(string groupId, SerialAttemptStart attempt, ReportSerialMember member) { }

    public void SerialAttemptFinished(string groupId, ReportSerialAttempt attempt) =>
        OnSerialAttemptFinished(groupId, attempt);
}
