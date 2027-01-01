// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// Where <c>ScreenshotContext.FileOf</c> puts a screenshot for a test file inside, above, or with a backslash in its name. No upstream <c>it</c>:
/// upstream's test files are always project-relative, and the port learns the file from <c>[CallerFilePath]</c>.
/// </summary>
public sealed class ScreenshotContextTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-context-root", "tests");

    private static ScreenshotContext Context(string? template = null) =>
        new()
        {
            ProjectRoot = Root,
            TargetName = "web",
            Title = "t",
            TitlePath = ["t"],
            TitleShared = false,
            ResultsDirectory = Path.Combine(Root, "results"),
            PathTemplate = template ?? SnapshotPath.DefaultSnapshotPathTemplate,
            Observe = (_, _, _) => throw new InvalidOperationException("nothing is captured"),
        };

    [Fact]
    public void Keeps_a_test_file_above_the_project_root_beside_it_under_the_default_template()
    {
        var caller = Path.Combine(Path.GetDirectoryName(Root)!, "shared", "Helper.cs");

        Assert.Equal(
            caller
                + "-snapshots"
                + Path.DirectorySeparatorChar
                + "home-web-"
                + ScreenshotContext.OperatingSystemName()
                + ".png",
            Context().FileOf("home", caller)
        );
    }

    [Fact]
    public void Refuses_a_configured_template_for_a_test_file_above_the_project_root()
    {
        var caller = Path.Combine(Path.GetDirectoryName(Root)!, "shared", "Helper.cs");

        var error = Assert.Throws<TestException>(() => Context("{testFileDir}/{arg}{ext}").FileOf("home", caller));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
    }

    [Fact]
    public void Refuses_a_path_a_token_value_takes_out_of_the_project()
    {
        var context = new ScreenshotContext
        {
            ProjectRoot = Root,
            TargetName = "..",
            Title = "t",
            TitlePath = ["t"],
            TitleShared = false,
            ResultsDirectory = Path.Combine(Root, "results"),
            PathTemplate = "{target}/{arg}{ext}",
            Observe = (_, _, _) => throw new InvalidOperationException("nothing is captured"),
        };

        var error = Assert.Throws<TestException>(() => context.FileOf("home", Path.Combine(Root, "A.cs")));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
    }

    [Fact]
    public void Refuses_a_backslash_path_a_target_takes_out_of_the_project_on_Windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var context = new ScreenshotContext
        {
            ProjectRoot = Root,
            TargetName = "..\\outside",
            Title = "t",
            TitlePath = ["t"],
            TitleShared = false,
            ResultsDirectory = Path.Combine(Root, "results"),
            PathTemplate = "{target}/{arg}{ext}",
            Observe = (_, _, _) => throw new InvalidOperationException("nothing is captured"),
        };

        var error = Assert.Throws<TestException>(() => context.FileOf("home", Path.Combine(Root, "A.cs")));
        Assert.Equal("INVALID_ARGUMENT", error.Code);
    }

    [Fact]
    public void Keeps_a_backslash_in_a_file_name_inside_its_segment()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var file = Context().FileOf("home", Path.Combine(Root, "..\\Case.cs"));

        Assert.Equal(
            Path.Combine(Root, "..\\Case.cs-snapshots", "home-web-" + ScreenshotContext.OperatingSystemName() + ".png"),
            file
        );
    }
}
