// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>Upstream's <c>describe('ctrf')</c> (<c>tests/unit/report-ctrf.test.ts</c>): the built-in reporter's files.</summary>
[Collection(E2E.Tests.Store.ProcessEnvironment.Name)]
public sealed class CtrfTests : IDisposable
{
    private readonly List<string> _tmpDirs = [];
    private readonly string? _projectDir = Environment.GetEnvironmentVariable("CI_PROJECT_DIR");

    public CtrfTests() => Environment.SetEnvironmentVariable("CI_PROJECT_DIR", null);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CI_PROJECT_DIR", _projectDir);
        foreach (var dir in _tmpDirs)
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private P.FinishedRun FinishedRun(string reportPath, P.Report? report = null, Func<string, string>? redact = null)
    {
        var root = Path.GetFullPath(Directory.CreateTempSubdirectory("ctrf-").FullName);
        _tmpDirs.Add(root);
        var outputDir = Path.Combine(root, ".e2e");
        var shot = Artifact("shot-1", path: "checkout/shot-1.png");
        return new P.FinishedRun(
            report ?? Doc(Result(attempts: [Attempt(artifacts: [shot])])),
            ReportRunStatus.Passed,
            0,
            root,
            reportPath,
            Path.Combine(outputDir, "results")
        )
        {
            OutputDir = outputDir,
            Redact = redact ?? (text => text),
        };
    }

    [Fact]
    public async Task Writes_ctrf_json_beside_report_json_with_artifact_paths_from_the_project_root()
    {
        var run = FinishedRun("report.json");

        var files = await new P.CtrfReporter().ReportFilesAsync(run, CancellationToken.None);

        var file = Assert.Single(files);
        Assert.Equal(Path.Combine(run.OutputDir, "ctrf.json"), file.Path);
        Assert.Equal("CTRF", file.Label);
        var document = JsonNode.Parse(file.Content)!;
        AssertValidCtrf(document);
        Assert.Equal(
            ".e2e/results/checkout/shot-1.png",
            (string?)document["results"]!["tests"]![0]!["attachments"]![0]!["path"]
        );
    }

    [Fact]
    public async Task Passes_the_run_redaction_to_the_file_it_writes()
    {
        var run = FinishedRun("report.json", Doc(Result(titlePath: ["auth", "as Zr8Kq2"])), text =>
            text.Replace("Zr8Kq2", "<secret:probe>", StringComparison.Ordinal)
        );

        var file = Assert.Single(await new P.CtrfReporter().ReportFilesAsync(run, CancellationToken.None));

        Assert.DoesNotContain("Zr8Kq2", file.Content, StringComparison.Ordinal);
        Assert.Contains("auth > as <secret:probe> [web]", file.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_to_outputFile_when_given_one_and_nothing_when_the_report_itself_was_not_written()
    {
        var run = FinishedRun("report.json");

        var written = await new P.CtrfReporter(
            new P.CtrfReporterOptions { OutputFile = "reports/ctrf.json" }
        ).ReportFilesAsync(run, CancellationToken.None);

        Assert.Equal("reports/ctrf.json", Assert.Single(written).Path);
        Assert.Empty(await new P.CtrfReporter().ReportFilesAsync(FinishedRun(""), CancellationToken.None));
    }
}
