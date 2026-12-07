// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ReportRunRedaction;

/// <summary>.NET-only (upstream redacts in its runner before it builds the report; the port builds it in <c>BuildReport</c>): the run's git and CI text keep a configured secret out of the document.</summary>
public sealed class RunGitAndCiRedactionTests
{
    [Fact]
    public void Redacts_a_configured_secret_quoted_in_the_branch_the_job_name_and_the_url()
    {
        const string secret = "s3cr3t-value-9f3a";
        var document = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = Guid.CreateVersion7().ToString(),
                ProjectRoot = "/p",
                StartedAt = DateTimeOffset.UtcNow,
                Status = E2E.ReportRunStatus.Passed,
                ExitCode = 0,
                Results = [],
                Config = new ResolvedConfig
                {
                    ProjectRoot = "/p",
                    Targets = [],
                    ConfigDigest = new string('a', 64),
                    AllSecrets = [("TOKEN", secret)],
                },
                Git = new E2E.Reports.GitInfo(new string('a', 40), "fix/" + secret),
                Ci = new E2E.Reports.CiInfo
                {
                    Provider = "gitlab",
                    RunId = "9",
                    Job = "e2e " + secret,
                    Url = "https://ci/9?t=" + secret,
                },
            }
        );

        var written = ReportWire.Document(document, "results").ToJsonString();
        Assert.DoesNotContain(secret, written, StringComparison.Ordinal);
        Assert.Equal("9", document.Run.Ci?.RunId);
    }

    [Fact]
    public void Redacts_the_same_text_for_a_report_built_without_a_resolved_config()
    {
        const string secret = "s3cr3t-value-9f3a";
        var document = BuildReport.Build(
            new BuildReportOptions
            {
                RunId = Guid.CreateVersion7().ToString(),
                ProjectRoot = "/p",
                StartedAt = DateTimeOffset.UtcNow,
                Status = E2E.ReportRunStatus.Passed,
                ExitCode = 0,
                Results = [],
                Redact = text => text.Replace(secret, "[redacted]", StringComparison.Ordinal),
                Git = new E2E.Reports.GitInfo(new string('a', 40), "fix/" + secret),
                Ci = new E2E.Reports.CiInfo
                {
                    Provider = "gitlab",
                    RunId = "9",
                    Job = "e2e " + secret,
                },
            }
        );

        var written = ReportWire.Document(document, "results").ToJsonString();
        Assert.DoesNotContain(secret, written, StringComparison.Ordinal);
    }
}
