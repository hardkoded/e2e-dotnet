// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;
using E2E.Engine;

namespace BidiTestbed.E2ETests.SpaAndSession;

/// <summary>Upstream's <c>describe('SPA history, reload state, dialogs, sessions, and Shadow password masking')</c> of <c>apps/bidi-testbed/tests/spa-and-session.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class SpaHistoryReloadStateDialogsSessionsAndShadowPasswordMaskingTests : TestbedTest
{
    private sealed record Size(int Width, int Height);

    // Upstream's readMaskRedPixels.
    private static int ReadMaskRedPixels(string filePath)
    {
        var png = PngPixels.Read(filePath);
        var redCount = 0;
        for (var i = 0; i < png.Width * png.Height * 4; i += 4)
        {
            if (png.Data[i] > 200 && png.Data[i + 1] < 80 && png.Data[i + 2] < 80)
            {
                redCount += 1;
            }
        }

        return redCount;
    }

    [Fact]
    public async Task Traverses_SPA_pushState_replaceState_and_hashchange_history_with_back_and_forward()
    {
        await App.OpenAsync("/spa-and-session");
        var view = Screen.GetByRole("status", "SPA view");
        var popCount = Screen.GetByRole("status", "Popstate count");

        // Forward with no next history entry fails cleanly on both Chromium and Firefox.
        var noForward = await RefusedAsync(() => BidiContext.ForwardAsync(TimeSpan.FromMilliseconds(1000)));
        Assert.Equal("ACTION_FAILED", noForward.Code);
        await Screen.GetByRole("button", "Go view 1").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/view-1\z"));
        await Expect.That(view).ToHaveTextAsync("view-1");

        await Screen.GetByRole("button", "Go view 2").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/view-2\z"));
        await Expect.That(view).ToHaveTextAsync("view-2");

        await BidiContext.BackAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/view-1\z"));
        await Expect.That(view).ToHaveTextAsync("view-1");
        await Expect.That(popCount).ToHaveTextAsync("1");

        await BidiContext.ForwardAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/view-2\z"));
        await Expect.That(view).ToHaveTextAsync("view-2");
        await Expect.That(popCount).ToHaveTextAsync("2");

        // replaceState replaces current entry; back goes to view-1.
        await Screen.GetByRole("button", "Replace view").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/replaced\z"));
        await BidiContext.BackAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/spa-and-session/view-1\z"));

        // Hash-only navigation back & forward.
        await Screen.GetByRole("link", "Hash alpha").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"#section-alpha\z"));
        await Screen.GetByRole("link", "Hash beta").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"#section-beta\z"));
        await BidiContext.BackAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"#section-alpha\z"));
        await BidiContext.ForwardAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"#section-beta\z"));
    }

    [Fact]
    public async Task Allows_screen_scrollTo_immediately_after_navigation_without_a_prior_read()
    {
        await App.OpenAsync("/spa-and-session");
        await Screen.ScrollToAsync(ScrollEdge.Bottom);
        await Expect.That(Screen.GetByTestId("bottom-marker")).ToBeInViewportAsync();
    }

    [Fact]
    public async Task Handles_dialogs_from_same_origin_iframe_cross_origin_iframe_popup_tab_and_inline_onload()
    {
        await App.OpenAsync("/spa-and-session");

        // Same-origin iframe confirm dismissed + prompt dismissed + prompt accepted empty string
        var off = await BidiContext.OnDialogAsync(E2E.Bidi.DialogHandler.Dismiss);
        var sameFrame = ScreenMembers.FrameLocator("#same-dialog-frame");
        await sameFrame.GetByRole("button", "Same-origin confirm").TapAsync();
        await Expect.That(sameFrame.GetByRole("status", "Same-origin dialog status")).ToHaveTextAsync("confirm:false");
        await sameFrame.GetByRole("button", "Same-origin prompt").TapAsync();
        await Expect.That(sameFrame.GetByRole("status", "Same-origin dialog status")).ToHaveTextAsync("prompt:null");
        await off();

        Func<E2E.Bidi.Dialog, Task> delayedEmpty = async dialog =>
        {
            await Task.Delay(30);
            await dialog.AcceptAsync("");
        };
        off = await BidiContext.OnDialogAsync(delayedEmpty);
        await sameFrame.GetByRole("button", "Same-origin prompt").TapAsync();
        await Expect.That(sameFrame.GetByRole("status", "Same-origin dialog status")).ToHaveTextAsync("prompt:\"\"");
        await off();

        // Cross-origin iframe confirm accepted
        off = await BidiContext.OnDialogAsync(E2E.Bidi.DialogHandler.Accept);
        var crossFrame = ScreenMembers.FrameLocator("#cross-dialog-frame");
        await crossFrame.GetByRole("button", "Cross-origin confirm").TapAsync();
        await Expect.That(crossFrame.GetByRole("status", "Cross-origin dialog status")).ToHaveTextAsync("confirm:true");
        await off();

        // Popup tab dialog
        off = await BidiContext.OnDialogAsync(E2E.Bidi.DialogHandler.Accept);
        var popup = await BidiContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open dialog popup").TapAsync()
        );
        await popup.GetByRole("button", "Popup confirm").TapAsync();
        await Expect.That(popup.GetByRole("status", "Popup self status")).ToHaveTextAsync("popup-confirm:true");
        await Expect.That(Screen.GetByRole("status", "Popup dialog status")).ToHaveTextAsync("popup-confirm:true");
        await popup.CloseAsync();
        await off();

        // Inline onload dialog during goto
        Func<E2E.Bidi.Dialog, Task> token = dialog => dialog.AcceptAsync("token-99");
        off = await BidiContext.OnDialogAsync(token);
        await App.OpenAsync("/dialogs/onload");
        await Expect.That(Screen.GetByRole("status", "Onload dialog result")).ToHaveTextAsync("loaded:token-99");
        await off();
    }

    [Fact]
    public async Task Covers_full_auth_failure_logout_restart_storage_clearing_and_cookie_attributes()
    {
        // Unauthenticated /dashboard redirects to /login.
        await App.OpenAsync("/dashboard");
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/login\z"));

        // Invalid password returns 401 and renders alert.
        await Screen.GetByLabel("Username").FillAsync("ada");
        await Screen.GetByLabel("Password").FillAsync("wrong-password");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await Expect.That(Screen.GetByRole("alert")).ToHaveTextAsync(new Regex("Invalid username or password"));

        // Valid login succeeds.
        await Screen.GetByLabel("Username").FillAsync("ada");
        await Screen.GetByLabel("Password").FillAsync("ada-password-9421");
        await Screen.GetByRole("button", "Sign in").TapAsync();
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/dashboard\z"));

        // Set scoped cookies with SameSite & expires and verify.
        var future = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 3600;
        await BidiContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "strict_ck",
                Value = "s1",
                Domain = "127.0.0.1",
                Path = "/cookies",
                SameSite = "Strict",
                Expires = future,
            },
            new BrowserCookie
            {
                Name = "root_ck",
                Value = "r1",
                Domain = "127.0.0.1",
                Path = "/",
                SameSite = "Lax",
            },
        ]);
        var allBefore = await BidiContext.CookiesAsync();
        var strict = Assert.Single(allBefore, cookie => cookie.Name == "strict_ck");
        Assert.Equal("s1", strict.Value);
        Assert.Equal("/cookies", strict.Path);
        Assert.Equal("Strict", strict.SameSite);

        await BidiContext.ClearCookiesAsync(new CookieFilter { Path = "/cookies" });
        var afterPathClear = await BidiContext.CookiesAsync();
        Assert.DoesNotContain(afterPathClear, cookie => cookie.Name == "strict_ck");
        Assert.Contains(afterPathClear, cookie => cookie.Name == "root_ck");

        // Restarting closes extra tabs while keeping cookies.
        var extra = await BidiContext.NewScreenAsync();
        await extra.Members<BidiScreenMembers>().GotoAsync("/cookies");
        Assert.Equal(2, (await BidiContext.ScreensAsync()).Count);
        await App.RestartAsync();
        Assert.Single(await BidiContext.ScreensAsync());
        await App.OpenAsync("/dashboard");
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/dashboard\z"));

        // Logout clears session cookie.
        await App.OpenAsync("/logout");
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/login\z"));
        await App.OpenAsync("/dashboard");
        await BidiContext.Expect.ToHaveUrlAsync(new Regex(@"/login\z"));

        // context.storage.clear wipes cookies and preserves resized viewport.
        await BidiContext.SetViewportAsync(900, 640);
        await BidiContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "wipe_me",
                Value = "1",
                Url = "/cookies",
            },
        ]);
        // A test's own context has no storage member (COMPATIBILITY.md): app.clearState discards the same cookies and storage.
        await App.ClearStateAsync();
        await App.OpenAsync();
        Assert.Empty(await BidiContext.CookiesAsync());
        await App.OpenAsync("/visual");
        var size = await EvaluateAsync<Size>("() => ({ width: window.innerWidth, height: window.innerHeight })");
        Assert.Equal(new Size(900, 640), size);
    }

    [Fact(Skip = "Needs hardkoded/e2e-dotnet#3722")]
    public async Task Masks_password_fields_inside_Open_and_Closed_Shadow_DOM_in_screenshots()
    {
        await App.OpenAsync("/spa-and-session");
        var shotPath = await App.ScreenshotAsync("shadow-password-mask", new AppScreenshotOptions { FullPage = true });
        // Both open and closed Shadow DOM password fields have red text (#ff0000); masked screenshots must not show red text pixels.
        Assert.Equal(0, ReadMaskRedPixels(shotPath));
    }
}
