// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.Windows.E2ETests.Fixtures;
using SkiaSharp;

namespace DesktopTestbed.Windows.E2ETests.TestsWindows.SignIn;

/// <summary>
/// Upstream's <c>describe('sign-in form on Windows')</c> of <c>tests-windows/sign-in.e2e.ts</c>: the Windows Forms sign-in form, the same steps as
/// the AppKit suite through UI Automation.
/// </summary>
public sealed class SignInFormOnWindowsTests : TestbedTest
{
    [Test]
    public async Task Signs_in_with_every_control_set()
    {
        var ada = Credentials.User("ada");
        await Expect.That(Screen.GetByText("Not signed in")).ToBeVisibleAsync();
        await Screen.GetByRole("textbox", "Username").FillAsync(ada.Username);
        await Screen.GetByRole("textbox", "Password").FillAsync(ada.Password);
        await Screen.GetByRole("checkbox", "Remember me").CheckAsync();
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).ToBeCheckedAsync();
        await Screen.GetByRole("combobox", "Plan").SelectOptionAsync("Team");
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Team");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as ada on Team, remembered (password: 7 characters)");
    }

    [Test]
    public async Task Types_a_username_with_an_uppercase_letter_and_a_password_through_key_events()
    {
        await Screen.GetByRole("textbox", "Username").PressSequentiallyAsync("Ada");
        await Expect.That(Screen.GetByRole("textbox", "Username")).ToHaveValueAsync("Ada");
        await Screen.GetByRole("textbox", "Password").PressSequentiallyAsync("testing");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as Ada on Pro (password: 7 characters)");
    }

    [Test]
    public async Task Puts_the_keyboard_in_the_password_field_when_it_is_tapped()
    {
        await Screen.GetByRole("textbox", "Username").TapAsync();
        await Screen.GetByRole("textbox", "Password").TapAsync();
        await Expect.That(Screen.GetByRole("textbox", "Password")).ToBeFocusedAsync();
        // Upstream's desktop.keyboard.press: the window session presses a key into the focused control.
        await Session.PressAsync("x", CancellationToken.None);
        await Expect.That(Screen.GetByRole("textbox", "Username")).ToHaveValueAsync("");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as  on Pro (password: 1 characters)");
    }

    [Test]
    public async Task Reads_controls_by_test_id_and_refuses_an_empty_password()
    {
        await Screen.GetByTestId("username").FillAsync("grace");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("grace");
        await Screen.GetByTestId("username").ClearAsync();
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
        await Screen.GetByTestId("sign-in").TapAsync();
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Password is required");
    }

    [Test]
    [Ignore(
        "The WinApp engine brings the window forward for every key and has no background mode or physicalInput option (issue #3260)."
    )]
    public async Task Refuses_Control_A_with_the_app_in_the_background_and_sends_nothing()
    {
        var username = Screen.GetByRole("textbox", "Username");
        await username.FillAsync("grace");
        var refused = await RefusedAsync(() =>
            username.PressAsync("ControlOrMeta+a", new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(refused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("UNSUPPORTED_CAPABILITY"));
        Assert.That(refused.Message, Does.Contain("physicalInput"));
        await username.PressSequentiallyAsync("ada");
        await Expect.That(username).ToHaveValueAsync("adagrace");
    }

    [Test]
    public async Task Starts_every_test_from_a_fresh_launch()
    {
        Assert.That(Config.Target.Platform, Is.EqualTo("windows"));
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Pro");
        var windows = await Window.ListWindowsAsync();
        Assert.That(windows.Select(window => window.Title), Is.EqualTo(new[] { "Sign In" }));
    }

    [Test]
    public async Task Reads_the_form_as_disabled_while_a_dialog_is_open_over_it_and_taps_it_only_once_the_dialog_closes()
    {
        await Screen.GetByRole("button", "Confirm…").TapAsync();
        var signIn = Screen.GetByRole("button", "Sign in");
        await Expect.That(signIn).ToBeDisabledAsync();
        var refused = await RefusedAsync(() =>
            signIn.TapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(refused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(refused.Message, Does.Contain("a dialog is open over it"));
        // A box that already shows the state asked for is left alone, with no wait.
        await Screen
            .GetByRole("checkbox", "Remember me")
            .UncheckAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) });
        // The tap waits while the dialog is open, and goes once it closes.
        var tap = signIn.TapAsync();
        await Task.Delay(500);
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        // The port has no screen per window: the dialog shows on the same screen, nested in the form's window.
        await Screen.GetByRole("dialog", "Confirm").GetByRole("button", "OK").TapAsync();
        await tap;
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Password is required");
    }

    [Test]
    public async Task Takes_a_screenshot_of_the_window_with_the_password_field_painted_over()
    {
        var password = Screen.GetByRole("textbox", "Password");
        await Screen.GetByRole("textbox", "Username").FillAsync("ada");
        await password.FillAsync(Credentials.User("ada").Password);
        var field = await password.BoundingBoxAsync();
        var beside = await Screen.GetByRole("textbox", "Username").BoundingBoxAsync();
        Assert.That(field, Is.Not.Null);
        Assert.That(beside, Is.Not.Null);
        var file = await App.ScreenshotAsync("filled");
        // Windows measures boxes and captures in the same physical pixels.
        using var image = SKBitmap.Decode(file);
        Assert.That(BlackShare(image, field!), Is.EqualTo(1));
        Assert.That(BlackShare(image, beside!), Is.LessThan(0.5));
    }

    /// <summary>The share of opaque black pixels inside a box, a pixel in from each edge so rounding never reaches outside it.</summary>
    private static double BlackShare(SKBitmap image, E2E.Engine.BoundingBox box)
    {
        var black = 0;
        var total = 0;
        for (var row = (int)Math.Ceiling(box.Y) + 1; row < (int)Math.Floor(box.Y + box.Height) - 1; row++)
        {
            for (var column = (int)Math.Ceiling(box.X) + 1; column < (int)Math.Floor(box.X + box.Width) - 1; column++)
            {
                var pixel = image.GetPixel(column, row);
                total++;
                if (pixel is { Red: 0, Green: 0, Blue: 0, Alpha: 255 })
                {
                    black++;
                }
            }
        }

        return total == 0 ? 0 : (double)black / total;
    }
}
