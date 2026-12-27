// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.CliCache;

/// <summary>
/// <c>describe('e2e cache configuration')</c> of upstream <c>tests/unit/cli-cache.test.ts</c>. Partial: "can inspect a separate cache when %s
/// matches a test under output" has no <c>tests</c> globs to set, since the port's tests are compiled. Not ported: "refuses a custom store it cannot
/// enumerate". The port's config file cannot name a <c>cache.store</c> (code sets it with <c>WithCacheStore</c>), so the CLI never sees one.
/// </summary>
public sealed class E2eCacheConfigurationTests : IDisposable
{
    private readonly CacheCli _cli = new();

    public void Dispose() => _cli.Dispose();

    [Fact]
    public void Partial_Can_inspect_a_separate_cache_when_a_file_sits_under_output()
    {
        _cli.WriteConfig(
            """{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "http://127.0.0.1:3000" } }], "output": "out" }"""
        );
        Directory.CreateDirectory(Path.Combine(_cli.Root, "out", "results"));
        File.WriteAllText(Path.Combine(_cli.Root, "out", "results", "source.e2e.ts"), "");
        _cli.Seed((new string('a', 64), CacheCli.Trace(null, null, 1)));
        _cli.Invoke("stats", "--cache-dir", CacheCli.CacheDir);
        Assert.Equal(0, _cli.ExitCode);
        Assert.Contains("entries    1", _cli.Stdout, StringComparison.Ordinal);
    }

    [Fact]
    public void Fails_with_the_config_error_when_the_config_is_missing()
    {
        File.Delete(Path.Combine(_cli.Root, "e2e.config.json"));
        _cli.Invoke("ls");
        Assert.Contains("config file not found", _cli.Stderr, StringComparison.Ordinal);
        Assert.Equal(2, _cli.ExitCode);
    }
}
