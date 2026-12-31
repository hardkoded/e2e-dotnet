// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('the context fixture')</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class TheContextFixtureTests
{
    [Fact]
    public async Task Is_named_default_on_the_target_holding_the_same_app_and_screen_as_the_fixtures()
    {
        await using var windowed = await Windowed.StartAsync();
        var context = windowed.Context;

        Assert.Equal("default", context.Name);
        Assert.Equal(ScreenPinningSession.Target, context.Target);
        Assert.Same(windowed.Session.App, context.App);
        Assert.Same(windowed.Session.Screen, context.Screen);
        Assert.Same(context, windowed.Session.Context.Context);
    }

    [Fact]
    public async Task Restores_and_clears_storage_through_the_test_context()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { Storage = true, Navigation = true }
        );
        var context = windowed.Context;

        var saved = await context.Storage.GetAsync();
        await context.Storage.SetAsync(saved);
        using var read = new MemoryStream();
        await using (var stream = saved.OpenRead())
        {
            await stream.CopyToAsync(read);
        }

        Assert.Equal(read.ToArray(), await Assert.Single(windowed.Fake.RestoredStates).Data.ToArrayAsync());
        await context.Storage.ClearAsync();

        Assert.Equal(
            [OperationContext.FirstScreen],
            windowed.Fake.OperationsOf("session.reset").Select(operation => operation.Screen)
        );
    }

    [Fact]
    public async Task Keeps_the_app_open_when_the_engine_cannot_reset_it()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { Storage = true, CloseApp = true }
        );

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => windowed.Context.Storage.ClearAsync());

        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Empty(windowed.Fake.OperationsOf("session.close"));
    }

    [Fact]
    public async Task Does_not_treat_a_deep_link_as_the_URL_of_an_unreachable_browser_app()
    {
        // A device that opens links, whose open fails with a reason that would name the link's secret.
        var engine = TestEngines.Of("toy", () => new EngineSessionHandle
            {
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Navigate = (_, _) =>
                    Task.FromException(
                        new TestException(
                            "ACTION_FAILED",
                            "ECONNREFUSED on device",
                            new InvalidOperationException("failed for SECRET")
                        )
                    ),
                OpensLinks = true,
                LaunchesPinnedApp = true,
                OpenApp = (_, _) => Task.CompletedTask,
            });
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = engine,
                TestTitle = "deep link",
                CacheEnabled = false,
            }
        );

        var error = await Assert.ThrowsAsync<TestException>(() =>
            session.Screen.NavigateAsync("myapp://reset?token=SECRET#HASH")
        );

        Assert.Equal(("ACTION_FAILED", "navigation to myapp://reset failed"), (error.Code, error.Message));
        Assert.DoesNotMatch("SECRET|HASH|app\\.url|app\\.command", JsonSerializer.Serialize(session.StepRecords));
        session.Complete();
    }

    // Partial: the port's agent is built with the attempt, so there is no lazy read to observe; a context with no agent configured is made all the same,
    // and holds the attempt's own.
    [Fact]
    public async Task Partial_Reads_its_agent_on_first_use_not_when_the_context_is_made()
    {
        await using var windowed = await Windowed.StartAsync();

        Assert.Same(windowed.Session.Agent, windowed.Context.Agent);
    }

    [Fact]
    public async Task Has_no_screens_of_its_own_on_an_engine_that_declares_none()
    {
        var fake = new FakeScreensEngine();
        await using var session = await ScreenPinningSession.StartAsync(fake.Engine);
        var context = session.Context.Context!;

        Assert.Equal(("default", ScreenPinningSession.Target), (context.Name, context.Target));
        Assert.Same(session.Screen, context.Screen);
        Assert.IsNotType<WindowContext>(context, exactMatch: false);
        Assert.IsNotType<WindowScreen>(context.Screen, exactMatch: false);
    }
}
