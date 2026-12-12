// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.InstallBuilds;

/// <summary>Ported from <c>describe('installed builds')</c> in upstream's <c>packages/bidi/tests/unit/install-builds.test.ts</c>.</summary>
[Collection(Support.InstallCollection.Name)]
public sealed class InstalledBuildsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-builds-").FullName;
    private readonly BuildRecord _build = PinnedBuildsTests.Found(BuildName.Chromium, "linux", "x64");

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>Writes the build's executable under <paramref name="cache"/>, and the marker when given.</summary>
    private string Plant(string cache, string? marker = null)
    {
        var dir = Builds.InstallDir(cache, _build);
        var executable = Path.Combine([dir, .. _build.Executable.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "");
        if (marker is not null)
        {
            File.WriteAllText(Path.Combine(dir, ".complete"), marker);
        }

        return executable;
    }

    [Fact]
    public void Counts_a_build_as_installed_only_once_its_marker_names_the_pinned_hash()
    {
        var cache = Path.Combine(_root, "marker");
        var executable = Plant(cache);
        Assert.Null(Builds.InstalledExecutableIn(cache, _build));
        File.WriteAllText(Path.Combine(Builds.InstallDir(cache, _build), ".complete"), new string('0', 64));
        Assert.Null(Builds.InstalledExecutableIn(cache, _build));
        File.WriteAllText(Path.Combine(Builds.InstallDir(cache, _build), ".complete"), $"{_build.Sha256}\n");
        Assert.Equal(executable, Builds.InstalledExecutableIn(cache, _build));
        File.Delete(executable);
        Assert.Null(Builds.InstalledExecutableIn(cache, _build));
    }
}
