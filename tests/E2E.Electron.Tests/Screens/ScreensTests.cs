// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Electron.Tests.Touch;
using E2E.Engine;
using Core = E2E;
using WindowReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Screens;

/// <summary>
/// Ported from <c>describe('screens')</c> in upstream's <c>packages/electron/tests/integration/screens.test.ts</c>: the app's windows as screens, a
/// real app with three windows, each a screen of its own, driven the way a test drives them through the public API.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ScreensTests
{
    private static readonly string[] s_titles = ["First", "Second", "Third"];

    /// <summary>A window's page: a heading that names it, a button that counts its taps, a field, and room to scroll.</summary>
    private static string PageOf(string title) =>
        $"<title>{title}</title><h1>{title}</h1><button onclick=\"this.nextElementSibling.value = Number(this.nextElementSibling.value) + 1\">Tap</button><output>0</output><input aria-label=\"Note\" class=\"note\" /><div style=\"height: 3000px\"></div>";

    /// <summary>Upstream's <c>THREE_WINDOWS</c>: three hidden windows, one page each.</summary>
    private static string ThreeWindows() =>
        $$"""
            app.on('window-all-closed', () => undefined);
            app.whenReady().then(async () => {
              for (const url of {{JsonSerializer.Serialize(
                s_titles.Select(title => PublicApp.DataUrl(PageOf(title)))
            )}}) await new BrowserWindow({ show: false, width: 500, height: 400 }).loadURL(url);
            });
            """;

    private static Task<string> UrlAsync(WindowScreen screen) => screen.Members<ElectronScreenMembers>().UrlAsync();

    private static Task<object?> EvaluateAsync(WindowScreen screen, string function, object? arg = null) =>
        screen.Members<ElectronScreenMembers>().EvaluateAsync(function, arg);

    private static async Task<T> EvaluateAsync<T>(WindowScreen screen, string function, object? arg = null) =>
        WindowReading.Json<T>(await EvaluateAsync(screen, function, arg).ConfigureAwait(false))!;

    private static Locator Locator(WindowScreen screen, string selector) =>
        screen.Members<ElectronScreenMembers>().Locator(selector);

    /// <summary>Upstream's <c>.rejects.toThrow(...)</c>: the failure of a call, and <paramref name="message"/> in it.</summary>
    private static async Task FailsAsync(Func<Task> call, string message)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(call);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opens_the_app_again_right_after_it_quits_on_its_own_and_fails_screen_reads_once_the_app_is_closed()
    {
        await using var app = await PublicApp.LaunchAsync(ThreeWindows());
        await app.App.OpenAsync();
        var pid = await app.EvaluateAsync<int>("() => process.pid");
        await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Third" });

        await app.ElectronApp.EvaluateAsync(
            """
            ({ app }) => new Promise((resolve) => {
              app.once('before-quit', () => resolve());
              setImmediate(() => app.quit());
            })
            """
        );
        await app.App.OpenAsync();

        Assert.NotEqual(pid, await app.EvaluateAsync<int>("() => process.pid"));
        await WindowReading.PollAsync(
            async () => (await app.Context.ScreensAsync()).Count,
            3,
            TimeSpan.FromSeconds(10)
        );

        await app.App.CloseAsync();

        await FailsAsync(() => app.Screen.TitleAsync(), "the app is not running: open it with app.open()");
    }

    [Fact]
    public async Task Reads_and_acts_on_a_background_window_without_making_it_active_while_screen_stays_on_the_first_window()
    {
        await using var app = await PublicApp.LaunchAsync(ThreeWindows());
        await app.App.OpenAsync();
        var second = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Second" });
        var third = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Third" });
        await third.ActivateAsync();

        await Expect.That(app.Screen.GetByRole("heading")).ToHaveTextAsync("First");
        await app.Screen.GetByRole("button").TapAsync();
        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("1");

        await second.GetByRole("button").TapAsync();
        await Expect.That(second.GetByRole("status")).ToHaveTextAsync("1");

        await second.GetByRole("textbox").TapAsync();
        await second.Keyboard.TypeAsync("hello");
        await second.Keyboard.PressAsync("!");
        await Expect.That(second.GetByRole("textbox")).ToHaveValueAsync("hello!");
        await Expect.That(second.GetByRole("textbox")).ToBeInViewportAsync();
        await Expect.That(app.Screen.GetByRole("textbox")).ToHaveValueAsync("");

        var box = await second.GetByRole("button").BoundingBoxAsync()
            ?? throw new InvalidOperationException("the button has no box");
        await second.TapAtAsync(new Point(box.X + box.Width / 2, box.Y + box.Height / 2));
        await Expect.That(second.GetByRole("status")).ToHaveTextAsync("2");

        await second.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
        await TouchIntegration.PollAsync(() => EvaluateAsync<double>(second, "() => scrollY"), scrollY => scrollY > 0);
        Assert.Equal(0, await EvaluateAsync<double>(app.Screen, "() => scrollY"));
        Assert.Equal(0, await EvaluateAsync<double>(third, "() => scrollY"));

        await Expect.That(app.Screen.GetByRole("status")).ToHaveTextAsync("1");
        Assert.True(await third.IsActiveAsync());
        Assert.False(await second.IsActiveAsync());
    }

    [Fact]
    public async Task Tells_the_agent_which_of_the_open_windows_it_sees_and_how_many_are_open()
    {
        var prompts = new List<string>();
        var model = new ScriptedModel(request =>
        {
            var content = request.Messages.LastOrDefault(message => message.Role == "user")?.Content ?? "";
            prompts.Add(content);
            return ModelResponses.Done("passed", "Read the window.");
        });
        await using var app = await PublicApp.LaunchAsync(
            ThreeWindows(),
            new Core.LaunchOptions
            {
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } },
            }
        );
        await app.App.OpenAsync();
        var third = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Third" });

        await app.Context.Agent.ActAsync("Read the window");
        await third.ActivateAsync();
        await app.Context.Agent.ActAsync("Read the window");

        Assert.Equal(2, prompts.Count);
        Assert.Contains("tab 1 of 3", prompts[0], StringComparison.Ordinal);
        Assert.Contains("heading \"First\"", prompts[0], StringComparison.Ordinal);
        Assert.Contains("tab 3 of 3", prompts[1], StringComparison.Ordinal);
        Assert.Contains("heading \"Third\"", prompts[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_calls_on_a_closed_window_and_on_screen_once_the_first_window_closes_without_reading_another_window()
    {
        await using var app = await PublicApp.LaunchAsync(ThreeWindows());
        await app.App.OpenAsync();
        var second = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Second" });
        var third = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Third" });

        await second.CloseAsync();

        await FailsAsync(() => second.GetByRole("heading").CountAsync(), "has closed");
        await FailsAsync(() => second.GetByRole("button").TapAsync(), "has closed");
        await FailsAsync(() => second.GetByRole("button").PressAsync("Enter"), "has closed");
        await FailsAsync(() => second.Keyboard.PressAsync("a"), "has closed");
        await FailsAsync(() => second.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down }), "has closed");
        await FailsAsync(() => second.TapAtAsync(new Point(10, 10)), "has closed");
        await FailsAsync(() => second.BackAsync(), "has closed");
        await FailsAsync(() => second.ScreenshotAsync(), "has closed");

        await app.Screen.CloseAsync();

        await FailsAsync(
            () => app.Screen.GetByRole("heading").CountAsync(),
            "the first screen, the one `screen` stays on, has closed; context.screens() lists the open ones"
        );
        await Expect.That(third.GetByRole("heading")).ToHaveTextAsync("Third");
    }

    [Fact]
    public async Task Reads_a_background_windows_URL_runs_code_in_its_page_fills_a_field_there_by_CSS_selector_and_fails_an_evaluate_the_window_closes_under()
    {
        await using var app = await PublicApp.LaunchAsync(ThreeWindows());
        await app.App.OpenAsync();
        var second = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Second" });

        Assert.Equal(PublicApp.DataUrl(PageOf("Second")), await UrlAsync(second));
        Assert.Equal(PublicApp.DataUrl(PageOf("First")), await UrlAsync(app.Screen));

        Assert.Equal("Second!", await EvaluateAsync<string>(second, "(suffix) => document.title + suffix", "!"));
        await FailsAsync(() => EvaluateAsync(second, "() => { throw new Error('boom'); }"), "boom");
        var third = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Third" });
        var thrown = await Assert.ThrowsAnyAsync<E2EException>(() =>
            EvaluateAsync(third, "() => { setTimeout(() => window.close(), 0); throw new Error('Target closed'); }")
        );
        Assert.Equal("EVALUATE_FAILED", thrown.Code);

        await Locator(second, ".note").FillAsync("kept");
        await Expect.That(Locator(second, ".note")).ToHaveValueAsync("kept");
        await Expect.That(Locator(app.Screen, ".note")).ToHaveValueAsync("");
        Assert.Matches(
            "takes a CSS selector string",
            Assert.ThrowsAny<E2EException>(() => Locator(second, " ")).Message
        );

        var closed = await Assert.ThrowsAnyAsync<E2EException>(() =>
            EvaluateAsync(second, "() => new Promise(() => setTimeout(() => window.close(), 0))")
        );
        Assert.Equal("ACTION_FAILED", closed.Code);

        await FailsAsync(() => UrlAsync(second), "has closed");
        await FailsAsync(() => EvaluateAsync(second, "() => 1"), "has closed");
        Assert.True(await app.Screen.IsActiveAsync());
    }

    /// <summary>Upstream's <c>WEBVIEWS</c>: a host with a field of its own and guests, two of them at one URL, one inside a closed shadow root.</summary>
    private static string Webviews()
    {
        static string Guest(string title) =>
            $"<webview src=\"{PublicApp.DataUrl($"<title>{title}</title><input aria-label=\"Field\">")}\"></webview>";
        var boxed =
            $"<div id=\"box\"></div><script>document.getElementById('box').attachShadow({{ mode: 'closed' }}).innerHTML = '{Guest("Boxed")}';</script>";
        var host =
            $"<title>Host</title><input aria-label=\"Host field\">{Guest("Left")}{Guest("Right")}{Guest("Right")}{boxed}";
        return $"app.whenReady().then(() => new BrowserWindow({{ show: false, webPreferences: {{ webviewTag: true }} }}).loadURL({PublicApp.Literal(PublicApp.DataUrl(host))}));";
    }

    [Fact]
    public async Task Sends_keys_for_a_webview_guest_to_that_guest_also_inside_a_closed_shadow_root_or_from_the_host_screen_after_a_tap_into_the_guest_not_to_the_field_the_host_window_had_focused()
    {
        await using var app = await PublicApp.LaunchAsync(Webviews());
        await app.App.OpenAsync();
        var left = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Left" });
        await WindowReading.PollAsync(
            async () => (await app.Context.ScreensAsync(new ScreenMatcher { Title = "Right" })).Count,
            2,
            TimeSpan.FromSeconds(10)
        );
        var guests = await app.Context.ScreensAsync(new ScreenMatcher { Title = "Right" });
        var (right, twin) = (guests[0], guests[1]);
        var hostField = app.Screen.GetByRole("textbox", "Host field");

        await hostField.TapAsync();
        await right.GetByRole("textbox").FillAsync("typed");
        await hostField.TapAsync();
        await right.GetByRole("textbox").PressAsync("!");
        await twin.GetByRole("textbox").FillAsync("twin");
        await Core.Expect.That(right.GetByRole("textbox")).ToHaveValueAsync("typed!");
        await Core.Expect.That(twin.GetByRole("textbox")).ToHaveValueAsync("twin");
        await Core.Expect.That(left.GetByRole("textbox")).ToHaveValueAsync("");

        var boxed = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Boxed" });
        await hostField.TapAsync();
        await boxed.GetByRole("textbox").FillAsync("boxed");
        await Core.Expect.That(boxed.GetByRole("textbox")).ToHaveValueAsync("boxed");
        await Core.Expect.That(hostField).ToHaveValueAsync("");

        await hostField.TapAsync();
        var box = (JsonElement)
            (
                await EvaluateAsync(
                    app.Screen,
                    "() => { const box = document.querySelector('webview').getBoundingClientRect(); return { x: Math.round(box.x + 20), y: Math.round(box.y + 15) }; }"
                )
            )!;
        // Under contention Chromium sometimes gives the tap to the host page's <webview> element: tap until the guest field has focus.
        await WindowReading.PollAsync(
            async () =>
            {
                await app.Screen.TapAtAsync(
                    new Point(box.GetProperty("x").GetDouble(), box.GetProperty("y").GetDouble())
                );
                return await EvaluateAsync<bool>(
                    left,
                    "() => document.activeElement === document.querySelector('input')"
                );
            },
            true,
            TimeSpan.FromSeconds(5)
        );
        await app.Screen.Keyboard.TypeAsync("host keys");
        await Core.Expect.That(left.GetByRole("textbox")).ToHaveValueAsync("host keys");
        await Core.Expect.That(hostField).ToHaveValueAsync("");
    }

    [FactSkipOnWindows]
    public async Task Finds_the_webview_of_a_guest_by_its_URL_in_an_app_with_no_inspector_and_refuses_keys_when_two_webview_elements_show_that_URL()
    {
        // Drops the engine's first switch, --inspect=0, as a binary with the EnableNodeCliInspectArguments fuse off ignores it.
        await using var app = await PublicApp.LaunchAsync(
            Webviews(),
            executable: $"#!/bin/sh\nshift\nexec \"{ElectronBinary.Binary()}\" \"$@\"\n"
        );
        await app.App.OpenAsync();
        var left = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Left" });
        var right = await app.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Right" });
        await WindowReading.PollAsync(
            async () => (await app.Context.ScreensAsync(new ScreenMatcher { Title = "Right" })).Count,
            2,
            TimeSpan.FromSeconds(10)
        );
        var hostField = app.Screen.GetByRole("textbox", "Host field");

        await hostField.TapAsync();
        await left.GetByRole("textbox").FillAsync("typed");
        await Core.Expect.That(left.GetByRole("textbox")).ToHaveValueAsync("typed");

        await hostField.TapAsync();
        await FailsAsync(() => right.GetByRole("textbox").FillAsync("secret"), "did not take focus");
        await Core.Expect.That(hostField).ToHaveValueAsync("");
    }
}
