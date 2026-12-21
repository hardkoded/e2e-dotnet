// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenPinning;

/// <summary>Upstream's <c>describe('the screen an operation names')</c> of <c>screen-pinning.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class TheScreenAnOperationNamesTests
{
    private static readonly FakeEngineBehavior Behavior = new()
    {
        Artifacts = true,
        Keyboard = true,
        Navigation = true,
        PointerActions = true,
    };

    /// <summary>Drives <c>Screen</c> and <c>App</c> through a locate, an action, an observation, a point action, a navigation, and a screenshot.</summary>
    private static async Task<IReadOnlyList<FakeOperation>> DriveScreenAndApp(FakeEngineBehavior behavior)
    {
        var fake = new FakeScreensEngine(behavior);
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        await session.Screen.NavigateAsync("/");
        await session.Screen.GetByRole("button").TapAsync();
        await session.Screen.TreeAsync();
        await session.Screen.TapAtAsync(new ScreenPoint(10, 10));
        await session.Screen.BackAsync();
        await session.Screen.ScreenshotAsync();
        return fake.Operations;
    }

    [Fact]
    public async Task Is_the_first_screen_for_every_screen_and_app_call_on_an_engine_that_declares_screens()
    {
        var operations = await DriveScreenAndApp(Behavior with { Screens = true });

        var methods = operations.Select(operation => operation.Method.Split('(')[0]).ToHashSet();
        Assert.Equal(
            new HashSet<string>
            {
                "session.open",
                "locate",
                "perform",
                "observe",
                "performAt",
                "session.back",
                "artifacts.screenshot",
            },
            methods
        );
        Assert.DoesNotContain(operations, operation => operation.Screen != OperationContext.FirstScreen);
        Assert.All(operations, operation => Assert.Equal(OperationOrigin.Test, operation.Origin));
    }

    [Fact]
    public async Task Is_none_on_an_engine_that_declares_no_screens_as_a_device_engine_does()
    {
        var operations = await DriveScreenAndApp(Behavior);

        Assert.True(operations.Count > 5);
        Assert.DoesNotContain(operations, operation => operation.Screen is not null);
    }

    [Fact]
    public async Task Is_none_for_the_agent_and_for_an_engine_fixture_which_go_to_the_active_screen()
    {
        var judge = new ScriptedModel(_ => ModelResponses.Judgment("holds", "the button is there"));
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Screens = true, Fixtures = true });
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle, judge);

        await session.Agent.AssertAsync("a Submit button is on the screen");
        var fromAgent = fake.Operations.Where(operation => operation.Origin == OperationOrigin.Agent).ToList();
        Assert.Contains("observe", fromAgent.Select(operation => operation.Method));
        Assert.DoesNotContain(fromAgent, operation => operation.Screen is not null);

        fake.Forget();
        var gadget = new FakeGadget(fake.FixtureContext!);
        await gadget.Frame().GetByRole("button").TapAsync();
        Assert.Equal(["locate", "perform(node-1,tap)"], fake.Operations.Select(operation => operation.Method));
        Assert.DoesNotContain(fake.Operations, operation => operation.Screen is not null);

        // The test's own screen, beside them, still names the first.
        fake.Forget();
        await session.Screen.GetByRole("button").TapAsync();
        Assert.Equal(
            [OperationContext.FirstScreen, OperationContext.FirstScreen],
            fake.Operations.Select(operation => operation.Screen)
        );
    }
}
