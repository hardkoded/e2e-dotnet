// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.ScreenMembers.ScreenMembersSupport;

namespace E2E.Electron.Tests.ScreenMembers;

/// <summary>Ported from <c>describe('a screen of an app that is not running')</c> in upstream's <c>packages/electron/tests/unit/screen-members.test.ts</c>.</summary>
public sealed class AScreenOfAnAppThatIsNotRunningTests
{
    private static async Task Fails(Func<Task> call, string pattern)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(call);
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Matches(pattern, error.Message);
    }

    [Fact]
    public async Task Fails_url_evaluate_and_reload_with_INVALID_STATE_on_screen_and_on_a_window_by_id()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        await Fails(() => HandleScreens(surface).Url!(Call(OperationContext.FirstScreen)), "the app is not running");
        await Fails(
            () => Members(surface, OperationContext.FirstScreen).EvaluateAsync("() => 1"),
            "the app is not running"
        );
        await Fails(() => Members(surface, OperationContext.FirstScreen).ReloadAsync(), "the app is not running");
        await Fails(() => HandleScreens(surface).Url!(Call("1")), "the app is not running");
        await Fails(() => Members(surface, "1").EvaluateAsync("() => 1"), "the app is not running");
    }

    [Fact]
    public async Task Fails_focus_and_close_the_same_way_and_input_with_INVALID_STATE()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var notRunning = Assert.ThrowsAny<E2EException>(() => surface.ScreenWindow(OperationContext.FirstScreen));
        Assert.Equal("INVALID_STATE", notRunning.Code);
        Assert.Matches("the app is not running", notRunning.Message);
        Assert.Equal("INVALID_STATE", Assert.ThrowsAny<E2EException>(() => surface.ScreenWindow("1")).Code);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            surface.PressKeyAsync("Enter", Operation(OperationContext.FirstScreen))
        );
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Matches("the app is not running", refused.Message);
    }

    [Fact]
    public async Task Declares_the_navigation_timeout_budget_for_screen_reload()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var declared = new List<EngineStepBudget>();
        var members = ElectronScreenMembers.Create(
            surface,
            TestSteps.Screen(),
            new TestSteps(
                TimeSpan.FromMilliseconds(1000),
                screenId: OperationContext.FirstScreen,
                declared: (name, budget) =>
                {
                    if (name == "screen.reload")
                    {
                        declared.Add(budget!);
                    }
                }
            )
        );
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => members.ReloadAsync());
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Equal([EngineStepBudget.Navigation], declared);
    }
}
