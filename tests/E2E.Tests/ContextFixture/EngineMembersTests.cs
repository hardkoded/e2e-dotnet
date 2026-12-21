// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('engine members')</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class EngineMembersTests
{
    [Fact]
    public async Task Adds_the_context_members_to_the_context_and_the_screen_members_to_each_screen_over_its_own_id()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var (fake, context) = (windowed.Fake, windowed.Context);
        var id = windowed.Windows.Add("Popup");

        Assert.Equal("pong", await context.Members<FakeContextMembers>().PingAsync());
        var screens = await context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        Assert.Equal(OperationContext.FirstScreen, await first.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.Equal(id, await popup.Members<FakeScreenMembers>().WhoAmIAsync());

        Assert.Equal(["ping", $"whoami:{OperationContext.FirstScreen}", $"whoami:{id}"], fake.ExtensionCalls);
        Assert.Equal(["context.ping:passed", "screen.whoami:passed", "screen.whoami:passed"], windowed.Apis());
        // The core members are still there beside them.
        Assert.Equal("Popup", await popup.TitleAsync());
    }

    [Fact]
    public async Task Bounds_an_open_even_if_the_handle_ignores_its_signal()
    {
        var engine = EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "reader",
                Version = "1.0.0",
                Platform = "reader",
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Session = new EngineSessionSpec { OpenApp = (_, _) => new TaskCompletionSource().Task },
            }
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                TestTitle = "engine members",
                CacheEnabled = false,
            }
        );

        var error = await Assert.ThrowsAsync<TestException>(() =>
            session.App.OpenAsync(new AppOpenOptions { Timeout = TimeSpan.FromMilliseconds(25) })
        );

        Assert.Equal("ACTION_FAILED", error.Code);
        session.Complete();
    }

    [Fact]
    public async Task Gives_the_screen_fixture_its_window_and_engine_members_without_the_context_being_read()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Members = true });
        var screen = (WindowScreen)windowed.Session.Screen;

        Assert.Equal(OperationContext.FirstScreen, await screen.Members<FakeScreenMembers>().WhoAmIAsync());
        Assert.False(await screen.IsClosedAsync());
        Assert.Equal([$"whoami:{OperationContext.FirstScreen}"], windowed.Fake.ExtensionCalls);
    }

    [Fact]
    public async Task Gives_each_screen_the_keyboard_the_engine_builds_from_cores_over_that_screens_id()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { KeyboardExtension = true, Keyboard = true }
        );
        var (fake, context) = (windowed.Fake, windowed.Context);
        var id = windowed.Windows.Add("Popup");

        var screens = await context.ScreensAsync();
        var (first, popup) = (screens[0], screens[1]);
        await ((FakeDownKeyboard)first.Keyboard).DownAsync("Shift");
        await ((FakeDownKeyboard)popup.Keyboard).DownAsync("Alt");
        await popup.Keyboard.PressAsync("Enter");
        Assert.Same(first.Keyboard, first.Keyboard);
        Assert.Equal([$"down:Shift:{OperationContext.FirstScreen}", $"down:Alt:{id}"], fake.ExtensionCalls);
        Assert.Equal(
            ["screen.keyboard.down:passed", "screen.keyboard.down:passed", "keyboard.press:passed"],
            windowed.Apis()
        );
    }

    // Partial: upstream also returns an unknown hook (`typo: true`) and expects ENGINE_FAILURE ("typo is no hook"); a C# EngineExtension
    // is a record whose hooks are typed properties, so an unknown hook cannot be written. Only the keyboard hook that returns no keyboard remains.
    [Fact]
    public async Task Partial_Refuses_malformed_or_unknown_extension_hooks()
    {
        await using var windowed = await Windowed.StartAsync(
            new FakeEngineBehavior { Extend = _ => new EngineExtension { Keyboard = (_, _, _) => null! } }
        );

        var refused = Assert.Throws<ConfigurationException>(() => windowed.Session.Screen.Keyboard);

        Assert.Equal("INVALID_CONFIG", refused.Code);
        Assert.Contains("Extend().Keyboard must return a keyboard", refused.Message, StringComparison.Ordinal);
    }
}
