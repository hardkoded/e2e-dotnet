// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using E2E.Engine;
using E2E.Internal;
using ArtifactRecord = E2E.Reports.ArtifactRecord;

namespace E2E;

/// <summary>Where one attempt's trace page goes, and which attempts keep one.</summary>
/// <param name="Keep">Which verdicts keep the page, from the attempt's <c>trace</c> mode; null when the mode keeps none for this attempt.</param>
/// <param name="AttemptDir">The attempt's artifact directory, <c>&lt;results&gt;/&lt;test&gt;/attempt-&lt;n&gt;</c>, or <c>&lt;results&gt;/&lt;test&gt;/rerun-&lt;n&gt;/attempt-&lt;n&gt;</c> in a <c>--last-failed</c> rerun.</param>
/// <param name="CacheDir">The replay cache directory when a <see cref="FileStepCache"/> holds the cache.</param>
/// <param name="RerunDir">The rerun's directory inside the test's, when the run is a <c>--last-failed</c> rerun.</param>
/// <param name="Hosted">True for a hosted session, whose attempt directory is the page's own (<c>results/host/&lt;segment&gt;</c>), as upstream's is.</param>
internal sealed record TraceOutput(
    Keep? Keep,
    string AttemptDir,
    string? CacheDir,
    string? RerunDir = null,
    bool Hosted = false
)
{
    /// <summary>The test's directory under the results directory, where the page goes beside the attempts.</summary>
    public string TestDir =>
        Hosted ? Path.TrimEndingDirectorySeparator(AttemptDir)
        : RerunDir is null ? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AttemptDir))!
        : Path.GetDirectoryName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AttemptDir))!)!;

    /// <summary>The attempt's directory below the test's, as a report path: <c>attempt-&lt;n&gt;</c>, with the rerun's directory before it in a rerun.</summary>
    public string AttemptPath =>
        Hosted ? ""
        : RerunDir is null ? Path.GetFileName(AttemptDir)
        : RerunDir + "/" + Path.GetFileName(AttemptDir);

    /// <summary>The results directory.</summary>
    public string ResultsRoot =>
        Hosted ? Path.GetDirectoryName(Path.GetDirectoryName(TestDir)!)! : Path.GetDirectoryName(TestDir)!;
}

/// <summary>
/// The in-memory report of one attempt, which the trace page reads. The port has no <c>report.json</c>: the session builds this from
/// the records it keeps (the step timeline, the environment facts, the attempt's artifacts), adds it to the test's other attempts in
/// <see cref="RunReport"/>, and hands the result to <see cref="TracePages.WriteTracePagesAsync"/>. Upstream builds the same page from
/// the report of the whole run.
/// </summary>
internal static class AttemptReport
{
    internal static readonly string RunId = Guid.CreateVersion7().ToString();

    // Upstream forbids NUL in a title, so no title-only hash input starts with it and none can equal a hashed test id.
    private const char TestIdMark = '\0';

    /// <summary>
    /// The id of the result of the test titled <paramref name="title"/> in <paramref name="file"/>, whose head ends the result's directory
    /// name. It hashes the test id, <see cref="Ids.TestId"/>, behind a NUL mark that no title-only hash input has (the digest is the port's own, as upstream hashes JSON), so two tests with one title in two files keep apart. A session started with no
    /// file hashes the title alone. <paramref name="repeat"/> past the first keys a later repeat apart, as upstream's <c>resultId</c> adds <c>repeat</c>.
    /// </summary>
    public static string ResultId(string? file, string title, string? target = null, int repeat = 0) =>
        Convert.ToHexStringLower(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    (
                        string.IsNullOrEmpty(file)
                            ? string.IsNullOrEmpty(target)
                                ? title
                                : target + "\u0000" + title
                            : TestIdMark
                                + Ids.TestId(file, [title])
                                + (string.IsNullOrEmpty(target) ? "" : "\u0000" + target)
                    )
                        + (
                            repeat == 0
                                ? ""
                                : "\u0000" + repeat.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        )
                )
            )
        );

    /// <summary>
    /// The name of the directory of the test titled <paramref name="title"/> in <paramref name="file"/> under the results directory
    /// (<see cref="ArtifactPaths.ResultSegment"/>). A .NET test has no source file of its own, so the file is the test class: its simple
    /// name reads in the segment and its full name goes into the id.
    /// </summary>
    public static string ResultSegmentOf(string? file, string title, string? target = null, int repeat = 0) =>
        ArtifactPaths.ResultSegment(
            ResultId(file, title, target, repeat),
            file is null ? "" : SimpleName(file),
            [title]
        );

    /// <summary>The name of a type without its namespace and its declaring types.</summary>
    private static string SimpleName(string typeName)
    {
        // A closed generic's full name carries its type arguments, with versions and dots of their own.
        var name = typeName[..(typeName.IndexOfAny(['`', '[']) is var cut and >= 0 ? cut : typeName.Length)];
        return name[(name.LastIndexOfAny(['.', '+']) + 1)..];
    }

    private static string AttemptFile(string directory, string attemptSegment, string file) =>
        attemptSegment.Length == 0 ? directory + "/" + file : directory + "/" + attemptSegment + "/" + file;

    /// <summary>The report of the attempt that ended <paramref name="status"/> with <paramref name="error"/>.</summary>
    public static (Report1Document Report, string ResultId) Build(
        AttemptScope scope,
        TraceOutput output,
        AttemptStatus status,
        Exception? error,
        long durationMs,
        ReportExplore? explore = null,
        FailureEvidence? evidence = null,
        IReadOnlyList<Exception>? cleanupErrors = null,
        ExpectedFailureInfo? expectedFailure = null,
        IReadOnlyList<Exception>? hookErrors = null,
        string skipCause = "explicit",
        string? skipReason = null,
        IReadOnlyList<Exception>? secondaryErrors = null,
        string? errorPhase = null
    )
    {
        var steps = scope.Steps.All();
        var targetScope = scope.TargetScopedResults ? scope.TargetName : null;
        var id = ResultId(scope.TestFile, scope.TestTitle, targetScope, scope.Repeat);
        // The declaring line (upstream's `serializeResult`); the line of the first step stands in for a host that knows none.
        var located = BuildReport.ProjectSource(scope.ProjectRoot, scope.TestSource, scope.TestFile ?? "unknown")
            ?? steps.Select(step => step.Source).OfType<SourceLocation>().FirstOrDefault();
        var directory = Path.GetFileName(output.TestDir);
        var attemptSegment = output.AttemptPath;
        var failed = error is not null && status != AttemptStatus.Passed;
        ReportArtifact[] kept =
        [
            .. scope.Attached.Select(Artifact),
            .. failed && evidence?.Screen is { } screen
                ? new[]
                {
                    new ReportArtifact(
                        screen,
                        "log",
                        AttemptFile(directory, attemptSegment, FailureEvidence.ScreenFile)
                    ),
                }
                : [],
            .. failed && evidence?.Screenshot is { } shot
                ? new[]
                {
                    new ReportArtifact(
                        shot,
                        "screenshot",
                        AttemptFile(directory, attemptSegment, FailureEvidence.ScreenshotFile)
                    ),
                }
                : [],
        ];
        var serialized = error is null
            ? null
            : ErrorSerializer.Serialize(error, scope.ProjectRoot, scope.Redactor.Redact);
        var attempt = new ReportAttempt
        {
            Id = scope.AttemptId,
            StartedAt = scope.StartedAt,
            ExpectedFailure = expectedFailure,
            // A failure outranks the skip; the reason stays beside it (upstream's execute.ts keeps the runtime skip on a failed attempt).
            Skip =
                status == AttemptStatus.Skipped || (failed && skipReason is not null)
                    ? new ReportSkip(
                        skipCause,
                        TextRules.RecordedText(
                            skipReason ?? serialized?.Message ?? "skipped",
                            scope.Redactor.Redact,
                            TextRules.MaxSkipReasonBytes
                        )
                    )
                    : null,
            Status = status,
            DurationMs = durationMs,
            Error = serialized is null ? null : ReportError.Of(serialized, errorPhase),
            Steps = steps,
            Failure = failed ? evidence : null,
            Artifacts =
            [
                .. kept.Select(artifact => artifact with { Size = SizeOf(output.ResultsRoot, artifact.Path) }),
            ],
            Environment = scope.Environment.Read(scope.Redactor.Redact),
            AppLog = scope.Steps.AppLog(),
            // A teardown that threw does not change the verdict: it marks the cleanup failed and adds a cleanup-phase secondary error (upstream's closeSession).
            Cleanup = cleanupErrors is { Count: > 0 } ? AttemptCleanup.Failed : AttemptCleanup.Complete,
            SecondaryErrors =
            [
                // The last failed assertion of a poll the test's timeout cut, told beside the timeout (upstream's recordSecondaryError).
                .. (secondaryErrors ?? []).Select(cause =>
                    ReportError.Of(ErrorSerializer.Serialize(cause, scope.ProjectRoot, scope.Redactor.Redact), "body")
                ),
                // A hook that failed beside the body's error is told in its own phase (upstream's afterEach secondary errors).
                .. (hookErrors ?? []).Select(cause =>
                    ReportError.Of(
                        ErrorSerializer.Serialize(cause, scope.ProjectRoot, scope.Redactor.Redact),
                        "afterEach"
                    )
                ),
                .. (cleanupErrors ?? []).Select(cause =>
                    ReportError.Of(
                        ErrorSerializer.Serialize(cause, scope.ProjectRoot, scope.Redactor.Redact),
                        "cleanup"
                    )
                ),
            ],
        };
        var result = new ReportResult
        {
            Id = id,
            File = located?.File ?? "unknown",
            Source = located ?? new SourceLocation("unknown", 0, 0),
            TitlePath = [scope.TestTitle],
            TargetId = scope.TargetName,
            Platform = scope.EnginePlatform,
            Status = status switch
            {
                AttemptStatus.Passed => ResultStatus.Passed,
                AttemptStatus.TimedOut => ResultStatus.TimedOut,
                AttemptStatus.Interrupted => ResultStatus.Interrupted,
                AttemptStatus.Skipped => ResultStatus.Skipped,
                _ => ResultStatus.Failed,
            },
            Attempts = [attempt],
            Directory = directory,
            Repeat = scope.Repeat,
        };

        // A test run by a framework is named by its class and method, which the host discovers too.
        if (scope.TestFile is { Length: > 0 } testFile && scope.TestMethod is { } method)
        {
            result = result with { TestId = Ids.TestId(testFile, [method]) };
        }

        return (
            new Report1Document(
                new ReportRun(
                    RunId,
                    ModelHttp.PackageVersion(),
                    [
                        new ReportTarget(
                            scope.TargetName,
                            0,
                            scope.EnginePlatform,
                            BuildReport.DescribeTarget(scope.EngineName, scope.EngineVersion),
                            scope.Redactor.Redact(scope.TargetAppIdentity)
                        ),
                    ],
                    [result],
                    explore
                )
                {
                    Limits = ResolvedAgent.RunLimits(scope.Agents.Values),
                }
            ),
            id
        );
    }

    /// <summary>
    /// The report of a serial group whose members shared one session: the group, with its one attempt, and a result for each member (upstream's
    /// <c>newSerialGroup</c> and <c>memberResults</c>, <c>run/serial.ts</c>). A member's result lists no attempts: the group's attempt holds its record.
    /// </summary>
    public static Report1Document BuildSerial(
        AttemptScope scope,
        TraceOutput output,
        AttemptStatus status,
        long durationMs,
        IReadOnlyList<SerialMemberEntry> members,
        FailureEvidence? evidence,
        IReadOnlyList<Exception>? cleanupErrors = null
    )
    {
        var file = scope.TestFile ?? "unknown";
        var directory = Path.GetFileName(output.TestDir);
        var serialId = SerialIdOf(file);
        var groupId = Serial.SerialGroupId(serialId, scope.TargetName, "default", scope.Repeat);
        var failing = members.FirstOrDefault(entry =>
            entry.Member.Status is not (AttemptStatus.Passed or AttemptStatus.Skipped)
        );
        ReportArtifact[] kept =
        [
            .. scope.Attached.Select(Artifact),
            .. failing is not null && evidence?.Screen is { } screen
                ? new[]
                {
                    new ReportArtifact(
                        screen,
                        "log",
                        AttemptFile(directory, output.AttemptPath, FailureEvidence.ScreenFile)
                    ),
                }
                : [],
            .. failing is not null && evidence?.Screenshot is { } shot
                ? new[]
                {
                    new ReportArtifact(
                        shot,
                        "screenshot",
                        AttemptFile(directory, output.AttemptPath, FailureEvidence.ScreenshotFile)
                    ),
                }
                : [],
        ];
        var attempt = new ReportSerialAttempt
        {
            Id = scope.AttemptId,
            Status = status,
            StartedAt = scope.StartedAt,
            DurationMs = durationMs,
            Members = [.. members.Select(entry => entry.Member)],
            Artifacts =
            [
                .. kept.Select(artifact => artifact with { Size = SizeOf(output.ResultsRoot, artifact.Path) }),
            ],
            Environment = scope.Environment.Read(scope.Redactor.Redact),
            Cleanup = cleanupErrors is { Count: > 0 } ? AttemptCleanup.Failed : AttemptCleanup.Complete,
            SecondaryErrors =
            [
                .. (cleanupErrors ?? []).Select(cause =>
                    ReportError.Of(
                        ErrorSerializer.Serialize(cause, scope.ProjectRoot, scope.Redactor.Redact),
                        "cleanup"
                    )
                ),
            ],
        };
        var group = new ReportSerialGroup
        {
            Id = groupId,
            SerialId = serialId,
            File = file,
            TitlePath = [GroupTitle(file)],
            TargetId = scope.TargetName,
            Platform = scope.EnginePlatform,
            MemberTestIds = [.. members.Select(entry => entry.Member.TestId)],
            Status = status switch
            {
                AttemptStatus.Passed or AttemptStatus.Skipped => ResultStatus.Passed,
                AttemptStatus.TimedOut => ResultStatus.TimedOut,
                AttemptStatus.Interrupted => ResultStatus.Interrupted,
                _ => ResultStatus.Failed,
            },
            Attempts = [attempt],
            Repeat = scope.Repeat,
        };
        var results = members
            .Select(entry =>
            {
                var (memberStatus, skip) = Serial.MemberVerdict(group, entry.Member.TestId);
                var located = BuildReport.ProjectSource(scope.ProjectRoot, entry.Source, file)
                    ?? entry.Member.Steps.Select(step => step.Source).OfType<SourceLocation>().FirstOrDefault();
                return new ReportResult
                {
                    Id = ResultId(
                        scope.TestFile,
                        entry.Title,
                        scope.TargetScopedResults ? scope.TargetName : null,
                        scope.Repeat
                    ),
                    File = located?.File ?? file,
                    Source = located ?? new SourceLocation(file, 0, 0),
                    TitlePath = [entry.Title],
                    TargetId = scope.TargetName,
                    Platform = scope.EnginePlatform,
                    Status = memberStatus,
                    Skip = skip,
                    TestId = entry.Member.TestId,
                    SerialGroupId = groupId,
                    Directory = directory,
                    Repeat = scope.Repeat,
                };
            })
            .ToList();
        return new Report1Document(
            new ReportRun(
                RunId,
                ModelHttp.PackageVersion(),
                [
                    new ReportTarget(
                        scope.TargetName,
                        0,
                        scope.EnginePlatform,
                        BuildReport.DescribeTarget(scope.EngineName, scope.EngineVersion),
                        scope.Redactor.Redact(scope.TargetAppIdentity)
                    ),
                ],
                results,
                null
            )
            {
                Limits = ResolvedAgent.RunLimits(scope.Agents.Values),
                SerialGroups = [group],
            }
        );
    }

    /// <summary>The id of the serial group of the test file <paramref name="file"/>, which holds one group (upstream's <c>serialId</c>).</summary>
    public static string SerialIdOf(string file) => "serial::" + Ids.TestId(file, [GroupTitle(file)]);

    // The group is named by its class: a .NET serial group is a [Serial] fixture, which upstream's describe.serial is.
    private static string GroupTitle(string file) => SimpleName(file);

    // The size of a file the attempt kept, which the run's usage adds up; null for a link and for a file that cannot be read.
    private static long? SizeOf(string resultsRoot, string? path)
    {
        try
        {
            return path is null ? null
                : new FileInfo(Path.Combine(resultsRoot, path)) is { Exists: true } file ? file.Length
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    // The kept file or link, as the sink registered it: its path already starts at the results directory, as upstream's records do.
    internal static ReportArtifact Artifact(ArtifactRecord record) =>
        new(
            record.Id,
            record.Kind.ToString().ToLowerInvariant(),
            record.Path,
            record.Url,
            record.StartedAt,
            Redaction: record.Redaction,
            Ref: record.Ref,
            Producer: record.Producer,
            Actor: record.Actor
        );
}
