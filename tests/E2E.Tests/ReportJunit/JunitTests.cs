// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using static E2E.Tests.ReportCtrf.CtrfKit;
using static E2E.Tests.ReportJunit.JunitKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportJunit;

/// <summary>Upstream's <c>describe('junit')</c> (<c>tests/unit/report-junit.test.ts</c>): the built-in reporter's file and its attachment paths.</summary>
[Collection(E2E.Tests.Store.ProcessEnvironment.Name)]
public sealed partial class JunitTests : IDisposable
{
    private const string Shot = "checkout/001-failure.png";

    private readonly List<string> _tmpDirs = [];
    private readonly string? _projectDir = Environment.GetEnvironmentVariable("CI_PROJECT_DIR");

    public JunitTests() => Environment.SetEnvironmentVariable("CI_PROJECT_DIR", null);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CI_PROJECT_DIR", _projectDir);
        foreach (var dir in _tmpDirs)
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [GeneratedRegex(@"\[\[ATTACHMENT\|([^\]]*)\]\]", RegexOptions.None, 1000)]
    private static partial Regex Attachment();

    /// <summary>A fresh directory removed after each test, with its links resolved.</summary>
    private string MakeTmpDir()
    {
        var dir = Directory.CreateTempSubdirectory("junit-");
        _tmpDirs.Add(dir.FullName);
        return (dir.ResolveLinkTarget(returnFinalTarget: true) ?? dir).FullName;
    }

    /// <summary>Runs the reporter on a failed run and returns the attachment line it wrote, if any.</summary>
    private static async Task<string?> AttachmentFor(string projectRoot, string artifactsRoot)
    {
        var run = new P.FinishedRun(
            FailedWithShot(),
            ReportRunStatus.Failed,
            1,
            projectRoot,
            Path.Combine(artifactsRoot, "report.json"),
            artifactsRoot
        )
        {
            OutputDir = artifactsRoot,
        };

        var files = await new P.JunitReporter().ReportFilesAsync(run, CancellationToken.None);

        var file = Assert.Single(files);
        Assert.Equal(Path.Combine(artifactsRoot, "junit.xml"), file.Path);
        Assert.Equal("JUnit", file.Label);
        AssertWellFormed(file.Content);
        var match = Attachment().Match(file.Content);
        return match.Success ? match.Groups[1].Value : null;
    }

    [Theory]
    [InlineData("unset", ".e2e/results/" + Shot)]
    [InlineData("blank", ".e2e/results/" + Shot)]
    [InlineData("a parent of the project", "apps/testbed/.e2e/results/" + Shot)]
    [InlineData("the artifacts root itself", Shot)]
    public async Task Resolves_the_attachment_when_CI_PROJECT_DIR_is(string name, string expected)
    {
        var project = Path.Combine(MakeTmpDir(), "apps", "testbed");
        Environment.SetEnvironmentVariable(
            "CI_PROJECT_DIR",
            name switch
            {
                "blank" => "  ",
                "a parent of the project" => Path.GetDirectoryName(Path.GetDirectoryName(project)),
                "the artifacts root itself" => Path.Combine(project, ".e2e", "results"),
                _ => null,
            }
        );

        Assert.Equal(expected, await AttachmentFor(project, Path.Combine(project, ".e2e", "results")));
    }

    [Theory]
    [InlineData("the repository root", "apps/testbed/.e2e/results/" + Shot)]
    [InlineData("the artifacts root", Shot)]
    public async Task Resolves_through_a_CI_PROJECT_DIR_symlinked_to(string name, string expected)
    {
        var root = MakeTmpDir();
        var project = Path.Combine(root, "apps", "testbed");
        var artifacts = Path.Combine(project, ".e2e", "results");
        Directory.CreateDirectory(artifacts);
        var symlink = Path.Combine(MakeTmpDir(), "ci");
        Directory.CreateSymbolicLink(symlink, name == "the repository root" ? root : artifacts);
        Environment.SetEnvironmentVariable("CI_PROJECT_DIR", symlink);

        Assert.Equal(expected, await AttachmentFor(project, artifacts));
    }

    [Fact]
    public async Task Resolves_an_artifacts_root_that_is_a_symlink_to_CI_PROJECT_DIR()
    {
        var ci = MakeTmpDir();
        var artifacts = Path.Combine(MakeTmpDir(), "results");
        Directory.CreateSymbolicLink(artifacts, ci);
        Environment.SetEnvironmentVariable("CI_PROJECT_DIR", ci);

        Assert.Equal(Shot, await AttachmentFor(MakeTmpDir(), artifacts));
    }

    [Fact]
    public async Task Writes_the_artifacts_root_equal_to_the_project_root_as_a_bare_path()
    {
        var project = MakeTmpDir();

        Assert.Equal(Shot, await AttachmentFor(project, project));
    }

    [Theory]
    [InlineData("CI_PROJECT_DIR", true)]
    [InlineData("the project root", false)]
    public async Task Writes_no_attachment_when_the_artifacts_are_outside(string name, bool ci)
    {
        Assert.NotEmpty(name);
        var project = MakeTmpDir();
        Environment.SetEnvironmentVariable("CI_PROJECT_DIR", ci ? MakeTmpDir() : null);

        Assert.Null(await AttachmentFor(project, Path.Combine(MakeTmpDir(), "results")));
    }
}
