// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.CoreLaunchLifecycle;

/// <summary>
/// .NET-only: <c>LaunchFamily.ResolveCacheConfig</c> is the port's launch-side split of upstream's one <c>resolveCacheConfig</c>, so its
/// branches get unit facts here; the behavior itself is upstream's <c>it('honors CI defaults, explicit modes and E2E_CACHE_DIR')</c> in
/// <see cref="ContextAgentCacheTests"/> and the <c>cache config resolution</c> describe for the config-file side.
/// </summary>
public sealed class LaunchCacheResolutionTests
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "e2e-launch-cache-tests"));
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static CacheConfig Resolve(CacheConfig? cache, params (string Name, string Value)[] env) =>
        LaunchFamily.ResolveCacheConfig(
            cache,
            Root,
            new LaunchOptions { Env = env.ToDictionary(pair => pair.Name, pair => (string?)pair.Value) }
        );

    [Fact]
    public void None_given_is_off_and_an_unset_mode_defaults_by_CI()
    {
        Assert.Equal(CacheMode.Off, Resolve(null).Mode);
        Assert.Equal(CacheMode.ReadWrite, Resolve(new CacheConfig()).Mode);
        Assert.Equal(CacheMode.ReadOnly, Resolve(new CacheConfig(), ("CI", "true")).Mode);
        Assert.Equal(CacheMode.ReadOnly, Resolve(new CacheConfig { Mode = null }, ("CI", "1")).Mode);
        Assert.Equal(CacheMode.ReadWrite, Resolve(new CacheConfig(), ("CI", "false")).Mode);
    }

    [Fact]
    public void An_explicit_mode_is_honored_in_CI_and_a_store_exempts_an_unset_mode()
    {
        var ci = new[] { ("CI", "1") };
        Assert.Equal(CacheMode.ReadWrite, Resolve(CacheMode.ReadWrite, ci).Mode);
        Assert.Equal(CacheMode.ReadOnly, Resolve(CacheMode.ReadOnly, ci).Mode);
        Assert.Equal(CacheMode.Off, Resolve(CacheMode.Off, ci).Mode);
        Assert.Equal(CacheMode.ReadWrite, Resolve(new CacheConfig { Store = new EmptyStore() }, ci).Mode);
    }

    [Fact]
    public void Strict_with_the_cache_off_is_refused()
    {
        var refusal = Assert.Throws<ConfigurationException>(() =>
            Resolve(new CacheConfig { Mode = CacheMode.Off, Strict = true })
        );
        Assert.Equal("INVALID_CONFIG", refusal.Code);
        Assert.Contains(
            "cache.strict replays recordings, so it needs the replay cache: cache mode is 'off'",
            refusal.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(CacheMode.ReadOnly, Resolve(new CacheConfig { Strict = true }, ("CI", "1")).Mode);
    }

    [Fact]
    public void A_blank_directory_is_refused_even_beside_an_override()
    {
        Assert.Contains(
            "cache.dir must be a non-empty path",
            Assert
                .Throws<ConfigurationException>(() =>
                    Resolve(new CacheConfig { Directory = " " }, ("E2E_CACHE_DIR", "/abs/shared"))
                )
                .Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void E2E_CACHE_DIR_replaces_the_directory_beside_no_store_and_reads_a_leading_tilde()
    {
        Assert.Equal(Path.Combine(Home, "shared"), Resolve(new CacheConfig(), ("E2E_CACHE_DIR", "~/shared")).Directory);
        Assert.Equal(
            Path.GetFullPath("/abs/shared"),
            Resolve(new CacheConfig(), ("E2E_CACHE_DIR", "/abs/shared")).Directory
        );
        Assert.Equal(Path.Combine(Root, ".e2e", "cache"), Resolve(new CacheConfig(), ("E2E_CACHE_DIR", " ")).Directory);
        Assert.Equal(
            Path.Combine(Root, ".e2e", "cache"),
            Resolve(new CacheConfig { Store = new EmptyStore() }, ("E2E_CACHE_DIR", "/abs/shared")).Directory
        );
    }

    /// <summary>A store that holds nothing: a stand-in for a remote cache.</summary>
    private sealed class EmptyStore : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key) => new() { Reason = "no-entry" };

        public int? Write(string key, CacheEntry entry) => 0;

        public void Delete(string key) { }
    }
}
