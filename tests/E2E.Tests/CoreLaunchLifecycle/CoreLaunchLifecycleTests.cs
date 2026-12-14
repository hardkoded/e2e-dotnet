// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CoreLaunchLifecycle;

/// <summary>
/// Upstream's <c>describe('@e2e-dev/core launch lifecycle')</c> (<c>tests/integration/core-launch-lifecycle.test.ts</c>): cancellation, cleanup,
/// storage expiry, secrets and replay on launched contexts. Only the <c>it</c> the port's fake engine can run is here; the rest are ported with the
/// changed core tests.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class CoreLaunchLifecycleTests : IAsyncLifetime
{
    private static readonly LaunchApp FakeApp = new() { Url = "http://127.0.0.1:4500" };

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-core-lifecycle-").FullName;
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
            catch (AggregateException cause)
            {
                // Closing is checked by the tests that look at it.
                _ = cause;
            }
        }

        Directory.Delete(_dir, recursive: true);
    }

    private async Task<Context> Host(CoreFakeEngine engine, LaunchOptions? options = null)
    {
        var opened = await Launch.LaunchAsync(
            engine,
            (options ?? new LaunchOptions()) with
            {
                Cwd = _dir,
                Env = new Dictionary<string, string?>(),
            }
        );
        _launched.Add(opened);
        return opened;
    }

    [Fact]
    public async Task RefusesAnAbortedSignalWithCANCELLEDBeforeTheEnginePreparesInLaunchAndCreate()
    {
        var engine = new CoreFakeEngine();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var launch = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Launch.LaunchAsync(
                engine,
                new LaunchOptions
                {
                    Cwd = _dir,
                    App = FakeApp,
                    Signal = aborted.Token,
                    Env = new Dictionary<string, string?>(),
                }
            )
        );
        Assert.Equal("CANCELLED", launch.Code);
        Assert.Empty(engine.Events);
        var context = await Host(engine, new LaunchOptions { App = FakeApp });
        var create = await Assert.ThrowsAsync<InfrastructureException>(() =>
            context.CreateAsync(new ContextOptions { Signal = aborted.Token })
        );
        Assert.Equal("CANCELLED", create.Code);
        Assert.Equal(1, engine.Starts);
    }

    [Fact]
    public async Task ClosingTheFirstContextClosesEveryContextTheLaunchMadeThenTheEngine()
    {
        var engine = new CoreFakeEngine();
        var first = await Host(engine, new LaunchOptions { App = FakeApp });
        var second = await first.CreateAsync(new ContextOptions());
        var third = await second.CreateAsync(new ContextOptions { Name = "checkout" });
        Assert.Equal("checkout", third.Name);
        Assert.Equal(3, engine.Starts);
        await first.CloseAsync();
        Assert.Equal(3, engine.Disposes);
        Assert.Equal(1, engine.Stats().Disposes);
        await Assert.ThrowsAsync<InfrastructureException>(() => second.CreateAsync(new ContextOptions()));
    }
}
