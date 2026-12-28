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

    [Fact]
    public async Task Leases_from_a_provider_for_each_attempt_with_the_environment_of_its_fixture()
    {
        var tokens = new List<string?>();
        var cloud = new ToyCloud
        {
            OnAcquire = (request, _) =>
            {
                tokens.Add(request.Env["TOY_TOKEN"]);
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

        Assert.Equal(["first-fixture", "second-fixture"], tokens);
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
        protected override E2EConfig Config => E2EConfig.Parse("{}", Path.GetTempPath(), _ => null);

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
