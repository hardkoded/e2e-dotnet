// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CoreDisposeFlush;

/// <summary>
/// Upstream's <c>describe('dispose() with a stalled cache flush')</c> (<c>tests/integration/core-dispose-flush.test.ts</c>): disposing of a context
/// cuts its running calls before it waits on the agent cache, whose store may stall.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class DisposeWithAStalledCacheFlushTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-dispose-flush-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task CancelsTheRunningCallsBeforeItWaitsOnTheFlush()
    {
        var (brain, _) = ContextAgentTests.Scripted();
        using var release = new ManualResetEventSlim();
        var flushing = 0;
        var context = await Launch.LaunchAsync(
            new HangingNavigation(new DocumentEngineAdapter(ContextAgentTests.Shop())),
            new LaunchOptions
            {
                Cwd = _dir,
                App = new LaunchApp { Url = "http://127.0.0.1:4500" },
                Env = new Dictionary<string, string?>(),
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Executor = brain } },
                Cache = new CacheConfig
                {
                    Store = new StalledStore(release, () => Interlocked.Exchange(ref flushing, 1)),
                },
            }
        );
        Task? closing = null;
        try
        {
            await context.Screen.NavigateAsync("/");
            await context.Agent.ActAsync("checkout with the coupon");
            await context.Screen.GetByRole("status", "Paid").WaitForAsync();
            var running = Failed(context.Screen.NavigateAsync("/slow"));
            var settled = 0;
            closing = context.CloseAsync();
            _ = closing.ContinueWith(_ => Volatile.Write(ref settled, 1), TaskScheduler.Default);
            // A flush that ran first would leave the navigation running until the store answered.
            var first = await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.Same(running, first);
            var cut = Assert.IsAssignableFrom<E2EException>(await running);
            Assert.Equal("CANCELLED", cut.Code);
            Assert.Contains("screen.navigate", cut.Message, StringComparison.Ordinal);
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (Volatile.Read(ref flushing) == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            Assert.Equal(1, Volatile.Read(ref flushing));
            Assert.Equal(0, Volatile.Read(ref settled));
        }
        finally
        {
            release.Set();
            await (closing ?? context.CloseAsync());
        }
    }

    private static async Task<Exception?> Failed(Task call)
    {
        try
        {
            await call;
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }

    /// <summary>A store that finds nothing and holds each write until the test releases it. Upstream's <c>cache.store</c> of the test.</summary>
    private sealed class StalledStore(ManualResetEventSlim release, Action onWrite) : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key) => new() { Reason = "no-entry" };

        public int? Write(string key, CacheEntry entry)
        {
            onWrite();
            release.Wait(TimeSpan.FromSeconds(60));
            return 1;
        }

        public void Delete(string key) { }
    }

    /// <summary>The document engine whose navigation to <c>/slow</c> never answers. Upstream's <c>onNavigate</c> of the test.</summary>
    private sealed class HangingNavigation(IEngine inner) : IEngine
    {
        public string AppIdentity(EngineAppDeclaration app, string projectRoot) => inner.AppIdentity(app, projectRoot);

        public string Platform => inner.Platform;

        public string Version => inner.Version;

        public IReadOnlyCollection<string> ActionKinds => inner.ActionKinds;

        public EngineCapabilities Capabilities => inner.Capabilities;

        public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
            new HangingSession(await inner.StartAsync(options, cancellationToken));

        private sealed class HangingSession(IEngineSession inner) : IEngineSession
        {
            public string Route => inner.Route;

            public IReadOnlyCollection<string> ActionKinds => inner.ActionKinds;

            public Task OpenAsync(string url, CancellationToken cancellationToken) =>
                url.EndsWith("/slow", StringComparison.Ordinal)
                    ? new TaskCompletionSource().Task
                    : inner.OpenAsync(url, cancellationToken);

            public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
                inner.ObserveAsync(cancellationToken);

            public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
                inner.PerformAsync(node, action, cancellationToken);

            public Task PressAsync(string key, CancellationToken cancellationToken) =>
                inner.PressAsync(key, cancellationToken);

            public Task<IReadOnlyList<SemanticNode>> LocateAsync(
                LocatorExpression expression,
                TimeSpan timeout,
                CancellationToken cancellationToken
            ) => inner.LocateAsync(expression, timeout, cancellationToken);

            public ValueTask DisposeAsync() => inner.DisposeAsync();
        }
    }
}
