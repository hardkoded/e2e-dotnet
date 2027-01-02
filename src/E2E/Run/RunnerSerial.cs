// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

internal static partial class Runner
{
    /// <summary>
    /// The pairs of the in-memory serial groups, one unit per outermost <c>describe.serial</c>, members in declaration order (upstream's <c>serialUnit</c> of
    /// <c>run/units.ts</c>). A test outside a serial describe is in no unit.
    /// </summary>
    private static Dictionary<string, List<TestTargetPair>> SerialUnits(
        E2EConfig config,
        RunOptions options,
        ResolvedTarget target,
        IReadOnlyList<RegisteredTest> registered
    )
    {
        var units = new Dictionary<string, List<TestTargetPair>>(StringComparer.Ordinal);
        var titleShared = InMemoryRegistration.SharedScreenshotTitles(options.Tests);
        for (var index = 0; index < registered.Count; index++)
        {
            var test = options.Tests.Tests[index];
            var root = Registry.OutermostSerialGroup(registered[index].Group);
            if (root is null)
            {
                continue;
            }

            if (
                InMemoryRegistration.TargetsOptionOf(test) is { } declaredTargets
                && !declaredTargets.Contains(target.Name, StringComparer.Ordinal)
            )
            {
                continue;
            }

            var file = test.File ?? options.Tests.File;
            var serialId = "serial::" + Ids.TestId(file, Registry.GroupTitles(root));
            if (!units.TryGetValue(serialId, out var members))
            {
                members = [];
                units[serialId] = members;
            }

            var resolved = new ResolvedTestOptions(
                null,
                null,
                [],
                null,
                ["default"],
                null,
                true,
                Retries: config.Retries,
                FailOnAppError: InMemoryRegistration.FailOnAppErrorOptionOf(options.Tests.Tests[index])
            );
            members.Add(
                new TestTargetPair
                {
                    Test = new CollectedTest
                    {
                        Kind = TestKind.Test,
                        Title = registered[index].Title,
                        TitlePath = registered[index].TitlePath,
                        DeclarationIndex = index,
                        File = file,
                        Id = Ids.TestId(file, registered[index].TitlePath),
                        SerialId = serialId,
                        SerialRoot = root,
                        ScreenshotTitleShared = titleShared[index],
                        Options = resolved,
                    },
                    Target = target,
                    Agent = "default",
                    Options = resolved,
                    Disposition = Disposition.Run,
                }
            );
        }

        return units;
    }

    /// <summary>
    /// The host a serial group of an in-memory run borrows from the runner (upstream's <c>SerialHost</c>, which its worker builds over the engine): it
    /// launches the group's session on the run's engine, runs a member's test on it, closes it, and hands the results and group records back to the run.
    /// </summary>
    private sealed class InMemorySerialHost(
        E2EConfig config,
        RunOptions options,
        PreparedEngines prepared,
        HostReservations reservations,
        ResolvedTarget target,
        RealmManager realms,
        WorkerFixturePool workers,
        BuiltInTarget workerTarget,
        string resultsRoot,
        CancellationToken interrupt,
        CancellationToken signal,
        Func<bool> targetCut,
        Func<SkipInfo?> targetSkip,
        Action<ReportResult> emit,
        Action<ReportSerialGroup> emitGroup,
        Action<Report1Document?, ResolvedConfig?, Exception?, IReadOnlyList<Exception>> memberDone
    ) : ISerialHost
    {
        private static readonly InMemoryTest GroupSession = new("serial group", _ => Task.CompletedTask);

        // The session each launched engine session lives in, until the group closes it.
        private readonly Dictionary<LaunchedSession, (E2ESession Session, InMemoryFixture Fixture)> _launched = new(
            ReferenceEqualityComparer.Instance
        );

        public ResolvedTarget Target => target;

        public string ArtifactsRoot => resultsRoot;

        public string? RerunDir => null;

        public string RunId => AttemptReport.RunId;

        public IArtifactStore? ArtifactStore => options.ArtifactStore ?? config.ArtifactStore;

        public CancellationToken InterruptSignal => interrupt;

        public SkipInfo? InterruptReason => targetSkip();

        public bool CanRetry => true;

        public RealmManager Realms => realms;

        public async Task<LaunchedSession> LaunchSessionAsync(
            SessionPlan plan,
            string attemptId,
            string artifactsDir,
            CancellationToken signal
        )
        {
            var fixture = new InMemoryFixture(config, options, options.Tests.File, prepared, reservations, GroupSession)
            {
                InGroup = true,
                Launcher = true,
                Traced = plan.Traced,
                PlannedVideo = plan.Video,
                GroupSegments = Path.GetRelativePath(resultsRoot, artifactsDir)
                    .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]),
            };
            var session = await fixture.OpenGroupSessionAsync(GroupSession.Title, 1, signal).ConfigureAwait(false);
            var launched = session.LendLaunch();
            _launched[launched] = (session, fixture);
            return launched;
        }

        public async Task CloseSessionAsync(
            LaunchedSession session,
            SessionClose close,
            ClosingRecord record,
            IArtifactSink sink,
            List<Exception> secondaryErrors
        )
        {
            var (holder, _) = _launched[session];
            _launched.Remove(session);
            try
            {
                var videoFailure = await holder
                    .EngineSessions.CloseSessionAsync(session, close, record, sink, secondaryErrors)
                    .ConfigureAwait(false);
                if (videoFailure is not null)
                {
                    secondaryErrors.Add(videoFailure);
                }
            }
            finally
            {
                // The session that launched the group has no verdict of its own: the group's is the attempt's.
                holder.Complete(null, CancellationToken.None);
                await holder.DisposeAsync().ConfigureAwait(false);
            }
        }

        public ISuiteAttemptSession? SuiteAttemptFor(LaunchedSession session)
        {
            var (holder, fixture) = _launched[session];
            return fixture.SuiteSessionOf(workerTarget, holder);
        }

        public async Task<ReportAttempt> RunAttemptAsync(
            TestTargetPair pair,
            RegisteredTest registered,
            Realm realm,
            int attemptIndex,
            AttemptContext context
        )
        {
            var test = options.Tests.Tests[pair.Test.DeclarationIndex];
            var fixture = new InMemoryFixture(config, options, pair.Test.File, prepared, reservations, test)
            {
                TitleShared = pair.Test.ScreenshotTitleShared,
                DeclarationIndex = pair.Test.DeclarationIndex,
                SerialId = pair.Test.SerialId,
                Repeat = pair.Repeat,
                InGroup = true,
                SharedSession = context.Shared,
                MemberId = context.MemberId,
                // The member's sessions keep or drop their videos by the rule of the group's own video (upstream's `video` of `recordings`, which the shared session carries).
                PlannedVideo = _launched.TryGetValue(context.Shared.Session, out var group)
                    ? group.Fixture.PlannedVideo
                    : null,
            };
            Report1Document? document;
            ResolvedConfig? resolved;
            Exception? error;
            IReadOnlyList<Exception> cleanup;
            try
            {
                (_, document, _, resolved, error, cleanup) = await fixture
                    .RunAsync(
                        test,
                        attemptIndex + 1,
                        new AttemptHooks(
                            realms.HooksFor(realm, registered, "beforeEach"),
                            realms.HooksFor(realm, registered, "afterEach")
                        ),
                        workers,
                        workerTarget,
                        signal
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (targetCut())
            {
                // The target's failure cut the member: it ends interrupted, and the group with it.
                return new ReportAttempt
                {
                    Id = Ids.Uuidv7(),
                    StartedAt = DateTimeOffset.UtcNow,
                    Status = AttemptStatus.Interrupted,
                };
            }

            // A member that skipped itself ended with its skip, which is no failure of it or of the run.
            error = error is SkipException ? null : error;
            memberDone(document, resolved, error, cleanup);
            var attempt = document?.Run.Results.SelectMany(result => result.Attempts).LastOrDefault();
            if (attempt is null)
            {
                // The session never started: the member failed with what stopped it.
                return new ReportAttempt
                {
                    Id = Ids.Uuidv7(),
                    StartedAt = DateTimeOffset.UtcNow,
                    Status = AttemptStatus.Failed,
                    Error = ReportError.Of(
                        ErrorSerializer.Serialize(
                            error ?? new TestException("TEST_FAILED", "the member's session did not start")
                        ),
                        "launch"
                    ),
                };
            }

            return error is not null && attempt.Status is AttemptStatus.Passed or AttemptStatus.Skipped
                ? attempt with
                {
                    Status = AttemptStatus.Failed,
                    Error = ReportError.Of(ErrorSerializer.Serialize(error)),
                }
                : attempt;
        }

        public void Emit(ReportResult result) => emit(result);

        public void PairStarted(TestTargetPair pair) { }

        public void EmitSerialGroup(ReportSerialGroup group) => emitGroup(group);

        public void SerialMemberFinished(string groupId, SerialAttemptStart attempt, ReportSerialMember member) { }

        public void SerialAttemptFinished(string groupId, ReportSerialAttempt attempt) { }
    }
}
