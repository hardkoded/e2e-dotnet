// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>
/// The helpers upstream's <c>unit/report-ctrf.test.ts</c> declares at the top of the file (<c>render</c>, <c>doc</c>, <c>tests</c>, <c>artifact</c>), over the
/// builders of <c>tests/helpers/report.ts</c> (<c>reportResult</c>, <c>reportAttempt</c>, <c>reportStep</c>, <c>reportError</c>, <c>reportDocument</c>) and the
/// CTRF validator of <c>tests/helpers/ctrf-schema.ts</c>. They build the public <see cref="P.Report"/> a reporter reads, so each test states what it is about.
/// </summary>
internal static class CtrfKit
{
    public const string RunId = "0196a3b4-0000-7000-8000-000000000001";
    public const string Key = "e2e-inc.e2e";

    /// <summary>Upstream's <c>REPORT_AT</c>.</summary>
    public static readonly DateTimeOffset At = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Later = new(2026, 1, 1, 0, 0, 5, TimeSpan.Zero);

    private static readonly P.ReportSource Source = new()
    {
        File = "tests/auth.e2e.ts",
        Line = 3,
        Column = 1,
    };

    private static readonly Lazy<JsonSchemaCheck> Schema = new(() =>
        JsonSchemaCheck.FromText(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ReportCtrf", "ctrf-0.3.0.schema.json"))
        )
    );

    public static P.ReportError Error(
        P.ErrorCategory category = P.ErrorCategory.Test,
        string code = "ASSERTION_FAILED",
        string message = "expected \"Sign in\" to be visible",
        P.ErrorPhase? phase = null
    ) =>
        new()
        {
            Category = category,
            Code = code,
            Message = message,
            Phase = phase,
        };

    public static P.ReportStep Step(
        string id = "step-0",
        int index = 0,
        P.StepKind kind = P.StepKind.Locator,
        string api = "locator.tap",
        string label = "tap Sign in",
        P.StepStatus status = P.StepStatus.Passed,
        string? actor = null,
        int? parent = null,
        P.StepPhase? phase = null,
        P.ReportError? error = null,
        P.StepCacheRecord? cache = null,
        string? explanation = null,
        IReadOnlyList<string>? artifacts = null
    ) =>
        new()
        {
            Id = id,
            Index = index,
            Kind = kind,
            Api = api,
            Label = label,
            Source = Source,
            Status = status,
            StartedAt = At,
            DurationMs = 100,
            Actor = actor,
            Parent = parent,
            Phase = phase,
            Error = error,
            Cache = cache,
            Explanation = explanation,
            Artifacts = artifacts ?? [],
        };

    public static P.ReportAttempt Attempt(
        string id = "attempt-1",
        int index = 0,
        P.AttemptStatus status = P.AttemptStatus.Passed,
        DateTimeOffset? startedAt = null,
        long durationMs = 1234,
        P.ReportError? error = null,
        IReadOnlyList<P.ReportStep>? steps = null,
        IReadOnlyList<P.ArtifactRecord>? artifacts = null,
        P.ExpectedFailureRecord? expectedFailure = null,
        P.FailureEvidence? failure = null
    ) =>
        new()
        {
            Id = id,
            Index = index,
            Status = status,
            StartedAt = startedAt ?? At,
            DurationMs = durationMs,
            Error = error,
            Steps = steps ?? [],
            Artifacts = artifacts ?? [],
            ExpectedFailure = expectedFailure,
            Failure = failure,
        };

    public static P.ReportResult Result(
        string id = "result-1",
        string testId = "test-1",
        int declarationIndex = 0,
        string? serialGroupId = null,
        P.ResultKind kind = P.ResultKind.Test,
        IReadOnlyList<string>? titlePath = null,
        string file = "tests/auth.e2e.ts",
        P.ReportSource? source = null,
        string targetId = "web",
        string platform = "web",
        string agent = "default",
        int repeat = 0,
        IReadOnlyList<string>? tags = null,
        bool selected = true,
        P.ResultStatus status = P.ResultStatus.Passed,
        P.SkipInfo? skip = null,
        IReadOnlyList<P.ReportAttempt>? attempts = null
    ) =>
        new()
        {
            Id = id,
            TestId = testId,
            DeclarationIndex = declarationIndex,
            SerialGroupId = serialGroupId,
            Kind = kind,
            TitlePath = titlePath ?? ["auth", "signs in"],
            File = file,
            Source = source ?? Source,
            TargetId = targetId,
            Platform = platform,
            Agent = agent,
            Repeat = repeat,
            Tags = tags ?? [],
            Selected = selected,
            Status = status,
            Skip = skip,
            Attempts = attempts ?? [Attempt()],
        };

    /// <summary>A whole document; <paramref name="configure"/> replaces fields of <c>run</c>.</summary>
    public static P.Report Doc(Func<P.ReportRun, P.ReportRun>? configure = null)
    {
        var run = new P.ReportRun
        {
            Id = RunId,
            Status = ReportRunStatus.Passed,
            StartedAt = At,
            FinishedAt = At,
            Project = new P.ReportProject { Id = "project", ConfigDigest = new string('0', 64) },
            Environment = new P.ReportEnvironment
            {
                Os = "test",
                Arch = "x64",
                Runtime = "node",
            },
        };
        return new P.Report { Run = configure?.Invoke(run) ?? run };
    }

    public static P.Report Doc(params P.ReportResult[] results) => Doc(run => run with { Results = results });

    /// <summary>A report artifact; <paramref name="path"/> of <c>null</c> makes one with no local file, as a hosted or withheld video has.</summary>
    public static P.ArtifactRecord Artifact(
        string id,
        P.ArtifactKind kind = P.ArtifactKind.Screenshot,
        string mediaType = "image/png",
        string? path = "",
        string? url = null,
        string? @ref = null,
        P.ArtifactRedaction redaction = P.ArtifactRedaction.Complete,
        string? producerStepId = null
    ) =>
        new()
        {
            Id = id,
            Kind = kind,
            MediaType = mediaType,
            Path = path == "" ? $"checkout/{id}.png" : path,
            Url = url,
            Ref = @ref,
            Redaction = redaction,
            Producer = producerStepId is null
                ? new P.ArtifactProducer { Kind = P.ArtifactProducerKind.Attempt }
                : new P.ArtifactProducer { Kind = P.ArtifactProducerKind.Step, StepId = producerStepId },
        };

    /// <summary>Renders, validates against the CTRF 0.3.0 schema and its retry rules, and parses (upstream's <c>render</c>).</summary>
    public static JsonObject Render(P.Report document, P.CtrfReportOptions? options = null)
    {
        var text = P.CtrfReport.RenderCtrfReport(document, options);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        var parsed = JsonNode.Parse(text)!.AsObject();
        AssertValidCtrf(parsed);
        return parsed;
    }

    /// <summary>The rendered document's tests (upstream's <c>tests</c>).</summary>
    public static JsonArray TestsOf(P.Report document, P.CtrfReportOptions? options = null) =>
        Render(document, options)["results"]!["tests"]!.AsArray();

    /// <summary>
    /// Asserts the document is schema-valid CTRF 0.3.0 that keeps the retry rules: <c>retries</c> equals the number of earlier attempts, which are
    /// numbered from 1 (upstream's <c>assertValidCtrf</c>). Stricter than the spec, which allows <c>retries: 0</c>: e2e leaves both fields out when there are none.
    /// </summary>
    public static void AssertValidCtrf(JsonNode document)
    {
        Assert.True(
            Schema.Value.IsValid(document),
            "CTRF schema violation: " + string.Join("; ", Schema.Value.Errors(document))
        );
        foreach (var test in document["results"]!["tests"]!.AsArray())
        {
            var name = (string)test!["name"]!;
            var retries = (int?)test["retries"];
            var attempts = test["retryAttempts"]?.AsArray();
            Assert.NotEqual(0, retries);
            if (retries is null)
            {
                Assert.True(attempts is null, $"{name}: retryAttempts without retries");
                continue;
            }

            Assert.True(
                attempts is not null && attempts.Count == retries,
                $"{name}: retries {retries} but {attempts?.Count ?? 0} retryAttempts"
            );
            for (var index = 0; index < attempts!.Count; index++)
            {
                Assert.Equal(index + 1, (int)attempts[index]!["attempt"]!);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="actual"/> holds every member of the expected JSON, recursively and arrays element by element (Vitest's
    /// <c>toMatchObject</c>).
    /// </summary>
    public static void Matches(JsonNode? actual, string expected)
    {
        var want = JsonNode.Parse(expected);
        Assert.True(Holds(want, actual), $"expected {want?.ToJsonString()} but was {actual?.ToJsonString()}");
    }

    private static bool Holds(JsonNode? want, JsonNode? actual)
    {
        switch (want)
        {
            case JsonObject wanted:
                return actual is JsonObject have
                    && wanted.All(pair =>
                        have.TryGetPropertyValue(pair.Key, out var value) && Holds(pair.Value, value)
                    );
            case JsonArray wantedItems:
                return actual is JsonArray haveItems
                    && haveItems.Count == wantedItems.Count
                    && wantedItems.Select((item, index) => Holds(item, haveItems[index])).All(held => held);
            default:
                return JsonNode.DeepEquals(want, actual);
        }
    }
}
