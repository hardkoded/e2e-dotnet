// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.InstallBuilds;

/// <summary>Ported from <c>describe('cache root')</c> in upstream's <c>packages/bidi/tests/unit/install-builds.test.ts</c>.</summary>
public sealed class CacheRootTests
{
    private static readonly CacheHost s_mac = new("darwin", "/Users/me", "/work");
    private static readonly CacheHost s_linux = new("linux", "/home/me", "/work");
    private static readonly CacheHost s_windows = new("win32", "C:\\Users\\me", "C:\\work");

    private static Dictionary<string, string?> Env(string? key = null, string? value = null) =>
        key is null ? [] : new() { [key] = value };

    [Fact]
    public void Takes_E2E_BIDI_BROWSERS_PATH_relative_to_the_working_directory()
    {
        Assert.Equal("/opt/browsers", Builds.CacheRoot(Env("E2E_BIDI_BROWSERS_PATH", "/opt/browsers"), s_linux));
        Assert.Equal("/work/.browsers", Builds.CacheRoot(Env("E2E_BIDI_BROWSERS_PATH", ".browsers"), s_mac));
        Assert.Equal("C:\\work\\browsers", Builds.CacheRoot(Env("E2E_BIDI_BROWSERS_PATH", "browsers"), s_windows));
    }

    [Fact]
    public void Uses_the_platform_cache_directory_otherwise()
    {
        Assert.Equal("/Users/me/Library/Caches/e2e-bidi", Builds.CacheRoot(Env(), s_mac));
        Assert.Equal("D:\\Local\\e2e-bidi", Builds.CacheRoot(Env("LOCALAPPDATA", "D:\\Local"), s_windows));
        Assert.Equal("C:\\Users\\me\\AppData\\Local\\e2e-bidi", Builds.CacheRoot(Env(), s_windows));
        Assert.Equal("/xdg/e2e-bidi", Builds.CacheRoot(Env("XDG_CACHE_HOME", "/xdg"), s_linux));
        Assert.Equal("/home/me/.cache/e2e-bidi", Builds.CacheRoot(Env(), s_linux));
        Assert.Equal("/home/me/.cache/e2e-bidi", Builds.CacheRoot(Env("XDG_CACHE_HOME", "relative"), s_linux));
    }
}
