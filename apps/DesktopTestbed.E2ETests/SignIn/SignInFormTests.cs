// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.E2ETests.Fixtures;
using SkiaSharp;

namespace DesktopTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('sign-in form')</c> of <c>tests/sign-in.e2e.ts</c>.</summary>
public sealed class SignInFormTests : TestbedTest
{
    [SetUp]
    public Task OpenTheForm() => App.OpenAsync();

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
    public async Task Selects_an_option_of_a_pop_up_whose_menu_a_tap_already_opened()
    {
        var plan = Screen.GetByRole("combobox", "Plan");
        await plan.TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Team")).ToBeVisibleAsync();
        // The open menu is the list: a press to open it again would close it.
        await plan.SelectOptionAsync("Team");
        await Expect.That(plan).ToHaveValueAsync("Team");
        await Expect.That(Screen.GetByRole("menuitem", "Team")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Closes_a_pop_up_menu_a_tap_opened_when_the_select_asks_for_the_option_it_already_shows()
    {
        var plan = Screen.GetByRole("combobox", "Plan");
        await plan.TapAsync();
        await Expect.That(Screen.GetByRole("menuitem", "Pro")).ToBeVisibleAsync();
        await plan.SelectOptionAsync("Pro");
        await Expect.That(plan).ToHaveValueAsync("Pro");
        await Expect.That(Screen.GetByRole("menuitem", "Pro")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Refuses_a_disabled_option_of_a_pop_up_as_disabled_and_closes_its_menu()
    {
        var plan = Screen.GetByRole("combobox", "Plan");
        var refused = await RefusedAsync(() =>
            plan.SelectOptionAsync("Legacy", new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(refused.ToString(), Does.Match("option \"Legacy\" is disabled"));
        await Expect.That(plan).ToHaveValueAsync("Pro");
        await Expect.That(Screen.GetByRole("menuitem", "Legacy")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Chooses_the_enabled_one_of_two_pop_up_options_of_one_title()
    {
        // The Plan menu holds a disabled Enterprise before an enabled one.
        var plan = Screen.GetByRole("combobox", "Plan");
        await plan.SelectOptionAsync("Enterprise");
        await Expect.That(plan).ToHaveValueAsync("Enterprise");
    }

    [Test]
    public async Task Types_a_username_with_an_uppercase_letter_and_a_password_through_key_events()
    {
        // Typing goes key by key, as a person types: a capital takes its key with Shift, and a password field takes keystrokes.
        await Screen.GetByRole("textbox", "Username").PressSequentiallyAsync("Ada");
        await Expect.That(Screen.GetByRole("textbox", "Username")).ToHaveValueAsync("Ada");
        await Screen.GetByRole("textbox", "Password").PressSequentiallyAsync("testing");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as Ada on Pro (password: 7 characters)");
    }

    [Test]
    public async Task Refuses_a_shortcut_whose_menu_item_is_disabled_in_the_background_and_sends_one_that_is_enabled()
    {
        // A headed or physical-input run brings the app forward, where Format › Mark is enabled.
        if (Frontmost.Bundle() == Frontmost.TestbedApp)
        {
            Assert.Ignore("the app is in front");
        }

        // Format › Mark needs a key window, which an app in the background has none of: AppKit would drop its key.
        var refused = await RefusedAsync(() => DesktopContext.Keyboard.PressAsync("Meta+b"));
        Assert.That(refused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(refused.Message, Does.Contain("\"Format › Mark\" is disabled"));
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        await DesktopContext.Keyboard.PressAsync("Meta+j");
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Stamped");
    }

    [Test]
    public async Task Selects_cuts_copies_and_pastes_text_in_the_background_off_the_system_clipboard()
    {
        // A headed or physical-input run brings the app forward, where these keys go through the app's own menus.
        if (Frontmost.Bundle() == Frontmost.TestbedApp)
        {
            Assert.Ignore("the app is in front");
        }

        var front = Frontmost.Bundle();
        var clipboard = Pasteboard.Text();
        var username = Screen.GetByRole("textbox", "Username");
        var password = Screen.GetByRole("textbox", "Password");
        // Nothing was copied in this test yet: a Paste reads no clipboard, and sends nothing.
        await username.FillAsync("Ada");
        var nothingCopied = await RefusedAsync(() => username.PressAsync("ControlOrMeta+v"));
        Assert.That(nothingCopied, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(nothingCopied.Message, Does.Contain("nothing was copied"));
        await username.PressAsync("ControlOrMeta+a");
        await username.PressAsync("ControlOrMeta+x");
        await Expect.That(username).ToHaveValueAsync("");
        await username.PressAsync("ControlOrMeta+v");
        await username.PressAsync("ControlOrMeta+v");
        await Expect.That(username).ToHaveValueAsync("AdaAda");
        // A paste as long as the selection it replaces leaves the length alone: the caret confirms it.
        await username.PressAsync("ControlOrMeta+a");
        await username.PressAsync("ControlOrMeta+c");
        await username.PressAsync("ControlOrMeta+v");
        await Expect.That(username).ToHaveValueAsync("AdaAda");
        // A password field takes no paste through accessibility, and never gives its text to be copied.
        var pasteRefused = await RefusedAsync(() => password.PressAsync("ControlOrMeta+v"));
        Assert.That(pasteRefused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(pasteRefused.Message, Does.Contain("password field"));
        await password.FillAsync("testing");
        await password.PressAsync("ControlOrMeta+a");
        var copyRefused = await RefusedAsync(() => password.PressAsync("ControlOrMeta+c"));
        Assert.That(copyRefused, Is.InstanceOf<E2EException>().With.Property("Code").EqualTo("ACTION_FAILED"));
        Assert.That(copyRefused.Message, Does.Contain("password field"));
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect
            .That(Screen.GetByTestId("status"))
            .ToHaveTextAsync("Signed in as AdaAda on Pro (password: 7 characters)");
        Assert.That(Frontmost.Bundle(), Is.EqualTo(front));
        // Compared as a boolean, so a failure never prints the clipboard, which can hold a password.
        Assert.That(Pasteboard.Text() == clipboard, Is.True);
    }

    [Test]
    public async Task Puts_the_keyboard_in_the_password_field_when_it_is_tapped()
    {
        // AppKit's password field offers a confirm action too: a tap must focus it, so the keys after it go there.
        await Screen.GetByRole("textbox", "Username").TapAsync();
        await Screen.GetByRole("textbox", "Password").TapAsync();
        await Expect.That(Screen.GetByRole("textbox", "Password")).ToBeFocusedAsync();
        await DesktopContext.Keyboard.PressAsync("x");
        await Expect.That(Screen.GetByRole("textbox", "Username")).ToHaveValueAsync("");
        // The key reached the password field: signing in counts one character there.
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
    public async Task Starts_every_test_from_a_fresh_launch()
    {
        Assert.That(DesktopContext.Platform, Is.EqualTo("macos"));
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("");
        await Expect.That(Screen.GetByRole("checkbox", "Remember me")).Not.ToBeCheckedAsync();
        await Expect.That(Screen.GetByRole("combobox", "Plan")).ToHaveValueAsync("Pro");
        var windows = await DesktopContext.ScreensAsync();
        var titles = new List<string>();
        foreach (var window in windows)
        {
            titles.Add(await window.TitleAsync());
        }

        Assert.That(titles, Is.EqualTo(new[] { "Sign In" }));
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
        var file = await Screen.ScreenshotAsync("filled");
        // The window is 420 points wide: the capture's width over that is its scale.
        using var image = SKBitmap.Decode(file);
        var scale = image.Width / 420.0;
        // The password field's own box is painted black, and the username field beside it keeps its pixels.
        Assert.That(BlackShare(image, field!, scale), Is.EqualTo(1));
        Assert.That(BlackShare(image, beside!, scale), Is.LessThan(0.5));
    }

    /// <summary>The share of opaque black pixels inside a box given in window points, a pixel in from each edge so rounding never reaches outside it.</summary>
    private static double BlackShare(SKBitmap image, E2E.Engine.BoundingBox box, double scale)
    {
        var left = (int)Math.Ceiling(box.X * scale) + 1;
        var top = (int)Math.Ceiling(box.Y * scale) + 1;
        var right = (int)Math.Floor((box.X + box.Width) * scale) - 1;
        var bottom = (int)Math.Floor((box.Y + box.Height) * scale) - 1;
        var black = 0;
        var total = 0;
        for (var row = top; row < bottom; row++)
        {
            for (var column = left; column < right; column++)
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
