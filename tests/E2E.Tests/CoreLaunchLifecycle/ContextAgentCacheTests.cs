// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CoreLaunchLifecycle;

/// <summary>
/// Upstream's <c>describe('context.agent cache')</c>, nested in <c>describe('@e2e-dev/core launch lifecycle')</c>
/// (<c>tests/integration/core-launch-lifecycle.test.ts</c>): the replay cache of a launched context's agent.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ContextAgentCacheTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-lifecycle-cache-").FullName;
    private readonly List<Context> _launched = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        foreach (var opened in _launched)
        {
            try
            {
                await opened.CloseAsync();
            }
            catch (Exception cause)
            {
                // Closing is checked by the tests that look at it.
                _ = cause;
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    private async Task<Context> Host(IEngine engine, LaunchOptions options)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            options with
            {
                App = FakeApp,
                Cwd = _dir,
                Env = options.Env ?? new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    private static string[] Recordings(string cacheDir) =>
        Directory.Exists(cacheDir)
            ? [.. Directory.EnumerateFiles(cacheDir, "*.json", SearchOption.AllDirectories)]
            : [];

    private static async Task<string?> Checkout(Context session, string agent = "default")
    {
        await session.App.OpenAsync("/");
        var result = await session.Agent.ActAsync("checkout with the coupon", new ActOptions { Agent = agent });
        await session.Screen.GetByRole("status", "Paid").WaitForAsync();
        return result.Cache?.Mode;
    }

    [Fact]
    public async Task IsolatesRecordingsByContextAndAgentNameIncludingOutsideATest()
    {
        var cacheDir = Path.Combine(_dir, "cache");
        var (executor, calls) = ContextAgentTests.Scripted();
        var root = await Host(
            new DocumentEngineAdapter(ContextAgentTests.Shop()),
            new LaunchOptions
            {
                Cache = new CacheConfig { Directory = cacheDir, Mode = CacheMode.ReadWrite },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions { Executor = executor },
                    ["express"] = new AgentOptions { Executor = executor },
                },
            }
        );

        async Task<string?> Round(string? name = null, string? agent = null)
        {
            await using var session = await root.CreateAsync(new ContextOptions { Name = name });
            return await Checkout(session, agent ?? "default");
        }

        foreach (var mode in new[] { "missed", "self-finalized" })
        {
            Assert.Equal(mode, await Round());
            Assert.Equal(mode, await Round("checkout"));
            Assert.Equal(mode, await Round("checkout", "express"));
            Assert.Equal(mode, await Round("coupon"));
        }

        Assert.Equal(4, calls());
        Assert.Equal(4, Recordings(cacheDir).Length);
    }

    [Fact]
    public async Task UsesTheLiveRedactionLedgerForTheAgentContext()
    {
        var cacheDir = Path.Combine(_dir, "cache");

        async Task<string?> Round(string token)
        {
            var (executor, _) = ContextAgentTests.Scripted();
            await using var opened = await Host(
                new DocumentEngineAdapter(ContextAgentTests.Shop()),
                new LaunchOptions
                {
                    Secrets = new Dictionary<string, string?> { ["TOKEN"] = token },
                    Cache = new CacheConfig { Directory = cacheDir, Mode = CacheMode.ReadWrite },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor, Context = $"Sign in with {token}." },
                    },
                }
            );
            return await Checkout(opened);
        }

        Assert.Equal("missed", await Round("first-token-1234"));
        Assert.Equal("self-finalized", await Round("second-token-5678"));
        Assert.Single(Recordings(cacheDir));
    }

    // Upstream's launch cache also takes 'read-write' and { mode? } with the mode unset, which CI turns read-only: the port's CacheConfig has no unset mode.
    [Fact]
    public async Task Partial_HonorsExplicitModesAndE2E_CACHE_DIR()
    {
        var cacheDir = Path.Combine(_dir, "from-env");
        var env = new Dictionary<string, string?> { ["E2E_CACHE_DIR"] = cacheDir };

        async Task<string?> Round(CacheMode mode)
        {
            var (executor, _) = ContextAgentTests.Scripted();
            await using var root = await Host(
                new DocumentEngineAdapter(ContextAgentTests.Shop()),
                new LaunchOptions
                {
                    Env = env,
                    Cache = new CacheConfig { Mode = mode },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );
            await using var session = await root.CreateAsync(new ContextOptions());
            return await Checkout(session);
        }

        Assert.Equal("missed", await Round(CacheMode.ReadOnly));
        Assert.Empty(Recordings(cacheDir));
        Assert.Equal("missed", await Round(CacheMode.ReadWrite));
        Assert.Single(Recordings(cacheDir));
        Assert.Equal("self-finalized", await Round(CacheMode.ReadOnly));
        Assert.Null(await Round(CacheMode.Off));
    }
}
