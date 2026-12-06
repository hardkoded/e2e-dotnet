// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ScreenshotArtifact;

/// <summary>Upstream's <c>describe('writeScreenshot')</c> (<c>screenshot-artifact.test.ts</c>): a screenshot artifact keeps its own file, whatever label it was given.</summary>
public sealed class WriteScreenshotTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-screenshot-artifact-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Numbers_a_repeated_label_and_one_that_cuts_alike_instead_of_overwriting_the_first_image()
    {
        string[] names =
        [
            await ArtifactPaths.WriteScreenshotAsync(_dir, "Defect 1", [1]),
            await ArtifactPaths.WriteScreenshotAsync(_dir, "Defect-1", [2]),
            await ArtifactPaths.WriteScreenshotAsync(_dir, "Defect 1", [3]),
        ];
        Assert.Equal(["Defect-1.png", "Defect-1-2.png", "Defect-1-3.png"], names);
        Assert.Equal<byte[]>([1, 2, 3], [.. names.Select(name => File.ReadAllBytes(Path.Combine(_dir, name))[0])]);
    }

    [Fact]
    public async Task Gives_writes_of_one_label_that_overlap_their_own_files()
    {
        var names = await Task.WhenAll(
            Enumerable
                .Range(1, 4)
                .Select(value => Task.Run(() => ArtifactPaths.WriteScreenshotAsync(_dir, "shot", [(byte)value])))
        );
        Assert.Equal(4, names.Distinct().Count());
        Assert.Equal<byte>(
            [1, 2, 3, 4],
            [.. names.Select(name => File.ReadAllBytes(Path.Combine(_dir, name))[0]).Order()]
        );
    }

    [Fact]
    public async Task Cuts_a_long_label_to_a_file_name_the_file_system_takes()
    {
        Assert.Equal(
            new string('x', 100) + ".png",
            await ArtifactPaths.WriteScreenshotAsync(_dir, new string('x', 300), [1])
        );
    }

    // .NET-only: a label that names a Windows device keeps a file stem.
    [Theory]
    [InlineData("CON", "CON-.png")]
    [InlineData("lpt1", "lpt1-.png")]
    [InlineData("console", "console.png")]
    public async Task Keeps_a_Windows_device_name_from_being_the_whole_file_stem(string label, string expected)
    {
        Assert.Equal(expected, await ArtifactPaths.WriteScreenshotAsync(_dir, label, [1]));
    }
}
