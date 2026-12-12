// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using E2E.Bidi.Install;
using E2E.Bidi.Tests.Support;
using static E2E.Bidi.Tests.Support.InstallFixtures;

namespace E2E.Bidi.Tests.InstallDownload;

/// <summary>Ported from <c>describe('downloadAndExtract')</c> in upstream's <c>packages/bidi/tests/unit/install-download.test.ts</c>.</summary>
[Collection(InstallCollection.Name)]
public sealed class DownloadAndExtractTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-download-").FullName;
    private readonly LocalServer _server = new();

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_root, true);
    }

    /// <summary>A fresh cache root for one test. Upstream's <c>cache</c>.</summary>
    private string Cache(string name)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task<string> RunAsync(string command, params string[] args)
    {
        var start = new ProcessStartInfo(command) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    [Fact]
    public async Task Downloads_a_zip_checks_it_unpacks_it_into_place_and_writes_the_marker_last()
    {
        var dir = Cache("zip");
        var build = Record(
            _server,
            "browser.zip",
            Zip([new("browser/bin/browser", "#!/bin/sh\necho 1.0.0\n"u8.ToArray(), 0x1ED)])
        );
        var executable = await Builds.DownloadAndExtractAsync(build, dir, _ => { });
        Assert.Equal(Path.Combine(Builds.InstallDir(dir, build), "browser", "bin", "browser"), executable);
        Assert.Contains("echo 1.0.0", File.ReadAllText(executable));
        if (!OperatingSystem.IsWindows())
        {
            Assert.NotEqual(
                UnixFileMode.None,
                File.GetUnixFileMode(executable)
                    & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)
            );
        }

        Assert.Equal(executable, Builds.InstalledExecutableIn(dir, build));
        Assert.Empty(Leftovers(dir));
    }

    [Fact]
    public async Task Unpacks_a_tar_xz()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = Cache("tar");
        var source = Cache("tar-source");
        Directory.CreateDirectory(Path.Combine(source, "firefox"));
        var binary = Path.Combine(source, "firefox", "firefox");
        File.WriteAllText(binary, "binary");
        File.SetUnixFileMode(binary, (UnixFileMode)0b111_101_101);
        var tarball = Path.Combine(source, "firefox.tar.xz");
        await RunAsync("tar", "-cJf", tarball, "-C", source, "firefox");
        var build = Record(_server, "firefox.tar.xz", File.ReadAllBytes(tarball), b =>
            b with
            {
                Browser = BuildName.Firefox,
                Archive = ArchiveKind.TarXz,
                Executable = "firefox/firefox",
            }
        );
        var executable = await Builds.DownloadAndExtractAsync(build, dir, _ => { });
        Assert.Equal(Path.Combine(Builds.InstallDir(dir, build), "firefox", "firefox"), executable);
        Assert.Equal(executable, Builds.InstalledExecutableIn(dir, build));
    }

    [Fact]
    public async Task Copies_the_app_bundle_out_of_a_disk_image_and_detaches_it()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var dir = Cache("dmg");
        var source = Cache("dmg-source");
        var app = Path.Combine(source, "image", "Firefox.app", "Contents", "MacOS");
        Directory.CreateDirectory(app);
        var binary = Path.Combine(app, "firefox");
        File.WriteAllText(binary, "binary");
        File.SetUnixFileMode(binary, (UnixFileMode)0b111_101_101);
        var image = Path.Combine(source, "Firefox.dmg");
        await RunAsync(
            "hdiutil",
            "create",
            "-quiet",
            "-fs",
            "HFS+",
            "-volname",
            "Firefox",
            "-srcfolder",
            Path.Combine(source, "image"),
            "-format",
            "UDZO",
            image
        );
        var build = Record(_server, "Firefox.dmg", File.ReadAllBytes(image), b =>
            b with
            {
                Browser = BuildName.Firefox,
                Archive = ArchiveKind.Dmg,
                Executable = "Firefox.app/Contents/MacOS/firefox",
                Bundle = "Firefox.app",
            }
        );
        var executable = await Builds.DownloadAndExtractAsync(build, dir, _ => { });
        Assert.Equal("binary", File.ReadAllText(executable));
        Assert.Empty(Leftovers(dir));
        Assert.DoesNotContain(dir, await RunAsync("hdiutil", "info"));
    }

    [Fact]
    public async Task Detaches_a_disk_image_a_killed_install_left_attached()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var dir = Cache("dmg-left");
        var source = Cache("dmg-left-source");
        Directory.CreateDirectory(Path.Combine(source, "image"));
        File.WriteAllText(Path.Combine(source, "image", "file"), "x");
        var image = Path.Combine(source, "left.dmg");
        await RunAsync(
            "hdiutil",
            "create",
            "-quiet",
            "-fs",
            "HFS+",
            "-volname",
            "Left",
            "-srcfolder",
            Path.Combine(source, "image"),
            "-format",
            "UDZO",
            image
        );
        var build = Record(_server, "after-kill.zip", Zip([new("browser/bin/browser", "fresh"u8.ToArray(), 0x1ED)]));
        var mountPoint = Path.Combine(dir, $".mount-chromium-{build.Version}-dead");
        Directory.CreateDirectory(mountPoint);
        await RunAsync("hdiutil", "attach", "-nobrowse", "-readonly", "-noautoopen", "-mountpoint", mountPoint, image);
        try
        {
            await Builds.DownloadAndExtractAsync(build, dir, _ => { });
            Assert.Empty(Leftovers(dir));
            Assert.DoesNotContain(mountPoint, await RunAsync("hdiutil", "info"));
        }
        finally
        {
            try
            {
                await RunAsync("hdiutil", "detach", mountPoint, "-force");
            }
            catch (Exception)
            {
                // Detached already.
                Assert.True(true);
            }
        }
    }

    [Fact]
    public async Task Rejects_an_archive_whose_SHA_256_is_not_the_pinned_one_naming_both_hashes_and_the_URL_and_installs_nothing()
    {
        var dir = Cache("mismatch");
        var body = Zip([new("browser/bin/browser", "tampered"u8.ToArray(), 0x1ED)]);
        var pinned = new string('a', 64);
        var build = Record(_server, "tampered.zip", body, b => b with { Sha256 = pinned });
        var actual = Convert.ToHexStringLower(SHA256.HashData(body));
        var error = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Builds.DownloadAndExtractAsync(build, dir, _ => { })
        );
        Assert.Equal("BROWSER_INSTALL_FAILED", error.Code);
        Assert.Matches(
            new Regex(
                $"{Regex.Escape(build.Url)}.*{actual}.*expected {pinned}",
                RegexOptions.None,
                TimeSpan.FromSeconds(2)
            ),
            error.Message
        );
        Assert.False(Directory.Exists(Builds.InstallDir(dir, build)));
        Assert.Empty(Leftovers(dir));
    }

    [Fact]
    public async Task Rejects_an_HTTP_error_with_its_status()
    {
        var dir = Cache("missing");
        var build = Record(_server, "present.zip", "x"u8.ToArray()) with { Url = $"{_server.Origin}/absent.zip" };
        var error = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Builds.DownloadAndExtractAsync(build, dir, _ => { })
        );
        Assert.Matches(@"absent\.zip failed: HTTP 404", error.Message);
        Assert.Empty(Leftovers(dir));
    }

    [Fact]
    public async Task Rejects_an_archive_without_the_executable()
    {
        var dir = Cache("wrong-layout");
        var build = Record(_server, "other.zip", Zip([new("other/file", "x"u8.ToArray(), 0x1A4)]));
        var error = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Builds.DownloadAndExtractAsync(build, dir, _ => { })
        );
        Assert.Matches(@"has no browser/bin/browser", error.Message);
        Assert.False(Directory.Exists(Builds.InstallDir(dir, build)));
        Assert.Empty(Leftovers(dir));
    }

    [Fact]
    public async Task Stops_a_download_its_signal_aborts_with_CANCELLED_and_cleans_up()
    {
        var dir = Cache("abort");
        _server.Set("hang.zip", null);
        var build = Record(_server, "placeholder.zip", "x"u8.ToArray()) with { Url = $"{_server.Origin}/hang.zip" };
        using var controller = new CancellationTokenSource();
        var failure = Builds.DownloadAndExtractAsync(build, dir, _ => controller.CancelAfter(100), controller.Token);
        var error = await Assert.ThrowsAsync<InfrastructureException>(() => failure);
        Assert.Equal("CANCELLED", error.Code);
        Assert.Empty(Leftovers(dir));
    }

    [Fact]
    public async Task Replaces_an_install_directory_left_without_its_marker()
    {
        var dir = Cache("half");
        var build = Record(_server, "fresh.zip", Zip([new("browser/bin/browser", "fresh"u8.ToArray(), 0x1ED)]));
        Directory.CreateDirectory(Path.Combine(Builds.InstallDir(dir, build), "browser", "bin"));
        File.WriteAllText(Path.Combine(Builds.InstallDir(dir, build), "stale"), "");
        File.WriteAllText(Path.Combine(dir, $".download-chromium-{build.Version}-dead.zip"), "");
        Assert.Null(Builds.InstalledExecutableIn(dir, build));
        var executable = await Builds.DownloadAndExtractAsync(build, dir, _ => { });
        Assert.Equal("fresh", File.ReadAllText(executable));
        Assert.False(File.Exists(Path.Combine(Builds.InstallDir(dir, build), "stale")));
        Assert.Empty(Leftovers(dir));
    }
}
