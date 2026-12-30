// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;

namespace E2E.Tests.TraceCacheOverlap;

/// <summary>
/// Upstream's <c>checkoutSessions</c> (<c>tests/integration/trace-cache-overlap.test.ts</c>): a shared project and cache across independent launches of the
/// same checkout.
/// </summary>
internal sealed class CheckoutSessions : IAsyncDisposable
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-trace-cache-overlap-").FullName;
    private PreparedEngine? _host;
    private string? _preceding;
    private bool _priming;

    public string CacheDir => Path.Combine(_dir, "cache");

    /// <summary>Opens the host the sessions launch from; call it once, before <see cref="Open"/>.</summary>
    public Task<CheckoutSessions> StartAsync(IStepExecutor executor, string? preceding = null)
    {
        _preceding = preceding;
        _host = Launch.Prepare(
            DocumentEngine.Create(ContextAgentTests.Shop()),
            new LaunchOptions
            {
                App = FakeApp,
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions
                    {
                        Executor = OverlapExecutors.WithPriming(executor, () => _priming),
                    },
                },
                Cache = new CacheConfig { Mode = CacheMode.ReadWrite, Directory = CacheDir },
            }
        );
        return Task.FromResult(this);
    }

    public int Entries =>
        Directory.Exists(CacheDir)
            ? Directory.EnumerateFiles(CacheDir, RecordingFiles.Pattern, SearchOption.AllDirectories).Count()
            : 0;

    public async Task<Context> Open()
    {
        var session = await Launch.LaunchAsync(_host!, new ContextOptions { Name = "checkout" });
        try
        {
            await session.Screen.NavigateAsync("/");
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }

        return session;
    }

    /// <summary>Upstream's <c>baseline</c>: opens a session and runs the preceding step first, when one is set.</summary>
    public async Task<Context> BaselineAsync()
    {
        var session = await Open();
        if (_preceding is not null)
        {
            _priming = true;
            try
            {
                await session.Agent.ActAsync(_preceding);
            }
            finally
            {
                _priming = false;
            }
        }

        return session;
    }

    public async Task Seed()
    {
        await using var session = await BaselineAsync();
        await session.Agent.ActAsync("checkout");
        await session.Screen.GetByRole("status", "Paid").WaitForAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }

        Directory.Delete(_dir, recursive: true);
    }
}
