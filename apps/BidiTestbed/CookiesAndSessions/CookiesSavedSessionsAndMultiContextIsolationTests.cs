// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;
using E2E.Engine;

namespace BidiTestbed.E2ETests.CookiesAndSessions;

/// <summary>Upstream's <c>describe('cookies, saved sessions, and multi-context isolation')</c> of <c>apps/bidi-testbed/tests/cookies-and-sessions.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class CookiesSavedSessionsAndMultiContextIsolationTests : TestbedTest
{
    [Fact]
    public async Task Reads_sets_and_selectively_clears_cookies()
    {
        await App.OpenAsync("/cookies");
        var currentUrl = await BidiContext.UrlAsync();

        await BidiContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "theme",
                Value = "solar",
                Url = currentUrl,
            },
            new BrowserCookie
            {
                Name = "secret_session",
                Value = "s-123",
                Url = currentUrl,
                HttpOnly = true,
            },
            new BrowserCookie
            {
                Name = "pref_lang",
                Value = "ko",
                Url = currentUrl,
            },
        ]);

        var all = await BidiContext.CookiesAsync();
        Assert.Contains(all, cookie => cookie.Name == "theme" && cookie.Value == "solar");
        Assert.Contains(all, cookie =>
            cookie.Name == "secret_session" && cookie.Value == "s-123" && cookie.HttpOnly == true
        );
        Assert.Contains(all, cookie => cookie.Name == "pref_lang" && cookie.Value == "ko");

        var scoped = await BidiContext.CookiesAsync([currentUrl]);
        foreach (var name in new[] { "theme", "secret_session", "pref_lang" })
        {
            Assert.Contains(name, scoped.Select(cookie => cookie.Name));
        }

        await Screen.GetByRole("button", "Refresh view").TapAsync();
        await Expect.That(Screen.GetByTestId("server-cookies")).ToContainTextAsync("\"secret_session\":\"s-123\"");
        await Expect.That(Screen.GetByTestId("client-cookies")).ToContainTextAsync("theme=solar");
        await Expect.That(Screen.GetByTestId("client-cookies")).Not.ToContainTextAsync("secret_session");

        await BidiContext.ClearCookiesAsync(new CookieFilter { Name = new Regex("^pref_") });
        var afterRegexClear = await BidiContext.CookiesAsync();
        Assert.DoesNotContain(afterRegexClear, cookie => cookie.Name == "pref_lang");
        Assert.Contains(afterRegexClear, cookie => cookie.Name == "theme");

        await BidiContext.ClearCookiesAsync();
        Assert.Empty(await BidiContext.CookiesAsync());
    }

    [Fact]
    [E2ESession("ada")]
    public async Task Restores_saved_HttpOnly_cookie_and_localStorage_from_session_save()
    {
        await App.OpenAsync("/dashboard");
        await BidiContext.Expect.ToHaveUrlAsync("/dashboard");
        await Expect.That(Screen.GetByRole("status", "Greeting")).ToHaveTextAsync("Welcome, ada");
        await Expect.That(Screen.GetByRole("status", "Saved theme")).ToHaveTextAsync("forest");

        var cookies = await BidiContext.CookiesAsync();
        Assert.Contains(cookies, cookie =>
            cookie.Name == "bidi_session" && cookie.Value == "ada" && cookie.HttpOnly == true
        );
    }

    // Skipped, not dropped: the harness runs one attempt on a handle and starts none beside it (EngineSpec.Sibling is declared and never
    // read, #3284), so a second context of a bidi() target is refused with UNSUPPORTED_CAPABILITY rather than sharing the first's tabs.
    [Fact(Skip = "context.create() needs a handle of its own for the second context (EngineSpec.Sibling, #3284)")]
    [E2ESessions("ada")]
    public async Task Isolates_cookies_and_storage_between_user_contexts_via_context_create()
    {
        await App.OpenAsync("/cookies");
        await BidiContext.SetCookiesAsync([
            new BrowserCookie
            {
                Name = "owner",
                Value = "primary",
                Url = await BidiContext.UrlAsync(),
            },
        ]);
        await Screen.GetByRole("button", "Save storage").TapAsync();
        await Expect.That(Screen.GetByTestId("storage-dump")).ToContainTextAsync("\"bidi.note\":\"hello\"");

        var second = (BidiContext)await BidiContext.CreateAsync(new ContextOptions { Name = "grace-user" });
        try
        {
            await second.App.OpenAsync("/cookies");
            await Expect.That(second.Screen.GetByTestId("storage-dump")).ToHaveTextAsync("{}");

            var grace = Credentials.User("grace");
            await second.App.OpenAsync("/login");
            await second.Screen.GetByLabel("Username").FillAsync(grace.Username);
            await second.Screen.GetByLabel("Password").FillAsync(grace.Password);
            await second.Screen.GetByLabel("Theme").SelectOptionAsync(new SelectOption { Value = "ember" });
            await second.Screen.GetByRole("button", "Sign in").TapAsync();

            await second.Expect.ToHaveUrlAsync("/dashboard");
            await Expect.That(second.Screen.GetByRole("status", "Greeting")).ToHaveTextAsync("Welcome, grace");
            await Expect.That(second.Screen.GetByRole("status", "Saved theme")).ToHaveTextAsync("ember");

            Assert.DoesNotContain(await second.CookiesAsync(), cookie => cookie.Name == "owner");
            Assert.DoesNotContain(await BidiContext.CookiesAsync(), cookie => cookie.Name == "bidi_session");

            await Screen.GetByRole("button", "Refresh view").TapAsync();
            await Expect.That(Screen.GetByTestId("storage-dump")).ToContainTextAsync("\"bidi.note\":\"hello\"");
            await Expect.That(Screen.GetByTestId("storage-dump")).Not.ToContainTextAsync("ember");
        }
        finally
        {
            await second.CloseAsync();
        }

        var restored = (BidiContext)
            await BidiContext.CreateAsync(new ContextOptions { Name = "ada-restored", Session = "ada" });
        try
        {
            await restored.App.OpenAsync("/dashboard");
            await Expect.That(restored.Screen.GetByRole("status", "Greeting")).ToHaveTextAsync("Welcome, ada");
            await Expect.That(restored.Screen.GetByRole("status", "Saved theme")).ToHaveTextAsync("forest");
        }
        finally
        {
            await restored.CloseAsync();
        }
    }
}
