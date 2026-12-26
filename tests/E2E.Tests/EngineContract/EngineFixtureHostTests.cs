// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineContract;

/// <summary>
/// .NET-only: upstream's engine hands its fixture factories an <c>EngineFixtureContext</c> (<c>engine-contract.test.ts</c> has the
/// engine-contributed fixture tests, which the port does not run). The port's <see cref="IEngineFixtureHost"/> hands a session the
/// context, with the <c>locator</c> member only, once the attempt's screen exists.
/// </summary>
public sealed class EngineFixtureHostTests
{
    [Fact]
    public async Task Hands_a_session_that_hosts_a_fixture_a_context_that_mints_locators_on_the_attempts_screen()
    {
        var engine = new HostingEngine();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                BaseUrl = "https://billing.test",
                TestTitle = "fixture host",
            }
        );
        await session.Screen.NavigateAsync("/settings/billing");
        var context = Assert.IsType<EngineFixtureContext>(engine.Context);
        var locator = context.Locator(
            LocatorExpression.ForRole("heading", TextMatch.FromString("Billing"), new RoleOptions())
        );
        Assert.Equal(1, await locator.CountAsync());
        Assert.Throws<ArgumentNullException>(() => context.Locator(null!));
    }

    /// <summary>A simple engine whose session hosts a fixture and keeps the context it was given.</summary>
    private sealed class HostingEngine : IEngine
    {
        public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

        public EngineFixtureContext? Context { get; private set; }

        public string Platform => "document";

        public string? FixtureName => "hosted";

        public string Version => "1.0.0";

        public EngineCapabilities Capabilities =>
            EngineCapabilities.Observation
            | EngineCapabilities.Actions
            | EngineCapabilities.Location
            | EngineCapabilities.Keyboard
            | EngineCapabilities.Scroll
            | EngineCapabilities.History;

        public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
            Task.FromResult<IEngineSession>(new Session(this));

        private sealed class Session(HostingEngine engine) : IEngineSession, IEngineFixtureHost
        {
            private string _route = "/";

            public string Route => _route;

            public Task OpenAsync(string url, CancellationToken cancellationToken)
            {
                _route = url.StartsWith('/') ? url : new Uri(url).AbsolutePath;
                return Task.CompletedTask;
            }

            public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
                Task.FromResult(
                    new Observation
                    {
                        Route = _route,
                        Location = _route,
                        Roots =
                            _route == "/settings/billing"
                                ? [new SemanticNode(new NodeRef("e1", ""), "heading", "Billing")]
                                : [],
                    }
                );

            public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
                LocatorExpression expression,
                TimeSpan timeout,
                CancellationToken cancellationToken
            ) =>
                [
                    .. LocatorResolver.Resolve(
                        await ObserveAsync(cancellationToken).ConfigureAwait(false),
                        expression,
                        expression.IncludeHidden
                    ),
                ];

            public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
                Task.CompletedTask;

            public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

            public void CreateFixtures(EngineFixtureContext context) => engine.Context = context;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
