// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>Ported from <c>describe('desktop screens')</c> in upstream's <c>packages/desktop/tests/unit/screens.test.ts</c>.</summary>
public sealed class DesktopScreensTests : ScreensTestBase
{
    [Fact]
    public async Task Recovers_the_first_window_by_id_after_a_listing_omits_it_even_with_a_replacement_of_the_same_title()
    {
        var (surface, _, app, _) = await LaunchedApp([Main, Panel]);
        // The first window is Main.
        var screens = await surface.ScreensAsync(OperationOn());
        Assert.Equal(["101", "102"], screens.Select(screen => screen.Id));
        Assert.Equal("Main", screens.Single(screen => screen.First).Title);

        // The first window disappears from a listing while another stays open.
        app.Open = [Panel];
        Assert.Single(await surface.ScreensAsync(OperationOn()));
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ACTION_FAILED",
            FirstClosed
        );

        // A replacement of the first window's title with a new id does not take its place.
        var replacement = With(Main, ("id", "103"));
        app.Open = [Panel, replacement];
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ACTION_FAILED",
            FirstClosed
        );

        // The same id returns, with a new title: it is the first window again.
        var renamed = With(Main, ("title", "Renamed"), ("is_focused", false));
        app.Open = [Panel, replacement, renamed];
        var recovered = await surface.ScreensAsync(OperationOn());
        Assert.Equal(["101", "102", "103"], recovered.Select(screen => screen.Id));
        Assert.Equal(["Renamed", "Panel", "Main"], recovered.Select(screen => screen.Title));
        Assert.Equal("Renamed", recovered.Single(screen => screen.First).Title);
    }

    /// <summary>Upstream's <c>defineDesktop(resolveOptions({ settle: false }), 'macos', () => driver)</c> and <c>launch(engine, { app: { bundleId } })</c>.</summary>
    private static async Task<WindowContext> LaunchedContext(FakeDriver driver)
    {
        var engine = DesktopEngine.Create(
            new DesktopOptions { Settle = false },
            () => driver,
            new DesktopHost("darwin")
        );
        var context = await E2E.Launch.LaunchAsync(
            engine,
            new E2E.LaunchOptions { App = new LaunchApp { BundleId = "dev.e2e.spike.form" } }
        );
        return (WindowContext)context;
    }

    [Fact]
    public async Task Returns_the_same_screen_by_trigger_list_and_title_without_switching_the_active_window()
    {
        var (app, scenario) = ScriptedAppOf([Main]);
        var driver = NewFake(scenario);
        await using var context = await LaunchedContext(driver);
        await context.App.OpenAsync();
        var panel = await context.WaitForScreenAsync(() =>
        {
            app.Open = [Main, Panel];
            return Task.CompletedTask;
        });
        Assert.Same(panel, (await context.ScreensAsync())[1]);
        Assert.Same(
            panel,
            await context.WaitForScreenAsync(new ScreenMatcher { Title = new Regex("^pan", RegexOptions.IgnoreCase) })
        );
        Assert.False(await panel.IsActiveAsync());
        await panel.ActivateAsync();
        Assert.True(await panel.IsActiveAsync());
        Assert.Equal("Main", await context.Screen.TitleAsync());
        app.Open = [Main];
        Assert.True(await panel.IsClosedAsync());
        Assert.Equal("ACTION_FAILED", (await Assert.ThrowsAsync<TestException>(() => panel.TitleAsync())).Code);
        Assert.Equal("ACTION_FAILED", (await Assert.ThrowsAsync<TestException>(() => panel.ActivateAsync())).Code);
    }

    [Fact]
    public async Task Finds_a_window_by_title_but_never_matches_its_display_location_as_a_URL()
    {
        var driver = NewFake(ScriptedAppOf([Main]).Scenario);
        await using var context = await LaunchedContext(driver);
        await context.App.OpenAsync();
        var main = await context.WaitForScreenAsync(new ScreenMatcher { Title = "Main" });
        Assert.Equal([main], await context.ScreensAsync(new ScreenMatcher { Title = new Regex("^Main$") }));
        Assert.Empty(await context.ScreensAsync(new ScreenMatcher { Url = new Regex(".*") }));
        var error = await Assert.ThrowsAsync<TestException>(() =>
            context.WaitForScreenAsync(
                new ScreenMatcher { Title = "Main", Url = "SpikeForm › Main" },
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(100) }
            )
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("open: \"Main\"", error.Message);
    }

    [Fact]
    public async Task Refuses_secrets_before_sending_keyboard_input_to_the_driver()
    {
        var driver = NewFake(ScriptedAppOf([Main]).Scenario);
        await using var context = await LaunchedContext(driver);
        await context.App.OpenAsync();
        // The launched context carries no desktop members in the port, so the keyboard is built on no desktop: a refusal that reached it would throw
        // another error.
        var keyboard = new DesktopKeyboard(null!);
        var secret = Secret.Create("PASSWORD", "hunter2-secret-value");
        Assert.Equal(
            "POLICY_DENIED",
            (await Assert.ThrowsAsync<ConfigurationException>(() => keyboard.TypeAsync(secret))).Code
        );
        Assert.Equal(
            "POLICY_DENIED",
            (await Assert.ThrowsAsync<ConfigurationException>(() => keyboard.PressAsync(secret))).Code
        );
        Assert.Empty(driver.Of("act"));
        Assert.Empty(driver.Of("press"));
    }
}
