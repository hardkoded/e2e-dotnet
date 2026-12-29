// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Reports;

/// <summary>
/// An artifact a test owns: one its own records name, or, for a serial member, one the group attempt made that no member's records name,
/// such as the group's video (<see cref="Shared"/>). Upstream's <c>OwnedArtifact</c> (<c>report/outcome.ts</c>).
/// </summary>
internal sealed record OwnedArtifact(ArtifactRecord Artifact, bool Shared);

/// <summary>One attempt as a reporter reads it: what stopped it, the steps up to there, and what it left behind (upstream's <c>AttemptView</c>).</summary>
internal sealed class AttemptView
{
    /// <summary>The attempt's id; for a serial member, its member record's. Null when the test never ran here.</summary>
    public string? Id { get; init; }

    /// <summary>When the attempt (for a serial member, its own part of it) started; null when the test never ran here.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>Whether the test itself ran in this attempt: false for a serial member the group attempt never reached.</summary>
    public bool Ran { get; init; } = true;

    public AttemptStatus Status { get; init; }

    /// <summary>How long the attempt ran; for a serial member, the member's own part of it.</summary>
    public long DurationMs { get; init; }

    /// <summary>This attempt's member records are not the verdict: the retry was interrupted, or it never reached its members.</summary>
    public bool Cut { get; init; }

    public ReportError? Error { get; init; }

    public IReadOnlyList<ReportStep> Steps { get; init; } = [];

    /// <summary>What the app logged during the attempt (for a serial member, during its part of it), each line with its step.</summary>
    public IReadOnlyList<AppLogRecord> AppLog { get; init; } = [];

    /// <summary>What the runner saw when the failure landed, when it captured anything.</summary>
    public FailureEvidence? Failure { get; init; }

    /// <summary>The attempt's own artifacts; for a serial member, the group attempt's.</summary>
    public IReadOnlyList<ArtifactRecord> Artifacts { get; init; } = [];

    /// <summary>
    /// The artifacts that belong to this test, in the attempt's order: all of a plain attempt's. A serial member gets the ones its own records name
    /// and the group attempt's that no member's records name, marked shared; never a sibling's. Empty for a member the attempt never reached.
    /// Worked out when read.
    /// </summary>
    public IReadOnlyList<OwnedArtifact> Owned => field ??= OwnedOf?.Invoke() ?? [];

    internal Func<IReadOnlyList<OwnedArtifact>>? OwnedOf { get; init; }

    /// <summary>What else failed after the error: a teardown hook, the engine's cleanup.</summary>
    public IReadOnlyList<ReportError> SecondaryErrors { get; init; } = [];

    /// <summary>What the engine said the attempt ran on; for a serial member, the group attempt's.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>Why the body skipped itself; on a failed attempt, a skip the failure outranked.</summary>
    public SkipInfo? Skip { get; init; }

    /// <summary>The view of a plain attempt: all its artifacts are its own. .NET-only, so a reader that takes a view can be handed an attempt.</summary>
    public static AttemptView Of(ReportAttempt attempt) =>
        new()
        {
            Id = attempt.Id,
            StartedAt = attempt.StartedAt,
            Ran = true,
            OwnedOf = () => [.. attempt.Artifacts.Select(artifact => new OwnedArtifact(artifact, false))],
            Status = attempt.Status,
            DurationMs = attempt.DurationMs,
            Cut = false,
            Error = attempt.Error,
            Steps = attempt.Steps,
            AppLog = attempt.AppLog ?? [],
            Failure = attempt.Failure,
            Artifacts = attempt.Artifacts,
            SecondaryErrors = attempt.SecondaryErrors,
            Environment = attempt.Environment,
            Skip = attempt.Skip,
            ExpectedFailure = attempt.ExpectedFailure,
        };

    /// <summary>Views an attempt (see <see cref="Of(ReportAttempt)"/>).</summary>
    public static implicit operator AttemptView(ReportAttempt attempt) => Of(attempt);

    /// <summary>The <c>test.fail</c> mark of a plain attempt. A serial member has none (upstream's views carry none).</summary>
    public ExpectedFailureRecord? ExpectedFailure { get; init; }
}

/// <summary>
/// What one result left behind, wherever the report keeps it (upstream's <c>Outcome</c>, <c>report/outcome.ts</c>). A serial member's result carries no
/// attempts of its own: its error, duration, and steps live on the group's attempts, keyed by test id. Every other result answers from its own attempts.
/// </summary>
/// <param name="DurationMs">The verdict attempt's duration.</param>
/// <param name="Final">The final attempt: the verdict of a failed test, the passing retry of a flaky one.</param>
/// <param name="Verdict">
/// The last attempt that reached the result's verdict, so a retry the run interrupted does not stand for it; otherwise the final one.
/// </param>
/// <param name="LastFailed">The last attempt before the final one that did not pass, when there was one: what a flaky test hit.</param>
/// <param name="Attempts">Every attempt in order, so a page can say whether they failed alike.</param>
/// <param name="FailedAttempts">Attempts that did not pass before the final one; what a flaky pass cost.</param>
internal sealed record Outcome(
    long DurationMs,
    AttemptView Final,
    AttemptView Verdict,
    AttemptView? LastFailed,
    IReadOnlyList<AttemptView> Attempts,
    int FailedAttempts
)
{
    /// <summary>
    /// Whether a file for CI (JUnit, CTRF) lists the result: the run selected it, or a test filter left it out, which reads as a skip naming the
    /// filter. Other unselected results are report-only. Upstream's <c>listedInCi</c>.
    /// </summary>
    public static bool ListedInCi(ReportResult result) => result.Selected || result.Skip?.Filter is not null;

    /// <summary>Whether <paramref name="artifact"/> is an attempt's app log file, <c>logs/&lt;context&gt;.jsonl</c>: a <c>.jsonl</c> download is not. Upstream's <c>isAppLogArtifact</c>.</summary>
    public static bool IsAppLogArtifact(ArtifactRecord artifact) =>
        artifact.Kind == ArtifactKind.Log && artifact.MediaType == "application/x-ndjson";

    /// <summary>What a result that never ran an attempt reads as.</summary>
    private static readonly AttemptView NoAttempt = new() { Ran = false, Status = AttemptStatus.Skipped };

    /// <summary>Upstream's <c>outcome()</c>: <paramref name="groups"/> are the run's serial groups by id.</summary>
    public static Outcome Of(ReportResult result, IReadOnlyDictionary<string, ReportSerialGroup>? groups = null)
    {
        var views = AttemptViews(result, groups);
        var final = views.LastOrDefault() ?? NoAttempt;
        var verdict = views.LastOrDefault(view => !view.Cut && ReachedVerdict(result.Status, view.Status)) ?? final;
        // Upstream's failures: the attempts before the final one that ran their own body and did not pass.
        var failures = views
            .Take(Math.Max(0, views.Count - 1))
            .Where(view => view.Ran && IsFailedStatus(view.Status))
            .ToList();
        return new Outcome(verdict.DurationMs, final, verdict, failures.LastOrDefault(), views, failures.Count);
    }

    /// <summary>Upstream's <c>outcome()</c> over a report's serial groups.</summary>
    public static Outcome Of(ReportResult result, Report report) => Of(result, GroupsOf(report.Run.SerialGroups));

    /// <summary>The serial groups by id, as upstream's reporters key them.</summary>
    public static Dictionary<string, ReportSerialGroup> GroupsOf(IEnumerable<ReportSerialGroup> groups) =>
        groups.ToDictionary(group => group.Id, StringComparer.Ordinal);

    // The result's attempts as views; a serial member's from its group, keyed by test id.
    private static List<AttemptView> AttemptViews(
        ReportResult result,
        IReadOnlyDictionary<string, ReportSerialGroup>? groups
    )
    {
        if (result.SerialGroupId is not { } groupId)
        {
            return [.. result.Attempts.Select(attempt => AttemptView.Of(attempt))];
        }

        var attempts = groups is not null && groups.TryGetValue(groupId, out var group) ? group.Attempts : [];
        return
        [
            .. attempts.Select(
                (attempt, index) =>
                {
                    var member = attempt.Members.FirstOrDefault(candidate => candidate.TestId == result.TestId);
                    // A hook can explain a skip. A sibling's failure belongs only to that sibling.
                    var hideGroupError =
                        member?.Status == AttemptStatus.Passed
                        || (member?.Status == AttemptStatus.Skipped && member.Skip?.Cause != SkipCause.HookFailed);
                    var ran = member is not null && member.Ran;
                    return new AttemptView
                    {
                        Id = member?.Id,
                        StartedAt = member?.StartedAt,
                        Ran = ran,
                        OwnedOf = () => ran ? MemberArtifacts(attempt, result.TestId) : [],
                        Status = member?.Status ?? attempt.Status,
                        DurationMs = member?.DurationMs ?? 0,
                        // Older reports lack cutRetry; the model reads a missing one as false, so infer it from the attempt's status as upstream does.
                        Cut = attempt.CutRetry || Retry.IsCutSerialRetry(attempt.Status, index, true),
                        Error = member?.Error ?? (hideGroupError ? null : attempt.Error),
                        Steps = member?.Steps ?? [],
                        AppLog = member?.AppLog ?? [],
                        Failure = member?.Failure,
                        Artifacts = attempt.Artifacts,
                        // The member's own, then the shared session's: its cleanup errors land on the group attempt.
                        SecondaryErrors = [.. member?.SecondaryErrors ?? [], .. attempt.SecondaryErrors],
                        Environment = attempt.Environment,
                        Skip = member?.Skip,
                    };
                }
            ),
        ];
    }

    // The test ids whose records name each artifact of a group attempt: a step's artifact ids, a step as the artifact's producer, a failure's
    // screenshot and screen, and the member whose part of the attempt wrote an app log file, by its id. An artifact no member names is the group's
    // own. Worked out once per attempt.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        ReportSerialAttempt,
        Dictionary<string, HashSet<string>>
    > Owners = new();

    private static Dictionary<string, HashSet<string>> OwnersOf(ReportSerialAttempt attempt) =>
        Owners.GetValue(attempt, _ =>
        {
            var owners = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            void Name(string id, string testId)
            {
                if (!owners.TryGetValue(id, out var set))
                {
                    owners[id] = set = new HashSet<string>(StringComparer.Ordinal);
                }

                set.Add(testId);
            }

            var stepOwner = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var member in attempt.Members)
            {
                foreach (var step in member.Steps)
                {
                    stepOwner[step.Id] = member.TestId;
                    foreach (var id in step.Artifacts)
                    {
                        Name(id, member.TestId);
                    }
                }

                foreach (var id in new[] { member.Failure?.Screenshot, member.Failure?.Screen }.OfType<string>())
                {
                    Name(id, member.TestId);
                }
            }

            foreach (var artifact in attempt.Artifacts)
            {
                if (
                    artifact.Producer.Kind == ArtifactProducerKind.Step
                    && artifact.Producer.StepId is { } stepId
                    && stepOwner.TryGetValue(stepId, out var owner)
                )
                {
                    Name(artifact.Id, owner);
                }

                // An app log file names no step, though a member's part mints its artifact ids from the member's own, `<member id>:artifact:<n>`.
                if (
                    IsAppLogArtifact(artifact)
                    && attempt.Members.FirstOrDefault(member =>
                        artifact.Id.StartsWith(member.Id + ":artifact:", StringComparison.Ordinal)
                    )
                        is { } logged
                )
                {
                    Name(artifact.Id, logged.TestId);
                }
            }

            return owners;
        });

    // A member's own artifacts in a group attempt and the ones no member's records name, in the attempt's order. A sibling's failure screenshot is never a member's.
    private static List<OwnedArtifact> MemberArtifacts(ReportSerialAttempt attempt, string testId)
    {
        var owners = OwnersOf(attempt);
        List<OwnedArtifact> owned = [];
        foreach (var artifact in attempt.Artifacts)
        {
            if (!owners.TryGetValue(artifact.Id, out var named))
            {
                owned.Add(new OwnedArtifact(artifact, true));
            }
            else if (named.Contains(testId))
            {
                owned.Add(new OwnedArtifact(artifact, false));
            }
        }

        return owned;
    }

    /// <summary>Upstream's <c>isFailedStatus</c>: an attempt status that is not passed, skipped, or flaky.</summary>
    private static bool IsFailedStatus(AttemptStatus status) =>
        status is not (AttemptStatus.Passed or AttemptStatus.Skipped);

    /// <summary>Upstream's <c>reachedVerdict</c>: whether an attempt ended the way the result did; a failure and a timeout are one verdict.</summary>
    private static bool ReachedVerdict(ResultStatus result, AttemptStatus attempt) =>
        result is ResultStatus.Failed or ResultStatus.TimedOut
            ? attempt is AttemptStatus.Failed or AttemptStatus.TimedOut
            : result.ToString() == attempt.ToString();
}
