// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Internal;
using static E2E.Reports.FailureText;
using static E2E.Reports.JunitReport;

namespace E2E.Reports;

/// <summary>Options for rendering CTRF reports (upstream's <c>CtrfReportOptions</c>).</summary>
public sealed record CtrfReportOptions
{
    /// <summary>
    /// Where artifact files are, relative to the project root (or <c>$CI_PROJECT_DIR</c>). Without it, an artifact that has only a local file is left
    /// out of the attachments, since the file's path would mean nothing to a reader.
    /// </summary>
    public string? ArtifactsDir { get; init; }

    /// <summary>
    /// The run's redaction (<see cref="FinishedRun.Redact"/>), applied a second time to every text the file copies from the report, before and after
    /// terminal controls are replaced, since the file is made to be sent to other services. A local link it would change is left out rather than broken.
    /// </summary>
    public Func<string, string>? Redact { get; init; }
}

/// <summary>
/// The report-1 document as <c>.e2e/ctrf.json</c>, in the Common Test Report Format (https://ctrf.io), so any CTRF consumer reads e2e results without
/// knowing e2e. It reads the document only, as the JUnit report does: no test source, no app output, and no CI variable but <c>CI_PROJECT_DIR</c>,
/// which the JUnit report resolves artifact paths against too. Upstream's <c>report/ctrf.ts</c>. A serial member answers from its group's attempts.
/// </summary>
public static partial class CtrfReport
{
    /// <summary>The CTRF version every document claims. Pre-1.0 minors may break consumers, so moving it is its own change.</summary>
    private const string SpecVersion = "0.3.0";

    /// <summary>The one key e2e's data sits under in every CTRF <c>extra</c>, owner-prefixed as the spec asks.</summary>
    private const string Extra = "e2e-inc.e2e";

    // JSON.stringify(document, null, 2): two-space indent, LF line ends whatever the host, and no \u escapes for HTML characters.
    private static readonly JsonSerializerOptions WireOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [GeneratedRegex(@"^https?://", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex HttpUrl();

    /// <summary>
    /// Renders the report-1 document as a CTRF 0.3.0 document: one test per <c>&lt;testcase&gt;</c> of <c>junit.xml</c> outside its <c>run</c> suite,
    /// each standing for one attempt with the ones before it in <c>retryAttempts</c>. A run-level error never becomes a test: the spec says global
    /// errors must not be counted as test results, so each one is an entry of <c>results.errors</c>, and the run's exit code stays the signal that it
    /// failed. Like every reporter it reads the document, never runner state, and it can never change run status. Upstream's <c>renderCtrfReport</c>.
    /// </summary>
    public static string RenderCtrfReport(Report report, CtrfReportOptions? options = null)
    {
        options ??= new CtrfReportOptions();
        var run = report.Run;
        var redact = options.Redact;

        // Redacted before and after the controls go: taking one out can join the two halves of a value (upstream's recordedText).
        Func<string, string> clean = redact is null
            ? TextRules.SanitizeRecordedText
            : text => TextRules.RecordedText(text, redact);
        List<JsonObject> tests = [];
        var groups = Outcome.GroupsOf(run.SerialGroups);
        foreach (var result in run.Results.Where(Outcome.ListedInCi))
        {
            tests.Add(RenderResult(result, groups, options, clean));
        }

        int Count(string status) => tests.Count(test => (string?)test["status"] == status);
        var start = Epoch(run.StartedAt) ?? 0;
        var stop = Epoch(run.FinishedAt) ?? start;
        var summary = new JsonObject
        {
            ["tests"] = tests.Count,
            ["passed"] = Count("passed"),
            ["failed"] = Count("failed"),
            ["skipped"] = Count("skipped"),
            ["pending"] = Count("pending"),
            ["other"] = Count("other"),
            ["flaky"] = tests.Count(test => (bool?)test["flaky"] == true),

            // A suite is a collected test file, the first entry of each test's `suite`.
            ["suites"] = tests.Select(test => (string?)test["suite"]![0]).Distinct(StringComparer.Ordinal).Count(),
            ["start"] = start,
            ["stop"] = stop,
        };
        if (run.DurationMs is { } duration)
        {
            summary["duration"] = duration;
        }

        var results = new JsonObject
        {
            ["tool"] = new JsonObject { ["name"] = "e2e", ["version"] = clean(run.Runner.Version) },
            ["summary"] = summary,
            ["tests"] = new JsonArray([.. tests]),
            ["environment"] = Environment(run, clean),
        };
        if (run.Errors.Count > 0)
        {
            results["errors"] = new JsonArray([
                .. run.Errors.Select(error =>
                    (JsonNode)
                        new JsonObject
                        {
                            ["message"] = clean(ErrorBody(error)),
                            ["extra"] = Under(
                                new JsonObject
                                {
                                    ["code"] = clean(error.Code),
                                    ["category"] = KebabName(error.Category),
                                    ["phase"] = error.Phase is { } phase ? PhaseText(phase) : null,
                                }
                            ),
                        }
                ),
            ]);
        }

        var usage = new JsonObject { ["modelTokens"] = run.Usage.ModelTokens };
        if (run.Usage.ModelCachedTokens is { } cached)
        {
            usage["modelCachedTokens"] = cached;
        }

        if (run.Usage.EstimatedCostUsd is { } cost)
        {
            usage["estimatedCostUsd"] = cost;
        }

        var document = new JsonObject
        {
            ["reportFormat"] = "CTRF",
            ["specVersion"] = SpecVersion,
            ["reportId"] = run.Id,

            // No top-level runId: CTRF shares it across a run's shards, and run.id is minted per process, so each shard would read as its own run.
            ["timestamp"] = Iso(run.FinishedAt ?? run.StartedAt),
            ["generatedBy"] = "e2e",
            ["results"] = results,
            ["extra"] = Under(
                new JsonObject
                {
                    ["runId"] = run.Id,
                    ["status"] = KebabName(run.Status),
                    ["exitCode"] = run.ExitCode,
                    ["configDigest"] = run.Project.ConfigDigest,
                    ["usage"] = usage,
                }
            ),
        };
        return document.ToJsonString(WireOptions) + "\n";
    }

    /// <summary>A result as one CTRF test standing for its verdict attempt, with the attempts it ran before that as <c>retryAttempts</c>.</summary>
    private static JsonObject RenderResult(
        ReportResult result,
        IReadOnlyDictionary<string, ReportSerialGroup> groups,
        CtrfReportOptions options,
        Func<string, string> clean
    )
    {
        var view = Outcome.Of(result, groups);
        var (before, represented, after) = RepresentedAttempts(view.Attempts, view.Verdict);
        var agent = result.Agent == "default" ? "" : " [" + result.Agent + "]";
        var status = ResultStatusOf(result.Status);

        // A serial member takes the group's status, so whether it was flaky comes from its own records.
        var flaky = result.SerialGroupId is null
            ? result.Status == Reports.ResultStatus.Flaky
            : represented?.Status == AttemptStatus.Passed
                && before.Any(attempt => attempt.Status is AttemptStatus.Failed or AttemptStatus.TimedOut);

        // The represented attempt's mark: a retry the run cut after it set none of its own.
        var expected = represented?.ExpectedFailure;
        var error = represented?.Error;
        string? message = null;
        if (result.Status == Reports.ResultStatus.Skipped)
        {
            message = clean(SkippedMessage(result));
        }
        else if (result.Status == Reports.ResultStatus.Interrupted)
        {
            message = clean("interrupted: " + (view.Final.Error?.Message ?? "the run was stopped"));
        }
        else if (status == "failed")
        {
            // A result with no error of its own (a test that vanished before it ran) says its status, as `junit` does.
            message = clean(error?.Message ?? KebabName(result.Status));
        }

        var files = represented is null ? [] : Attachments(represented, options, clean);
        var steps = represented?.Steps ?? [];
        var extra = new JsonObject();
        if (status == "failed" && error is not null && error.Category != ErrorCategory.Test)
        {
            extra["errorCategory"] = KebabName(error.Category);
        }

        if (expected is not null)
        {
            var mark = new JsonObject { ["reason"] = clean(expected.Reason) };
            if (expected.Error is { } covered)
            {
                mark["code"] = clean(covered.Code);
                mark["message"] = clean(covered.Message);
            }

            extra["expectedFailure"] = mark;
        }

        if (after > 0)
        {
            extra["cutAttempts"] = after;
        }

        if (result.Skip is { } skip)
        {
            extra["skipCause"] = KebabName(skip.Cause);
        }

        var test = new JsonObject { ["testId"] = clean(result.Id) };
        if (represented is not null)
        {
            AttemptFields(test, represented, clean);
        }
        else
        {
            test["duration"] = 0;
        }

        // Upstream spreads the attempt's fields after the status; the keys are the same whatever their order.
        var ordered = new JsonObject
        {
            ["testId"] = test["testId"]!.DeepClone(),
            ["name"] = clean(
                $"{result.File} > {string.Join(" > ", result.TitlePath)}{ReportFormat.RepeatSuffix(result.Repeat)} [{result.TargetId}]{agent}"
            ),
            ["status"] = status,
            ["rawStatus"] = KebabName(result.Status),
        };
        foreach (var (key, value) in test.Where(pair => pair.Key != "testId").ToList())
        {
            ordered[key] = value?.DeepClone();
        }

        ordered["suite"] = new JsonArray([
            .. new[] { result.File }
                .Concat(result.TitlePath.Take(Math.Max(0, result.TitlePath.Count - 1)))
                .Select(text => (JsonNode)clean(text)),
        ]);
        if (message is not null)
        {
            ordered["message"] = message;
        }

        if (status == "failed" && error is not null && represented is not null)
        {
            ordered["trace"] = clean(ErrorBody(error, FailedStepActor(represented)));
        }

        ordered["line"] = result.Source.Line;
        ordered["tags"] = new JsonArray([.. result.Tags.Select(tag => (JsonNode)clean(tag))]);
        ordered["labels"] = new JsonObject
        {
            ["target"] = clean(result.TargetId),
            ["platform"] = clean(result.Platform),
            ["agent"] = clean(result.Agent),
            ["repeat"] = result.Repeat,
        };
        ordered["type"] = result.Kind == ResultKind.Setup ? "setup" : "e2e";
        ordered["filePath"] = clean(result.Source.File);
        if (before.Count > 0)
        {
            ordered["retries"] = before.Count;
            ordered["retryAttempts"] = new JsonArray([
                .. before.Select((attempt, index) => (JsonNode)RenderRetryAttempt(attempt, index + 1, options, clean)),
            ]);
        }

        if (flaky)
        {
            ordered["flaky"] = true;
        }

        if (files.Count > 0)
        {
            ordered["attachments"] = new JsonArray([.. files]);
        }

        if (steps.Count > 0)
        {
            ordered["steps"] = new JsonArray([.. steps.Select(step => (JsonNode)RenderStep(step, clean))]);
        }

        if (extra.Count > 0)
        {
            ordered["extra"] = Under(extra);
        }

        return ordered;
    }

    /// <summary>
    /// The attempt the test object stands for, the test's own attempts before it, and how many of its own come after (retries the run cut). It stands
    /// for the outcome's verdict attempt, the last that reached the result's verdict. A serial group attempt that never reached the member is not its
    /// attempt: when the verdict attempt is one of those (a retry skipped the member), no attempt is represented (the test is rendered from its
    /// status and skip alone, with no timing or evidence of its own), and the ones it ran before are its retryAttempts. Upstream's <c>representedAttempts</c>.
    /// </summary>
    private static (List<AttemptView> Before, AttemptView? Represented, int After) RepresentedAttempts(
        IReadOnlyList<AttemptView> views,
        AttemptView verdict
    )
    {
        var at = -1;
        for (var index = 0; index < views.Count; index++)
        {
            if (ReferenceEquals(views[index], verdict))
            {
                at = index;
                break;
            }
        }

        return at == -1
            ? ([], null, 0)
            : (
                [.. views.Take(at).Where(view => view.Ran)],
                verdict.Ran ? verdict : null,
                views.Skip(at + 1).Count(view => view.Ran)
            );
    }

    /// <summary>An attempt before the represented one as a <c>retryAttempts</c> entry; its error shows only when the attempt itself ended on it.</summary>
    private static JsonObject RenderRetryAttempt(
        AttemptView view,
        int number,
        CtrfReportOptions options,
        Func<string, string> clean
    )
    {
        var files = Attachments(view, options, clean);
        var error = EndedOnError(view.Status) ? view.Error : null;
        var attempt = new JsonObject { ["attempt"] = number, ["status"] = AttemptStatusOf(view.Status) };
        AttemptFields(attempt, view, clean);
        if (error is not null)
        {
            attempt["message"] = clean(error.Message);
            attempt["trace"] = clean(ErrorBody(error, FailedStepActor(view)));
        }

        if (files.Count > 0)
        {
            attempt["attachments"] = new JsonArray([.. files]);
        }

        attempt["extra"] = Under(new JsonObject { ["status"] = KebabName(view.Status) });
        return attempt;
    }

    /// <summary>A step as a CTRF step, with e2e's own status, kind, timing, session, parent, error code, cache mode and explanation in <c>extra</c>.</summary>
    private static JsonObject RenderStep(ReportStep step, Func<string, string> clean)
    {
        var data = new JsonObject
        {
            ["status"] = KebabName(step.Status),
            ["kind"] = KebabName(step.Kind),
            ["durationMs"] = step.DurationMs,
        };
        if (step.Actor is not null)
        {
            data["actor"] = clean(step.Actor);
        }

        if (step.Parent is { } parent)
        {
            data["parent"] = parent;
        }

        if (step.Error is not null)
        {
            data["code"] = clean(step.Error.Code);
        }

        if (step.Cache is not null)
        {
            data["cache"] = KebabName(step.Cache.Mode);
        }

        if (step.Explanation is not null)
        {
            data["explanation"] = clean(step.Explanation);
        }

        return new JsonObject
        {
            ["name"] = clean(step.Label.Length == 0 ? step.Api : step.Api + " " + step.Label),
            ["status"] = StepStatusOf(step.Status),
            ["extra"] = Under(data),
        };
    }

    /// <summary>
    /// The attempt's artifacts as CTRF attachments. A download is left out: its bytes are what the app served, unredacted unless they were text.
    /// An artifact with nowhere a reader could open it is left out too.
    /// </summary>
    private static List<JsonNode> Attachments(AttemptView view, CtrfReportOptions options, Func<string, string> clean)
    {
        List<JsonNode> files = [];
        foreach (var (artifact, shared) in view.Owned)
        {
            if (artifact.Kind == ArtifactKind.Download)
            {
                continue;
            }

            var where = AttachmentPath(artifact, options);

            // A path the redaction would change holds a secret; a link with a marker in it opens nothing.
            if (where is null || clean(where) != where)
            {
                continue;
            }

            files.Add(
                new JsonObject
                {
                    ["name"] = clean(KebabName(artifact.Kind) + "-" + artifact.Id),
                    ["contentType"] = clean(artifact.MediaType),
                    ["path"] = where,
                    ["extra"] = Under(
                        new JsonObject
                        {
                            ["kind"] = KebabName(artifact.Kind),
                            ["redaction"] = KebabName(artifact.Redaction),
                            ["scope"] = shared ? "serial-group" : null,
                        }
                    ),
                }
            );
        }

        return files;
    }

    /// <summary>Where a reader finds an artifact: its hosted URL, the store's <c>http(s)</c> reference, else its file below <c>ArtifactsDir</c>.</summary>
    private static string? AttachmentPath(ArtifactRecord artifact, CtrfReportOptions options)
    {
        if (artifact.Url is not null)
        {
            return artifact.Url;
        }

        if (artifact.Ref is not null && HttpUrl().IsMatch(artifact.Ref))
        {
            return artifact.Ref;
        }

        if (artifact.Path is null || options.ArtifactsDir is null)
        {
            return null;
        }

        return options.ArtifactsDir == "." ? artifact.Path : options.ArtifactsDir.TrimEnd('/') + "/" + artifact.Path;
    }

    /// <summary>The session the step that ended the attempt ran on, matched as <c>junit</c> matches it.</summary>
    private static string? FailedStepActor(AttemptView view) => FailedStepOf(view)?.Step.Actor;

    /// <summary>An attempt status whose error is its own.</summary>
    private static bool EndedOnError(AttemptStatus status) =>
        status is AttemptStatus.Failed or AttemptStatus.TimedOut or AttemptStatus.Interrupted;

    /// <summary>The attempt's timing and identity fields, absent for a test that never ran.</summary>
    private static void AttemptFields(JsonObject target, AttemptView view, Func<string, string> clean)
    {
        if (view.Id is { Length: > 0 } id)
        {
            target["attemptId"] = clean(id);
        }

        if (Epoch(view.StartedAt) is { } start)
        {
            target["start"] = start;
            target["stop"] = start + view.DurationMs;
        }

        target["duration"] = view.DurationMs;
    }

    /// <summary><c>osPlatform</c> and <c>osRelease</c> from report-1's <c>os</c>, which joins them with a space; redacted before the cut, so no value spans the two.</summary>
    private static JsonObject Environment(ReportRun run, Func<string, string> clean)
    {
        var environment = new JsonObject();
        if (run.Git is { } git)
        {
            environment["commit"] = clean(git.Commit);
            if (git.Branch is not null)
            {
                environment["branchName"] = clean(git.Branch);
            }
        }

        var text = clean(run.Environment.Os);
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        if (space == -1)
        {
            environment["osPlatform"] = text;
        }
        else
        {
            environment["osPlatform"] = text[..space];
            environment["osRelease"] = text[(space + 1)..];
        }

        return environment;
    }

    /// <summary>A result's status as CTRF reads it; <c>rawStatus</c> keeps the word itself.</summary>
    private static string ResultStatusOf(ResultStatus status) =>
        status switch
        {
            Reports.ResultStatus.Passed or Reports.ResultStatus.Flaky => "passed",
            Reports.ResultStatus.Failed or Reports.ResultStatus.TimedOut => "failed",
            Reports.ResultStatus.Skipped => "skipped",
            _ => "other",
        };

    /// <summary>An attempt's status as CTRF reads it: a timeout failed, an interrupted attempt reached no verdict.</summary>
    private static string AttemptStatusOf(AttemptStatus status) =>
        status switch
        {
            AttemptStatus.Passed => "passed",
            AttemptStatus.Failed or AttemptStatus.TimedOut => "failed",
            AttemptStatus.Skipped => "skipped",
            _ => "other",
        };

    /// <summary>A step's status as CTRF reads it: a blocked step ran and was stopped before a verdict, which is not a skip.</summary>
    private static string StepStatusOf(StepStatus status) =>
        status switch
        {
            StepStatus.Passed => "passed",
            StepStatus.Failed or StepStatus.TimedOut => "failed",
            _ => "other",
        };

    /// <summary>Epoch milliseconds of a timestamp; null when there is none.</summary>
    private static long? Epoch(DateTimeOffset? timestamp) =>
        timestamp is null || timestamp.Value == default ? null : timestamp.Value.ToUnixTimeMilliseconds();

    private static string Iso(DateTimeOffset timestamp) =>
        timestamp.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>Data under the one key e2e's data sits under in a CTRF <c>extra</c>; a null member is left out.</summary>
    private static JsonObject Under(JsonObject data)
    {
        foreach (var key in data.Where(pair => pair.Value is null).Select(pair => pair.Key).ToList())
        {
            data.Remove(key);
        }

        return new JsonObject { [Extra] = data };
    }
}
