// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenPinning;

/// <summary>Upstream's <c>describe('screen.keyboard')</c> of <c>screen-pinning.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class ScreenKeyboardTests
{
    [Fact]
    public async Task Types_and_presses_on_the_screen_it_belongs_to_each_as_a_step()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Screens = true, Keyboard = true });
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        var id = fake.Windows!.Add("Popup");
        var popup = (await session.Windows().ScreensAsync())[1];
        fake.Forget();

        await session.Screen.Keyboard.TypeAsync("abc");
        await session.Screen.Keyboard.PressAsync("Shift+Tab");
        await popup.Keyboard.TypeAsync("xy");
        await popup.Keyboard.PressAsync("Enter");

        Assert.Equal(
            [
                new FakeCall("keyboard", "type", "abc", false),
                new FakeCall("keyboard", "press", "Shift+Tab"),
                new FakeCall("keyboard", "type", "xy", false),
                new FakeCall("keyboard", "press", "Enter"),
            ],
            fake.CallsOf("keyboard")
        );
        Assert.Equal(
            [
                ("keyboard.type", OperationContext.FirstScreen),
                ("keyboard.press", OperationContext.FirstScreen),
                ("keyboard.type", id),
                ("keyboard.press", id),
            ],
            fake.Operations.Select(operation => (operation.Method, operation.Screen))
        );
        Assert.Equal(
            [
                ("keyboard.type", "3 chars", StepStatus.Passed),
                ("keyboard.press", "Shift+Tab", StepStatus.Passed),
                ("keyboard.type", "2 chars", StepStatus.Passed),
                ("keyboard.press", "Enter", StepStatus.Passed),
            ],
            session.StepRecords.Where(step => step.Api.StartsWith("keyboard.", StringComparison.Ordinal))
                .Select(step => (step.Api, step.Label, step.Status))
        );
    }

    // Partial: upstream's locator has a `keyboard` getter that throws; the port's `Locator` is no `Screen` and has none, so there is nothing to call.
    [Fact]
    public void Partial_Is_not_on_a_locator_whose_keys_would_go_to_whatever_holds_focus_and_not_to_its_element()
    {
        Assert.Null(typeof(Locator).GetProperty(nameof(Screen.Keyboard)));
    }

    [Fact]
    public async Task Names_no_screen_on_an_engine_that_declares_none()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Keyboard = true });
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);

        await session.Screen.Keyboard.TypeAsync("abc");
        await session.Screen.Keyboard.PressAsync("Enter");

        Assert.Equal(["keyboard.type", "keyboard.press"], fake.Operations.Select(operation => operation.Method));
        Assert.DoesNotContain(fake.Operations, operation => operation.Screen is not null);
    }

    // Partial: upstream also hands `keyboard.type` a Secret and a value that is no string; the port's parameter is a `string`, so only the options are checked.
    [Fact]
    public async Task Partial_Refuses_an_unknown_option_before_any_step_or_engine_call()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Keyboard = true });
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        var keyboard = session.Screen.Keyboard;

        var typed = await Assert.ThrowsAnyAsync<Exception>(() =>
            keyboard.TypeAsync("abc", new ActionOptions { Timeout = TimeSpan.FromMilliseconds(-5) })
        );
        var pressed = await Assert.ThrowsAnyAsync<Exception>(() =>
            keyboard.PressAsync("Enter", new ActionOptions { Timeout = TimeSpan.FromMilliseconds(-5) })
        );

        Assert.All([typed, pressed], error => Assert.Equal("INVALID_ARGUMENT", Assert.IsType<TestException>(error).Code));
        Assert.Empty(session.StepRecords);
        Assert.Empty(fake.Operations);
    }

    [Fact]
    public async Task Refuses_a_key_that_is_none_and_typing_on_an_engine_that_declares_no_keyboard()
    {
        var withKeyboard = new FakeScreensEngine(new FakeEngineBehavior { Keyboard = true });
        await using var typing = await ScreenPinningSession.StartAsync(withKeyboard.Handle);
        Assert.NotNull(await ScreenPinningSession.FailureAsync(() => typing.Screen.Keyboard.PressAsync("NoSuchKey")));
        var last = typing.StepRecords[^1];
        Assert.Equal(("keyboard.press", StepStatus.Failed), (last.Api, last.Status));

        var fake = new FakeScreensEngine();
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        var type = await Assert.ThrowsAsync<EngineException>(() => session.Screen.Keyboard.TypeAsync("abc"));
        var press = await Assert.ThrowsAsync<EngineException>(() => session.Screen.Keyboard.PressAsync("Enter"));
        Assert.All(
            [type, press],
            error =>
            {
                Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
                Assert.Contains("its engine declares no keyboard", error.Message, StringComparison.Ordinal);
            }
        );
        Assert.Empty(fake.Operations);
    }

    // Partial: upstream's `dismiss` exists only where the engine declares it; C# has no optional member, so `CanDismiss` says where it does.
    [Fact]
    public async Task Partial_Has_dismiss_only_where_the_engine_declares_it()
    {
        var plain = new FakeScreensEngine(new FakeEngineBehavior { Keyboard = true });
        await using var plainSession = await ScreenPinningSession.StartAsync(plain.Handle);
        Assert.False(plainSession.Screen.Keyboard.CanDismiss);
        var none = new FakeScreensEngine();
        await using var noneSession = await ScreenPinningSession.StartAsync(none.Handle);
        Assert.False(noneSession.Screen.Keyboard.CanDismiss);
        var refused = await Assert.ThrowsAsync<EngineException>(() => plainSession.Screen.Keyboard.DismissAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);

        var fake = new FakeScreensEngine(new FakeEngineBehavior { Keyboard = true, DismissibleKeyboard = true });
        await using var session = await ScreenPinningSession.StartAsync(fake.Handle);
        Assert.True(session.Screen.Keyboard.CanDismiss);
        await session.Screen.Keyboard.DismissAsync();
        Assert.Equal(["keyboard.dismiss"], fake.Operations.Select(operation => operation.Method));
        var step = session.StepRecords[0];
        Assert.Equal(("keyboard.dismiss", StepStatus.Passed), (step.Api, step.Status));
        var unknown = await Assert.ThrowsAsync<TestException>(() =>
            session.Screen.Keyboard.DismissAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(-5) })
        );
        Assert.Equal("INVALID_ARGUMENT", unknown.Code);
    }
}
