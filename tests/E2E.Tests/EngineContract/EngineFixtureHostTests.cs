// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineContract;

/// <summary>
/// .NET-only: upstream's engine hands its fixture factories a screen (<c>engine-contract.test.ts</c> has the engine-contributed fixture
/// tests, which the port does not run). A handle's <see cref="EngineSessionHandle.Extend"/> is given the attempt's screen, which an
/// engine mints its own locators on.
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
                Definition = engine.Engine,
                BaseUrl = "https://billing.test",
                TestTitle = "fixture host",
            }
        );
        await session.Screen.NavigateAsync("/settings/billing");
        var screen = session.App.Members<Hosted>().Screen;
        var locator = EngineExtend.CustomLocator(
            screen,
            LocatorExpression.ForRole("heading", TextMatch.FromString("Billing"), new RoleOptions())
        );
        Assert.Equal(1, await locator.CountAsync());
        Assert.Throws<ArgumentNullException>(() =>
        {
            _ = EngineExtend.CustomLocator(screen, null!);
        });
    }

    private sealed record Hosted(Screen Screen);

    /// <summary>A simple engine whose handle contributes the screen its <c>extend</c> was given.</summary>
    private sealed class HostingEngine
    {
        private string _route = "/";

        public Engine<object> Engine => TestEngines.Of("document", Open, "document", "1.0.0");

        private Observation Observe() =>
            new()
            {
                Route = _route,
                Location = _route,
                Roots =
                    _route == "/settings/billing"
                        ? [new SemanticNode(new NodeRef("e1", ""), "heading", "Billing")]
                        : [],
            };

        private EngineSessionHandle Open() =>
            new()
            {
                Observe = (_, _) => Task.FromResult(EngineHandleWrap.SnapshotOf(Observe())),
                Locate = (expression, _) =>
                    Task.FromResult<IReadOnlyList<SemanticNode>>([
                        .. LocatorResolver.Resolve(Observe(), expression, expression.IncludeHidden),
                    ]),
                Navigate = (navigate, _) =>
                {
                    var url = navigate.Url;
                    _route = url.StartsWith('/') ? url : new Uri(url).AbsolutePath;
                    return Task.CompletedTask;
                },
                Extend = (_, screen) => new EngineExtension { App = new Hosted(screen) },
            };
    }
}
