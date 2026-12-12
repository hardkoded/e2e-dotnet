// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.InstallBuilds;

/// <summary>Ported from <c>describe('pinned builds')</c> in upstream's <c>packages/bidi/tests/unit/install-builds.test.ts</c>.</summary>
public sealed class PinnedBuildsTests
{
    /// <summary>The build <c>buildFor</c> finds, failing the test when there is none. Upstream's <c>found</c>.</summary>
    internal static BuildRecord Found(BuildName browser, string platform, string arch) =>
        Builds.BuildFor(browser, platform, arch).Build
        ?? throw new InvalidOperationException(Builds.BuildFor(browser, platform, arch).Unsupported);

    public static TheoryData<string, string, string, string> ChromeBuilds =>
        new()
        {
            {
                "darwin",
                "arm64",
                "mac-arm64",
                "chrome-mac-arm64/Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing"
            },
            {
                "darwin",
                "x64",
                "mac-x64",
                "chrome-mac-x64/Google Chrome for Testing.app/Contents/MacOS/Google Chrome for Testing"
            },
            { "linux", "x64", "linux64", "chrome-linux64/chrome" },
            { "linux", "arm64", "linux-arm64", "chrome-linux-arm64/chrome" },
            { "win32", "x64", "win64", "chrome-win64/chrome.exe" },
        };

    public static TheoryData<string, string, string, string> HeadlessShellBuilds =>
        new()
        {
            { "darwin", "arm64", "mac-arm64", "chrome-headless-shell-mac-arm64/chrome-headless-shell" },
            { "darwin", "x64", "mac-x64", "chrome-headless-shell-mac-x64/chrome-headless-shell" },
            { "linux", "x64", "linux64", "chrome-headless-shell-linux64/chrome-headless-shell" },
            { "linux", "arm64", "linux-arm64", "chrome-headless-shell-linux-arm64/chrome-headless-shell" },
            { "win32", "x64", "win64", "chrome-headless-shell-win64/chrome-headless-shell.exe" },
        };

    public static TheoryData<string, string, string, string> FirefoxBuilds =>
        new()
        {
            {
                "darwin",
                "arm64",
                "https://archive.mozilla.org/pub/firefox/releases/161.0.1/mac/en-US/Firefox%20161.0.1.dmg",
                "Firefox.app/Contents/MacOS/firefox"
            },
            {
                "darwin",
                "x64",
                "https://archive.mozilla.org/pub/firefox/releases/161.0.1/mac/en-US/Firefox%20161.0.1.dmg",
                "Firefox.app/Contents/MacOS/firefox"
            },
            {
                "linux",
                "x64",
                "https://archive.mozilla.org/pub/firefox/releases/161.0.1/linux-x86_64/en-US/firefox-161.0.1.tar.xz",
                "firefox/firefox"
            },
            {
                "linux",
                "arm64",
                "https://archive.mozilla.org/pub/firefox/releases/161.0.1/linux-aarch64/en-US/firefox-161.0.1.tar.xz",
                "firefox/firefox"
            },
        };

    [Theory]
    [MemberData(nameof(ChromeBuilds))]
    public void Maps_Chrome_for_Testing_on_platform_arch_to_label(
        string platform,
        string arch,
        string label,
        string executable
    )
    {
        var build = Found(BuildName.Chromium, platform, arch);
        Assert.Equal(
            $"https://storage.googleapis.com/chrome-for-testing-public/158.0.8127.107/{label}/chrome-{label}.zip",
            build.Url
        );
        Assert.Equal(ArchiveKind.Zip, build.Archive);
        Assert.Equal(executable, build.Executable);
        Assert.Matches(new Regex("^[0-9a-f]{64}\\z"), build.Sha256);
    }

    [Theory]
    [MemberData(nameof(HeadlessShellBuilds))]
    public void Maps_the_Chrome_for_Testing_headless_shell_on_platform_arch_to_label(
        string platform,
        string arch,
        string label,
        string executable
    )
    {
        var build = Found(BuildName.ChromiumHeadlessShell, platform, arch);
        Assert.Equal(
            $"https://storage.googleapis.com/chrome-for-testing-public/158.0.8127.107/{label}/chrome-headless-shell-{label}.zip",
            build.Url
        );
        Assert.Equal(executable, build.Executable);
        Assert.Matches(new Regex("^[0-9a-f]{64}\\z"), build.Sha256);

        // Its own directory in the cache, beside full Chrome's.
        Assert.NotEqual(
            Builds.InstallDir("/cache", build),
            Builds.InstallDir("/cache", Found(BuildName.Chromium, platform, arch))
        );
    }

    [Fact]
    public void Runs_Chromium_headless_on_its_headless_shell_and_headed_on_full_Chrome()
    {
        Assert.Equal(BuildName.ChromiumHeadlessShell, Builds.BuildNameFor(BrowserName.Chromium, false));
        Assert.Equal(BuildName.Chromium, Builds.BuildNameFor(BrowserName.Chromium, true));
        Assert.Equal(BuildName.Firefox, Builds.BuildNameFor(BrowserName.Firefox, false));
        Assert.Equal(BuildName.Firefox, Builds.BuildNameFor(BrowserName.Firefox, true));
    }

    [Theory]
    [MemberData(nameof(FirefoxBuilds))]
    public void Maps_Firefox_on_platform_arch(string platform, string arch, string url, string executable)
    {
        var build = Found(BuildName.Firefox, platform, arch);
        Assert.Equal(url, build.Url);
        Assert.Equal(executable, build.Executable);
        Assert.Matches(new Regex("^[0-9a-f]{64}\\z"), build.Sha256);
    }

    [Fact]
    public void Refuses_Windows_Firefox_which_ships_as_an_installer_only_and_names_executablePath()
    {
        var lookup = Builds.BuildFor(BuildName.Firefox, "win32", "x64");
        Assert.Null(lookup.Build);
        Assert.Matches("installer only.*executablePath", lookup.Unsupported);
    }

    [Fact]
    public void Refuses_a_host_with_no_pinned_build()
    {
        Assert.Contains(
            "no pinned build for win32-arm64",
            Builds.BuildFor(BuildName.Chromium, "win32", "arm64").Unsupported
        );
        Assert.Contains("set executablePath", Builds.BuildFor(BuildName.Firefox, "freebsd", "x64").Unsupported);
    }
}
