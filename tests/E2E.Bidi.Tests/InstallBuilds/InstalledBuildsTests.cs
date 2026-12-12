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

    [Fact]
    public async Task Reports_a_missing_build_to_doctor_as_a_warning_and_an_installed_one_as_a_pass_without_downloading()
    {
        // Upstream's describe.runIf('build' in host).
        var host = Builds.BuildFor(BuildName.Chromium, BrowserInstall.HostPlatform, HostArch());
        if (host.Build is not { } hostChrome)
        {
            return;
        }

        var cache = Path.Combine(_root, "doctor");
        var env = new Dictionary<string, string?> { ["E2E_BIDI_BROWSERS_PATH"] = cache };
        Assert.Null(BrowserInstall.InstalledExecutable(BrowserName.Chromium, true, env));
        var warn = BrowserInstall.DescribeBrowser(BrowserName.Chromium, true, env);
        Assert.Equal("warn", warn.Status);
        Assert.Contains("the first run downloads it", warn.Message);
        var dir = Builds.InstallDir(cache, hostChrome);
        var executable = Path.Combine([dir, .. hostChrome.Executable.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "");
        File.WriteAllText(Path.Combine(dir, ".complete"), hostChrome.Sha256);
        Assert.Equal(executable, BrowserInstall.InstalledExecutable(BrowserName.Chromium, true, env));
        var pass = BrowserInstall.DescribeBrowser(BrowserName.Chromium, true, env);
        Assert.Equal("pass", pass.Status);
        Assert.Contains(executable, pass.Message);

        // A headless run takes the headless shell, which full Chrome's install does not provide.
        Assert.Null(BrowserInstall.InstalledExecutable(BrowserName.Chromium, false, env));
        var headless = BrowserInstall.DescribeBrowser(BrowserName.Chromium, false, env);
        Assert.Equal("warn", headless.Status);
        Assert.Contains("headless shell", headless.Message);
        List<string> log = [];
        Assert.Equal(
            executable,
            await BrowserInstall.EnsureBrowserAsync(BrowserName.Chromium, true, new InstallOptions(env, log.Add))
        );
        Assert.Empty(log);
    }

    private static string HostArch() =>
        System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
        {
            System.Runtime.InteropServices.Architecture.X64 => "x64",
            System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
            var other => other.ToString().ToLowerInvariant(),
        };
}
