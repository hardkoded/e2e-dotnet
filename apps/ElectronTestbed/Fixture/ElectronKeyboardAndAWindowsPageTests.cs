// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('context.keyboard and a window\'s page')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronKeyboardAndAWindowsPageTests : TestbedTest
{
    private const string LastMove = "() => globalThis.lastMove";

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await App.OpenAsync();
    }

    [Fact]
    public async Task Types_and_presses_into_whatever_holds_focus_with_a_held_modifier()
    {
        var username = Screen.GetByRole("textbox", "Username");
        await username.FocusAsync();
        await ElectronContext.Keyboard.TypeAsync("ada", TimeSpan.FromMilliseconds(5));
        await Expect.That(username).ToHaveValueAsync("ada");
        await ElectronContext.Keyboard.DownAsync("Shift");
        await ElectronContext.Keyboard.PressAsync("ArrowLeft");
        await ElectronContext.Keyboard.UpAsync("Shift");
        await ElectronContext.Keyboard.PressAsync("Backspace");
        await Expect.That(username).ToHaveValueAsync("ad");
        await ElectronContext.Keyboard.PressAsync("ControlOrMeta+A");
        await ElectronContext.Keyboard.InsertTextAsync("grace");
        await Expect.That(username).ToHaveValueAsync("grace");
        // A chord with a modifier the test holds leaves it held: the next arrow still selects.
        await username.FillAsync("ada");
        await ElectronContext.Keyboard.DownAsync("Shift");
        await ElectronContext.Keyboard.PressAsync("Shift+ArrowLeft");
        await ElectronContext.Keyboard.PressAsync("ArrowLeft");
        await ElectronContext.Keyboard.UpAsync("Shift");
        await ElectronContext.Keyboard.PressAsync("Backspace");
        await Expect.That(username).ToHaveValueAsync("a");
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (await RefusedAsync(() => ElectronContext.Keyboard.DownAsync("NoSuchKey"))).Code
        );
        Assert.Equal(
            "POLICY_DENIED",
            (await RefusedAsync(() => ElectronContext.Keyboard.TypeAsync(Credentials.User("ada").Password))).Code
        );
    }

    [Fact]
    public async Task Carries_held_keys_and_mouse_buttons_across_windows_and_releases_them_on_up_or_window_close()
    {
        var first = ScreenContext.Screen;
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        static Task WatchPointer(WindowScreen window) =>
            window
                .Members<ElectronScreenMembers>()
                .EvaluateAsync(
                    """
                    () => {
                      globalThis.addEventListener('mousemove', (event) => {
                        globalThis.lastMove = [event.buttons, event.shiftKey];
                      });
                      globalThis.addEventListener('wheel', (event) => {
                        globalThis.lastWheel = [event.buttons, event.shiftKey];
                      });
                    }
                    """
                );
        await WatchPointer(first);
        await WatchPointer(settings);

        await first.ActivateAsync();
        await ElectronContext.Mouse.MoveAsync(400, 20);
        await ElectronContext.Mouse.DownAsync();
        var username = Screen.GetByRole("textbox", "Username");
        await username.FocusAsync();
        await ElectronContext.Keyboard.TypeAsync("abc");
        await ElectronContext.Keyboard.DownAsync("Shift");

        await settings.ActivateAsync();
        await ElectronContext.Mouse.MoveAsync(40, 20);
        await ElectronContext.Mouse.WheelAsync(0, 30);
        await Expect
            .Poll(async () =>
                Json(
                    await settings
                        .Members<ElectronScreenMembers>()
                        .EvaluateAsync("() => [globalThis.lastMove, globalThis.lastWheel]")
                )
            )
            .ToBeAsync("[[1,true],[1,true]]");
        await ElectronContext.Keyboard.UpAsync("Shift");
        await ElectronContext.Mouse.UpAsync();

        await first.ActivateAsync();
        await ElectronContext.Keyboard.PressAsync("ArrowLeft");
        await ElectronContext.Keyboard.PressAsync("Backspace");
        await ElectronContext.Mouse.MoveAsync(420, 20);
        await Expect.That(username).ToHaveValueAsync("ac");
        Assert.Equal("[0,false]", Json(await first.Members<ElectronScreenMembers>().EvaluateAsync(LastMove)));

        await settings.ActivateAsync();
        await ElectronContext.Keyboard.DownAsync("Shift");
        await ElectronContext.Mouse.DownAsync();
        await settings.CloseAsync();
        await ElectronContext.Mouse.MoveAsync(430, 20);
        Assert.Equal("[0,false]", Json(await first.Members<ElectronScreenMembers>().EvaluateAsync(LastMove)));

        // Presses queued behind delayed typing on a window that closes before they run reject without leaving input held.
        var reopened = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        var slowTyping = RefusedAsync(() =>
            ElectronContext.Keyboard.TypeAsync("abcdefghij", TimeSpan.FromMilliseconds(120))
        );
        var queuedShift = RefusedAsync(() => ElectronContext.Keyboard.DownAsync("Shift"));
        var queuedMouse = RefusedAsync(() => ElectronContext.Mouse.DownAsync());
        await Task.Delay(40);
        await reopened.CloseAsync();
        Assert.NotNull(await slowTyping);
        Assert.NotNull(await queuedShift);
        Assert.NotNull(await queuedMouse);
        await ElectronContext.Mouse.MoveAsync(440, 20);
        Assert.Equal("[0,false]", Json(await first.Members<ElectronScreenMembers>().EvaluateAsync(LastMove)));

        // Releases queued on a closing window reject and still release, as one keyboard and mouse would.
        var closingForUp = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await first.ActivateAsync();
        await ElectronContext.Keyboard.DownAsync("Shift");
        await ElectronContext.Mouse.DownAsync();
        await closingForUp.ActivateAsync();
        var slowTypingForUp = RefusedAsync(() =>
            ElectronContext.Keyboard.TypeAsync("abcdefghij", TimeSpan.FromMilliseconds(120))
        );
        var rejectedShiftUp = RefusedAsync(() => ElectronContext.Keyboard.UpAsync("Shift"));
        var rejectedMouseUp = RefusedAsync(() => ElectronContext.Mouse.UpAsync());
        await Task.Delay(40);
        await closingForUp.CloseAsync();
        Assert.NotNull(await slowTypingForUp);
        Assert.NotNull(await rejectedShiftUp);
        Assert.NotNull(await rejectedMouseUp);
        await ElectronContext.Mouse.MoveAsync(450, 20);
        Assert.Equal("[0,false]", Json(await first.Members<ElectronScreenMembers>().EvaluateAsync(LastMove)));

        // If the window that held input also closes before a pending release on another window rejects, nothing revives.
        var holder = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await first.ActivateAsync();
        var releaser = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await holder.ActivateAsync();
        await ElectronContext.Keyboard.DownAsync("Shift");
        await ElectronContext.Mouse.DownAsync();
        await releaser.ActivateAsync();
        var slowReleaser = RefusedAsync(() =>
            ElectronContext.Keyboard.TypeAsync("abcdefghij", TimeSpan.FromMilliseconds(120))
        );
        var doomedShiftUp = RefusedAsync(() => ElectronContext.Keyboard.UpAsync("Shift"));
        var doomedMouseUp = RefusedAsync(() => ElectronContext.Mouse.UpAsync());
        await Task.Delay(40);
        await holder.CloseAsync();
        await releaser.CloseAsync();
        await Task.WhenAll(slowReleaser, doomedShiftUp, doomedMouseUp);
        await first.ActivateAsync();
        await ElectronContext.Mouse.MoveAsync(460, 20);
        Assert.Equal("[0,false]", Json(await first.Members<ElectronScreenMembers>().EvaluateAsync(LastMove)));
    }

    [Fact]
    public async Task Runs_code_in_the_active_windows_page_with_its_argument_and_its_own_error()
    {
        var window = await ActiveScreenAsync();
        Assert.True(await window.IsActiveAsync());
        Assert.Equal(
            Json("Sign In"),
            Json(await window.Members<ElectronScreenMembers>().EvaluateAsync("() => document.title"))
        );
        Assert.Equal(
            Json("password"),
            Json(
                await window
                    .Members<ElectronScreenMembers>()
                    .EvaluateAsync("(name) => document.querySelector(`[name=${name}]`)?.type", "password")
            )
        );
        Assert.Equal(
            """{"nested":[1,2]}""",
            Json(
                await window
                    .Members<ElectronScreenMembers>()
                    .EvaluateAsync("async () => await Promise.resolve({ nested: [1, 2] })")
            )
        );
        var thrown = await RefusedAsync(() =>
            window.Members<ElectronScreenMembers>().EvaluateAsync("() => { throw new Error('from the page'); }")
        );
        Assert.Equal("EVALUATE_FAILED", thrown.Code);
        Assert.Contains("from the page", thrown.Message, StringComparison.Ordinal);
        Assert.Equal(
            "POLICY_DENIED",
            (
                await RefusedAsync(() =>
                    window
                        .Members<ElectronScreenMembers>()
                        .EvaluateAsync(
                            "(held) => held",
                            new Dictionary<string, object?>
                            {
                                ["nested"] = new object[] { Credentials.User("ada").Password },
                            }
                        )
                )
            ).Code
        );
        // An argument JSON would change (Infinity becomes null) is refused rather than sent changed.
        Assert.Equal(
            "INVALID_ARGUMENT",
            (
                await RefusedAsync(() =>
                    window
                        .Members<ElectronScreenMembers>()
                        .EvaluateAsync(
                            "(held) => held",
                            new Dictionary<string, object?> { ["v"] = double.PositiveInfinity }
                        )
                )
            ).Code
        );
        // What comes back is plain data, as from the main process: a bigint as its digits, a function left out.
        Assert.Equal(
            """{"big":"10","kept":"yes"}""",
            Json(
                await window
                    .Members<ElectronScreenMembers>()
                    .EvaluateAsync("() => ({ big: 10n, run: () => 1, kept: 'yes' })")
            )
        );
        // The new document is there when reload() resolves: what the old one held is gone, with no wait.
        await window.Members<ElectronScreenMembers>().EvaluateAsync("() => { globalThis.marked = true; }");
        await window.Members<ElectronScreenMembers>().ReloadAsync();
        Assert.Equal(
            "null",
            Json(await window.Members<ElectronScreenMembers>().EvaluateAsync("() => globalThis.marked ?? null"))
        );
        Assert.Equal(
            Json("complete"),
            Json(await window.Members<ElectronScreenMembers>().EvaluateAsync("() => document.readyState"))
        );
    }

    [Fact]
    public async Task Moves_presses_and_scrolls_with_the_mouse_where_the_test_points_it()
    {
        var box = await Screen.GetByRole("button", "Add one").BoundingBoxAsync()
            ?? throw new InvalidOperationException("the button has no box");
        await ElectronContext.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        await ElectronContext.Mouse.DownAsync();
        await ElectronContext.Mouse.UpAsync();
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("1");
        // A right press is no click.
        await ElectronContext.Mouse.DownAsync(MouseButton.Right);
        await ElectronContext.Mouse.UpAsync(MouseButton.Right);
        await Expect.That(Screen.GetByTestId("count")).ToHaveTextAsync("1");
        async Task<double> Scrolled() =>
            System.Text.Json.JsonSerializer.Deserialize<double>(
                Json(
                    await (await ActiveScreenAsync())
                        .Members<ElectronScreenMembers>()
                        .EvaluateAsync("() => globalThis.scrollY")
                )
            );
        var before = await Scrolled();
        await ElectronContext.Mouse.WheelAsync(0, 200);
        await Expect.Poll(Scrolled).ToSatisfyAsync(scrollY => scrollY > before, "greater than " + before);
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(() => ElectronContext.Mouse.MoveAsync(double.NaN, 0))).Code
        );
        Assert.Equal(
            "INVALID_ARGUMENT",
            (await RefusedAsync(() => ElectronContext.Mouse.DownAsync((MouseButton)99))).Code
        );
    }
}
