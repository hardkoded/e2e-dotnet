// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Reports;

/// <summary>Options for rendering JUnit reports (upstream's <c>JunitReportOptions</c>).</summary>
public sealed record JunitReportOptions
{
    /// <summary>
    /// Where artifact files are located relative to the repository root or CI working directory (such as GitLab's <c>$CI_PROJECT_DIR</c>). When
    /// provided, a test with a failure screenshot gains <c>&lt;system-out&gt;[[ATTACHMENT|&lt;path&gt;]]&lt;/system-out&gt;</c>.
    /// </summary>
    public string? ArtifactsDir { get; init; }
}

/// <summary>
/// The report-1 document as JUnit XML (<c>.e2e/junit.xml</c>). Upstream's <c>report/junit.ts</c>. A serial member answers from its group's attempts.
/// </summary>
public static partial class JunitReport
{
    private sealed class SuiteCounts
    {
        public int Tests;
        public int Failures;
        public int Errors;
        public int Skipped;
        public long TimeMs;
    }

    private enum CaseOutcome
    {
        Passed,
        Failure,
        Error,
        Skipped,
    }

    private sealed record RenderedCase(IReadOnlyList<string> Lines, CaseOutcome Outcome, long DurationMs);

    /// <summary>
    /// Code units XML 1.0 forbids beyond the control range <c>SanitizeRecordedText</c> already replaces: the two noncharacters U+FFFE and U+FFFF,
    /// and a surrogate half without its partner. One of them makes a parser reject the whole document.
    /// </summary>
    [GeneratedRegex(
        @"[\uFFFE\uFFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]",
        RegexOptions.CultureInvariant,
        1000
    )]
    private static partial Regex XmlForbidden();

    /// <summary>
    /// Renders the report-1 document as JUnit XML: one <c>&lt;testsuite&gt;</c> per test file (in report order, so the output is completion-time
    /// independent), one <c>&lt;testcase&gt;</c> per test-target pair, plus a <c>run</c> suite for run-level errors. A pair a test filter left out is
    /// a skipped case naming the filter, so a run the filters left empty still lists its suite. Like every reporter it reads the document, never
    /// runner state, and it can never change run status. Upstream's <c>renderJunitReport</c>.
    /// </summary>
    public static string RenderJunitReport(Report report, JunitReportOptions? options = null)
    {
        var groups = Outcome.GroupsOf(report.Run.SerialGroups);
        Dictionary<string, List<RenderedCase>> byFile = new(StringComparer.Ordinal);
        List<string> fileOrder = [];
        foreach (var result in report.Run.Results)
        {
            if (!Outcome.ListedInCi(result))
            {
                continue;
            }

            if (!byFile.TryGetValue(result.File, out var cases))
            {
                cases = [];
                byFile[result.File] = cases;
                fileOrder.Add(result.File);
            }

            cases.Add(RenderResult(result, groups, options));
        }

        var suites = fileOrder.Select(file => RenderSuite(file, byFile[file])).ToList();
        if (report.Run.Errors.Count > 0)
        {
            suites.Add(RenderSuite("run", [.. report.Run.Errors.Select(RenderRunError)]));
        }

        var total = new SuiteCounts();
        foreach (var suite in suites)
        {
            AddCounts(total, suite.Counts);
        }

        List<string> lines =
        [
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
            $"<testsuites {Attributes([("name", "e2e"), .. CountAttributes(total)])}>",
        ];
        foreach (var suite in suites)
        {
            lines.AddRange(suite.Lines.Select(line => "  " + line));
        }

        lines.Add("</testsuites>");
        return string.Join("\n", lines) + "\n";
    }

    // Escapes text content; every character XML 1.0 forbids becomes U+FFFD. A carriage return is a reference, since a parser reads a raw one as a newline.
    private static string Text(string value) =>
        XmlForbidden()
            .Replace(TextRules.SanitizeRecordedText(value), "\uFFFD")
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("\r", "&#13;", StringComparison.Ordinal);

    // Escapes an attribute value; whitespace is entity-encoded so parsers keep it verbatim.
    private static string Attribute(string value) =>
        Text(value).Replace("\n", "&#10;", StringComparison.Ordinal).Replace("\t", "&#9;", StringComparison.Ordinal);

    // JUnit durations are seconds; three decimals keep millisecond precision.
    private static string Seconds(long ms) => (ms / 1000.0).ToString("F3", CultureInfo.InvariantCulture);

    private static string Attributes(IEnumerable<(string Key, string Value)> pairs) =>
        string.Join(" ", pairs.Select(pair => $"{pair.Key}=\"{Attribute(pair.Value)}\""));

    private static IEnumerable<(string, string)> CountAttributes(SuiteCounts counts) =>
        [
            ("tests", counts.Tests.ToString(CultureInfo.InvariantCulture)),
            ("failures", counts.Failures.ToString(CultureInfo.InvariantCulture)),
            ("errors", counts.Errors.ToString(CultureInfo.InvariantCulture)),
            ("skipped", counts.Skipped.ToString(CultureInfo.InvariantCulture)),
            ("time", Seconds(counts.TimeMs)),
        ];

    private static void AddCase(SuiteCounts counts, RenderedCase rendered)
    {
        counts.Tests++;
        counts.TimeMs += rendered.DurationMs;
        switch (rendered.Outcome)
        {
            case CaseOutcome.Failure:
                counts.Failures++;
                break;
            case CaseOutcome.Error:
                counts.Errors++;
                break;
            case CaseOutcome.Skipped:
                counts.Skipped++;
                break;
        }
    }

    private static void AddCounts(SuiteCounts total, SuiteCounts part)
    {
        total.Tests += part.Tests;
        total.Failures += part.Failures;
        total.Errors += part.Errors;
        total.Skipped += part.Skipped;
        total.TimeMs += part.TimeMs;
    }

    // <failure> for a product verdict, <error> for anything else that prevented one.
    private static CaseOutcome VerdictElement(ReportError? error) =>
        error is null || error.Category == ErrorCategory.Test ? CaseOutcome.Failure : CaseOutcome.Error;

    private static string ElementName(CaseOutcome outcome) => outcome == CaseOutcome.Failure ? "failure" : "error";

    // `failed as expected: <reason>` and the covered error, for a passing case whose `test.fail` mark covered its failure.
    private static string? ExpectedNote(ReportResult result)
    {
        var mark = result.Attempts.LastOrDefault()?.ExpectedFailure;
        return mark?.Error is null
            ? null
            : $"failed as expected: {mark.Reason}\n{mark.Error.Code}: {mark.Error.Message}";
    }

    // The <system-out> element holding the lines, or nothing when there are none.
    private static List<string> SystemOut(IReadOnlyList<string> lines) =>
        lines.Count == 0 ? [] : [$"  <system-out>{Text(string.Join("\n", lines))}</system-out>"];

    // The told attempt's failure screenshot as a path below the artifacts directory, when both are known.
    private static string? ScreenshotAttachment(AttemptView told, JunitReportOptions? options)
    {
        if (options?.ArtifactsDir is null)
        {
            return null;
        }

        var shot = FailureText.FailureScreenshot(told);
        return shot?.Path is null ? null : PosixJoin(options.ArtifactsDir, shot.Path);
    }

    // path.posix.join: normalizes `.` and empty segments, and `..` where it can.
    private static string PosixJoin(string left, string right)
    {
        List<string> parts = [];
        var rooted = left.StartsWith('/');
        foreach (var segment in (left + "/" + right).Split('/'))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == ".." && parts.Count > 0 && parts[^1] != "..")
            {
                parts.RemoveAt(parts.Count - 1);
            }
            else if (segment != ".." || !rooted)
            {
                parts.Add(segment);
            }
        }

        var joined = string.Join("/", parts);
        return rooted ? "/" + joined
            : joined.Length == 0 ? "."
            : joined;
    }

    private static RenderedCase RenderResult(
        ReportResult result,
        IReadOnlyDictionary<string, ReportSerialGroup> groups,
        JunitReportOptions? options
    )
    {
        var final = Outcome.Of(result, groups);
        // The agent joins the name only when it is not `default`, so a suite that never names one keeps the case names its CI history is keyed on.
        var agent = result.Agent == "default" ? "" : $" [{result.Agent}]";
        var open =
            "<testcase "
            + Attributes([
                (
                    "name",
                    $"{string.Join(" > ", result.TitlePath)}{ReportFormat.RepeatSuffix(result.Repeat)} [{result.TargetId}]{agent}"
                ),
                ("classname", result.File),
                ("time", Seconds(final.DurationMs)),
            ]);
        var expected = ExpectedNote(result);
        switch (result.Status)
        {
            case ResultStatus.Passed:
            {
                if (expected is null)
                {
                    return new RenderedCase([$"{open}/>"], CaseOutcome.Passed, final.DurationMs);
                }

                // A test.fail pass failed as expected; its failure screenshot shows that failure.
                var attachment = ScreenshotAttachment(FailureText.ToldAttempt(result, final), options);
                List<string> lines = [expected, .. attachment is null ? [] : new[] { $"[[ATTACHMENT|{attachment}]]" }];
                return new RenderedCase(
                    [$"{open}>", .. SystemOut(lines), "</testcase>"],
                    CaseOutcome.Passed,
                    final.DurationMs
                );
            }

            case ResultStatus.Flaky:
            {
                var count = final.FailedAttempts;
                var note =
                    $"flaky: {count.ToString(CultureInfo.InvariantCulture)} failed attempt{(count == 1 ? "" : "s")} before passing";
                var attachment = ScreenshotAttachment(FailureText.ToldAttempt(result, final), options);
                List<string> lines =
                [
                    note,
                    .. expected is null ? [] : new[] { expected },
                    .. attachment is null ? [] : new[] { $"[[ATTACHMENT|{attachment}]]" },
                ];
                return new RenderedCase(
                    [$"{open}>", .. SystemOut(lines), "</testcase>"],
                    CaseOutcome.Passed,
                    final.DurationMs
                );
            }

            case ResultStatus.Skipped
            or ResultStatus.Interrupted:
            {
                // JUnit has no interrupted outcome; a test the run stopped reached no verdict, so it reads as skipped with why.
                var message =
                    result.Status == ResultStatus.Skipped
                        ? SkippedMessage(result)
                        : "interrupted: " + (final.Final.Error?.Message ?? "the run was stopped");
                return new RenderedCase(
                    [$"{open}>", $"  <skipped {Attributes([("message", message)])}/>", "</testcase>"],
                    CaseOutcome.Skipped,
                    final.DurationMs
                );
            }

            default:
            {
                var told = FailureText.ToldAttempt(result, final);
                var error = told.Error;
                var element = VerdictElement(error);
                var name = ElementName(element);
                var status = FailureText.KebabName(result.Status);
                var message = error?.Message ?? status;
                var type = error?.Code ?? status;
                var body = error is null ? status : ErrorBody(error, FailureText.FailedStepOf(told)?.Step.Actor);
                var attachment = ScreenshotAttachment(told, options);
                List<string> lines = attachment is null ? [] : [$"[[ATTACHMENT|{attachment}]]"];
                return new RenderedCase(
                    [
                        $"{open}>",
                        $"  <{name} {Attributes([("message", message), ("type", type)])}>{Text(body)}</{name}>",
                        .. SystemOut(lines),
                        "</testcase>",
                    ],
                    element,
                    final.DurationMs
                );
            }
        }
    }

    // A run-level error never becomes a result, so it gets a case of its own in a `run` suite: a startup failure such as APP_UNREACHABLE is then
    // visible in CI without opening the JSON report.
    private static RenderedCase RenderRunError(ReportError error)
    {
        var phase = error.Phase is null ? "" : " (" + FailureText.PhaseText(error.Phase.Value) + ")";
        return new RenderedCase(
            [
                "<testcase "
                    + Attributes([("name", error.Code + phase), ("classname", "run"), ("time", "0.000")])
                    + ">",
                $"  <error {Attributes([("message", error.Message), ("type", error.Code)])}>{Text($"{FailureText.KebabName(error.Category)} error {ErrorBody(error)}")}</error>",
                "</testcase>",
            ],
            CaseOutcome.Error,
            0
        );
    }

    private static (List<string> Lines, SuiteCounts Counts) RenderSuite(string name, IReadOnlyList<RenderedCase> cases)
    {
        var counts = new SuiteCounts();
        foreach (var rendered in cases)
        {
            AddCase(counts, rendered);
        }

        List<string> lines = [$"<testsuite {Attributes([("name", name), .. CountAttributes(counts)])}>"];
        foreach (var rendered in cases)
        {
            lines.AddRange(rendered.Lines.Select(line => "  " + line));
        }

        lines.Add("</testsuite>");
        return (lines, counts);
    }

    /// <summary>Upstream's <c>errorBody</c>: <c>CODE (phase): message</c>, with the session the failed step ran on when it is not the test's own.</summary>
    internal static string ErrorBody(ReportError error, string? actor = null)
    {
        var phase = error.Phase is null ? "" : " (" + FailureText.PhaseText(error.Phase.Value) + ")";
        return error.Code + phase + (actor is null ? "" : " on " + actor) + ": " + error.Message;
    }

    /// <summary>Upstream's <c>skippedMessage</c>: why a result was skipped, its reason, after the test filter's name when one left it out.</summary>
    internal static string SkippedMessage(ReportResult result)
    {
        var reason = result.Skip?.Reason ?? "skipped";
        return result.Skip?.Filter is null ? reason : "left out by filter " + result.Skip.Filter + ": " + reason;
    }

    /// <summary>
    /// Upstream's <c>attachmentBase</c>: where <see cref="FinishedRun.ArtifactsRoot"/> sits relative to the directory GitLab resolves attachment paths
    /// against, <c>$CI_PROJECT_DIR</c> when set, else the project root. Null when the artifacts are outside it, since GitLab cannot serve those.
    /// </summary>
    internal static string? AttachmentBase(FinishedRun run)
    {
        var variable = Environment.GetEnvironmentVariable("CI_PROJECT_DIR");
        var baseDirectory = string.IsNullOrWhiteSpace(variable) ? run.ProjectRoot : variable;
        if (
            string.Equals(
                Paths.RealPathOfExisting(baseDirectory),
                Paths.RealPathOfExisting(run.ArtifactsRoot),
                StringComparison.Ordinal
            )
        )
        {
            return ".";
        }

        var relative = Paths.RelativeToProjectRoot(baseDirectory, run.ArtifactsRoot);
        return relative is null ? null : WriteReport.ToPosixPath(relative);
    }
}
