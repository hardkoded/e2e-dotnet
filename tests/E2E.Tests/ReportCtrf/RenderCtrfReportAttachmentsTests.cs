// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>Upstream's <c>describe('attachments')</c> inside <c>describe('renderCtrfReport')</c> (<c>tests/unit/report-ctrf.test.ts</c>).</summary>
public sealed class RenderCtrfReportAttachmentsTests
{
    private static JsonArray? Attached(
        IReadOnlyList<P.ArtifactRecord> artifacts,
        P.CtrfReportOptions? options = null
    ) => TestsOf(Doc(Result(attempts: [Attempt(artifacts: artifacts)])), options)[0]!["attachments"]?.AsArray();

    [Fact]
    public void Links_a_hosted_video_by_its_URL_a_store_reference_by_its_URL_and_a_local_file_below_the_artifacts_directory()
    {
        var video = Artifact(
            "video-1",
            P.ArtifactKind.Video,
            "video/webm",
            path: null,
            url: "https://videos.example/v/1",
            redaction: P.ArtifactRedaction.Incomplete
        );
        var stored = Artifact("shot-2", @ref: "https://store.example/shot-2");
        var local = Artifact("shot-3", @ref: "bucket-key-not-a-url");

        var attached = Attached([video, stored, local], new P.CtrfReportOptions { ArtifactsDir = ".e2e/results" });

        var expected = JsonNode.Parse(
            $$"""
            [
              { "name": "video-video-1", "contentType": "video/webm", "path": "https://videos.example/v/1", "extra": { "{{Key}}": { "kind": "video", "redaction": "incomplete" } } },
              { "name": "screenshot-shot-2", "contentType": "image/png", "path": "https://store.example/shot-2", "extra": { "{{Key}}": { "kind": "screenshot", "redaction": "complete" } } },
              { "name": "screenshot-shot-3", "contentType": "image/png", "path": ".e2e/results/checkout/shot-3.png", "extra": { "{{Key}}": { "kind": "screenshot", "redaction": "complete" } } }
            ]
            """
        );
        Assert.True(JsonNode.DeepEquals(expected, attached), attached?.ToJsonString());
    }

    [Fact]
    public void Prefers_a_hosted_URL_to_a_store_reference()
    {
        var both = Artifact(
            "video-3",
            P.ArtifactKind.Video,
            "video/webm",
            path: null,
            url: "https://videos.example/v/3",
            @ref: "https://store.example/v/3"
        );

        Assert.Equal(["https://videos.example/v/3"], Attached([both])!.Select(file => (string?)file!["path"]));
    }

    [Fact]
    public void Keeps_the_attachments_of_an_earlier_attempt_on_its_retryAttempts_entry()
    {
        var shot = Artifact("shot-9", url: "https://store.example/shot-9");

        var tests = TestsOf(
            Doc(
                Result(
                    status: P.ResultStatus.Flaky,
                    attempts:
                    [
                        Attempt(status: P.AttemptStatus.Failed, error: Error(), artifacts: [shot]),
                        Attempt(id: "attempt-2", index: 1),
                    ]
                )
            )
        );

        var test = Assert.Single(tests)!.AsObject();
        Matches(
            test["retryAttempts"],
            """[{ "attachments": [{ "name": "screenshot-shot-9", "path": "https://store.example/shot-9" }] }]"""
        );
        Assert.False(test.ContainsKey("attachments"));
    }

    [Fact]
    public void Leaves_out_a_local_link_the_run_redaction_would_change_and_redacts_every_text_the_file_copies_from_the_report()
    {
        const string S = "Zr8Kq2";
        static string Redact(string text) => text.Replace(S, "<secret:probe>", StringComparison.Ordinal);
        var step = Step(
            api: $"api.{S}",
            label: $"label {S}",
            actor: $"actor-{S}",
            explanation: $"why {S}",
            status: P.StepStatus.Failed,
            error: Error(code: $"CODE_{S}", message: $"step {S}")
        );
        var failed = Result(
            id: $"result-{S}",
            file: $"tests/{S}.e2e.ts",
            source: new P.ReportSource
            {
                File = $"tests/{S}-cases.ts",
                Line = 3,
                Column = 1,
            },
            titlePath: [$"describe {S}", $"as {S}"],
            tags: [S],
            targetId: $"web-{S}",
            platform: $"plat-{S}",
            agent: $"agent-{S}",
            status: P.ResultStatus.Flaky,
            attempts:
            [
                Attempt(
                    id: $"attempt-{S}",
                    status: P.AttemptStatus.Failed,
                    steps: [step],
                    error: Error(code: $"CODE_{S}", message: $"saw {S}"),
                    artifacts:
                    [
                        Artifact($"shot-{S}", url: "https://store.example/plain", mediaType: $"image/{S}"),
                        Artifact("hosted", url: $"https://store.example/{S}"),
                        Artifact("shot-local"),
                    ]
                ),
                Attempt(
                    id: $"attempt-2-{S}",
                    index: 1,
                    expectedFailure: new P.ExpectedFailureRecord
                    {
                        Reason = $"known {S}",
                        Error = Error(code: $"CODE_{S}", message: $"still {S}"),
                    },
                    artifacts:
                    [
                        Artifact($"final-{S}", url: "https://store.example/final", mediaType: $"video/{S}"),
                        Artifact("final-hosted", url: $"https://store.example/final-{S}"),
                    ]
                ),
            ]
        );
        var skipped = Result(
            id: "result-2",
            status: P.ResultStatus.Skipped,
            skip: new P.SkipInfo
            {
                Cause = P.SkipCause.Filtered,
                Reason = $"reason {S}",
                Filter = $"filter-{S}",
            },
            selected: false,
            attempts: []
        );
        var broken = Result(
            id: "result-4",
            titlePath: ["broken"],
            status: P.ResultStatus.Failed,
            attempts:
            [
                Attempt(
                    status: P.AttemptStatus.Failed,
                    steps: [step],
                    error: Error(code: $"CODE_{S}", message: $"failed {S}")
                ),
            ]
        );
        var stopped = Result(
            id: "result-3",
            status: P.ResultStatus.Interrupted,
            attempts:
            [
                Attempt(
                    status: P.AttemptStatus.Interrupted,
                    error: Error(P.ErrorCategory.Interrupted, "INTERRUPTED", $"stopped {S}")
                ),
            ]
        );

        var document = Render(
            Doc(run =>
                run with
                {
                    Runner = new P.ReportRunner { Name = "e2e", Version = $"1.0.0-{S}" },
                    Git = new P.GitInfo(new string('a', 40) + S, $"branch-{S}"),
                    Environment = new P.ReportEnvironment
                    {
                        Os = $"os-{S} release-{S}",
                        Arch = "x64",
                        Runtime = "node",
                    },
                    Errors = [Error(code: $"RUN_{S}", message: $"run {S}", phase: P.ErrorPhase.AfterAll)],
                    Results = [failed, skipped, stopped, broken],
                }
            ),
            new P.CtrfReportOptions { ArtifactsDir = $"out-{S}/results", Redact = Redact }
        );

        var text = document.ToJsonString(
            new System.Text.Json.JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }
        );
        Assert.DoesNotContain(S, text, StringComparison.Ordinal);

        // One marker per planted text that reaches the file: a field that skipped the redaction changes the count.
        Assert.Equal(46, text.Split("<secret:probe>").Length - 1);
        var brokenTest = document["results"]!["tests"]!
            .AsArray()
            .Single(test => (string?)test!["testId"] == "result-4")!;
        Matches(
            brokenTest,
            $$"""
            {
              "message": "failed <secret:probe>",
              "trace": "CODE_<secret:probe> on actor-<secret:probe>: failed <secret:probe>",
              "steps": [{ "name": "api.<secret:probe> label <secret:probe>", "extra": { "{{Key}}": { "actor": "actor-<secret:probe>", "code": "CODE_<secret:probe>", "explanation": "why <secret:probe>" } } }]
            }
            """
        );

        // The test object's own attempt: its id, the attachment name and media type are redacted, and a link holding the value is left out.
        var first = document["results"]!["tests"]![0]!;
        Matches(first, """{ "attemptId": "attempt-2-<secret:probe>" }""");
        Matches(
            first["attachments"],
            """[{ "name": "screenshot-final-<secret:probe>", "contentType": "video/<secret:probe>", "path": "https://store.example/final" }]"""
        );
        Assert.Equal(new string('a', 40) + "<secret:probe>", (string?)document["results"]!["environment"]!["commit"]);

        // A link that holds the value is left out, hosted or local; a name that holds it is redacted.
        Matches(
            first["retryAttempts"]![0]!["attachments"],
            """[{ "name": "screenshot-shot-<secret:probe>", "path": "https://store.example/plain" }]"""
        );
    }

    [Fact]
    public void Checks_the_redaction_again_after_terminal_controls_are_taken_out_which_can_join_a_value_back_together()
    {
        var tests = TestsOf(
            Doc(Result(titlePath: ["auth", "as Zr8\u001b[31mKq2"])),
            new P.CtrfReportOptions
            {
                Redact = text => text.Replace("Zr8Kq2", "<secret:probe>", StringComparison.Ordinal),
            }
        );

        Assert.Equal("tests/auth.e2e.ts > auth > as <secret:probe> [web]", (string?)Assert.Single(tests)!["name"]);
    }

    [Fact]
    public void Leaves_out_a_download_a_withheld_artifact_and_a_local_file_when_no_artifacts_directory_is_known()
    {
        var download = Artifact(
            "dl-1",
            P.ArtifactKind.Download,
            "text/plain",
            redaction: P.ArtifactRedaction.Incomplete
        );
        var withheld = Artifact(
            "video-2",
            P.ArtifactKind.Video,
            "video/webm",
            path: null,
            redaction: P.ArtifactRedaction.Incomplete
        );

        Assert.Null(Attached([download, withheld], new P.CtrfReportOptions { ArtifactsDir = ".e2e/results" }));
        Assert.Null(Attached([Artifact("shot-1")]));
    }
}
