// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.BrowserProvider;

namespace E2E.Tests.FixtureWebEngine;

/// <summary>
/// .NET-only: a test base class that builds a web engine, or none, gets a worker per attempt, so no worker outlives its test and each
/// test starts with its own <c>BaseUrl</c>, also when the class keeps one engine.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class TheFixtureWebEngineTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Starts_each_attempt_on_a_worker_of_its_own(bool keepsOneEngine)
    {
        using var first = await TinySite.StartAsync("<h1>first app</h1>");
        using var second = await TinySite.StartAsync("<h1>second app</h1>");
        var prepared = new PreparedEngines();
        var kept = keepsOneEngine ? WebEngine.Create() : null;

        try
        {
            foreach (var (site, heading) in new[] { (first, "first app"), (second, "second app") })
            {
                var fixture = new Fixture(site.Url, kept, prepared);
                try
                {
                    await fixture.StartAsync();
                    await fixture.ShowsAsync(heading);
                    Assert.False(fixture.HasTargetWorker);
                }
                finally
                {
                    await fixture.FinishAsync();
                }
            }
        }
        finally
        {
            await FinishAsync(prepared);
        }
    }

    [Theory]
    [InlineData(BrowserProviderScope.Worker)]
    [InlineData(BrowserProviderScope.Attempt)]
    public async Task Leases_from_a_provider_for_each_attempt_with_the_target_and_run_id_of_its_fixture(
        BrowserProviderScope scope
    )
    {
        var requests = new List<BrowserRequest>();
        var cloud = new ToyCloud(scope)
        {
            OnAcquire = (request, _) =>
            {
                requests.Add(request);
                return Task.FromException<BrowserLease>(new InvalidOperationException("no browser today"));
            },
        };
        var kept = WebEngine.Create(new WebEngineOptions { Browser = cloud });
        var prepared = new PreparedEngines();

        try
        {
            foreach (var token in new[] { "first-fixture", "second-fixture" })
            {
                var fixture = new Fixture("https://app.test", kept, prepared) { Token = token };

                var failure = await Record.ExceptionAsync(fixture.StartAsync);

                Assert.Contains("toy-cloud", failure?.Message);
            }
        }
        finally
        {
            await FinishAsync(prepared);
        }

        Assert.Equal(["first-fixture", "second-fixture"], requests.Select(request => request.Env["TOY_TOKEN"]));
        Assert.All(requests, request =>
        {
            Assert.Equal(AttemptReport.RunId, request.RunId);
            Assert.Equal("checkout", request.TargetName);
            Assert.Equal((0, 1), (request.Slot, request.Slots));
        });
        Assert.All(requests, request =>
            Assert.Equal(scope == BrowserProviderScope.Attempt, request.AttemptId is not null)
        );
    }

    [Fact]
    public async Task Sweeps_a_lease_its_release_left_open_at_the_end_of_the_run_with_the_real_target_and_run_id()
    {
        var cloud = new ToyCloud(sweep: ToySweep.Open, failRelease: true);
        var dialer = new Dialer();
        var kept = WebDefinition.DefineWebEngine(new WebEngineOptions { Browser = cloud }, dialer.Engine);
        var prepared = new PreparedEngines();

        try
        {
            var fixture = new Fixture("https://app.test", kept, prepared) { Token = "t" };
            await fixture.StartAsync();
            var failure = await Record.ExceptionAsync(fixture.FinishAsync);

            // The attempt's close tried to give the lease back and failed: the lease is still open, and the attempt did not sweep it.
            Assert.Contains(
                "could not release browser lease-0: stop failed",
                failure?.Message,
                StringComparison.Ordinal
            );
            Assert.Equal(["lease-0"], cloud.ReleasedIds);
            Assert.Empty(cloud.Swept);
            Assert.Equal(["lease-0"], cloud.Open.Keys);

            await FinishAsync(prepared);

            var swept = Assert.Single(cloud.Swept);
            Assert.Equal((AttemptReport.RunId, "checkout"), (swept.RunId, swept.TargetName));
            Assert.Equal("t", swept.Env["TOY_TOKEN"]);
            Assert.Empty(cloud.Open);
        }
        finally
        {
            await FinishAsync(prepared);
        }
    }

    [Fact]
    public async Task Does_not_sweep_a_live_attempts_browser_when_another_attempt_ends()
    {
        var cloud = new ToyCloud(sweep: ToySweep.Open);
        cloud.OnRelease = (lease, _, _) =>
        {
            if (lease.Id == "lease-0")
            {
                return Task.FromException(new InvalidOperationException("stop failed"));
            }

            cloud.Open.Remove(lease.Id);
            return Task.CompletedTask;
        };
        var dialer = new Dialer();
        var kept = WebDefinition.DefineWebEngine(new WebEngineOptions { Browser = cloud }, dialer.Engine);
        var prepared = new PreparedEngines();

        try
        {
            var first = new Fixture("https://app.test", kept, prepared) { Token = "first" };
            var second = new Fixture("https://app.test", kept, prepared) { Token = "second" };
            await first.StartAsync();
            await second.StartAsync();
            var failure = await Record.ExceptionAsync(first.FinishAsync);
            Assert.Contains(
                "could not release browser lease-0: stop failed",
                failure?.Message,
                StringComparison.Ordinal
            );

            // The first attempt ended with its lease still open, and the second attempt's browser is still live: nothing was swept.
            Assert.Empty(cloud.Swept);
            Assert.Equal(["lease-0", "lease-1"], [.. cloud.Open.Keys]);

            await second.FinishAsync();
            Assert.Empty(cloud.Swept);
            Assert.Equal(["lease-0"], cloud.Open.Keys);

            await FinishAsync(prepared);

            var swept = Assert.Single(cloud.Swept);
            Assert.Equal((AttemptReport.RunId, "checkout"), (swept.RunId, swept.TargetName));
            Assert.Empty(cloud.Open);
        }
        finally
        {
            await FinishAsync(prepared);
        }
    }

    private static Task FinishAsync(PreparedEngines prepared) =>
        prepared.FinishAsync(
            new FinishScope
            {
                RunId = AttemptReport.RunId,
                Env = PreparedEngines.ProcessEnvironment(),
                CleanupTimeout = E2EDefaults.CleanupTimeout,
                Notice = (_, _) => { },
                OnFailure = failure => Assert.Fail(failure.Message),
            }
        );

    private sealed class Fixture(string url, IEngineDefinition? kept, PreparedEngines prepared) : E2EFixture
    {
        protected override E2EConfig Config =>
            E2EConfig.Parse(
                """{"targets":[{"name":"checkout","platform":"web","app":{"url":"https://app.test"}}]}""",
                Path.GetTempPath(),
                _ => null
            );

        internal override PreparedEngines Prepared => prepared;

        internal override HostReservations Reservations { get; } = new();

        protected override IEngineDefinition? CreateEngineDefinition() => kept;

        protected override string? BaseUrl => url;

        public string? Token { get; init; }

        protected override IReadOnlyDictionary<string, string?> RunEnvironment =>
            new Dictionary<string, string?>(base.RunEnvironment) { ["TOY_TOKEN"] = Token };

        protected override CacheMode CacheMode => CacheMode.Off;

        public bool HasTargetWorker => Prepared.Worker(EngineDefinitionInUse!, TargetName) is not null;

        public Task StartAsync() => StartSessionAsync("fixture web engine", 1, null, () => false, default);

        public async Task ShowsAsync(string heading)
        {
            await App.OpenAsync();
            await Expect.That(Screen.GetByRole("heading")).ToHaveTextAsync(heading);
        }

        public async Task FinishAsync()
        {
            if (TakeSession() is { } session)
            {
                session.Complete();
                await session.DisposeAsync();
            }
        }
    }
}
