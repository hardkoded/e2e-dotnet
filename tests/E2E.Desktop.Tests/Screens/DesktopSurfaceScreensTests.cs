// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>Ported from <c>describe('DesktopSurface: screens')</c> in upstream's <c>packages/desktop/tests/unit/screens.test.ts</c>.</summary>
public sealed class DesktopSurfaceScreensTests : ScreensTestBase
{
    [Fact]
    public async Task Lists_the_readable_windows_with_the_first_one_first_and_the_rest_in_the_order_they_opened()
    {
        var system = Win("50", "Siri");
        system["system"] = true;
        var ghost = Win("60", "Ghost");
        ghost["accessible"] = false;
        var (surface, _, app, _) = await LaunchedApp([With(Panel, ("id", "99")), Main, system, ghost]);
        var main = new EngineScreen("101", "Main", true, true);
        var panel = new EngineScreen("99", "Panel", false, false);
        Assert.Equal([main, panel], await surface.ScreensAsync(OperationOn()));
        // A window that opens later comes last whatever its place in the listing, and the others keep theirs.
        app.Open = [Win("103"), With(Panel, ("id", "99")), Main];
        Assert.Equal(
            [main, panel, new EngineScreen("103", "", false, false)],
            await surface.ScreensAsync(OperationOn())
        );
    }

    [Fact]
    public async Task Places_the_window_an_observation_read_among_the_listed_ones_from_the_listing_that_found_it_and_leaves_out_one_window_alone()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);

        async Task<EngineTabs?> Observed(string? screen = null)
        {
            var listings = fake.Of("listWindows").Count;
            var observation = await surface.ObserveAsync(OperationOn(screen), null);
            Assert.Equal(listings + 1, fake.Of("listWindows").Count);
            return observation.Tabs;
        }

        Assert.Equal(new EngineTabs(2, 0), await Observed());
        Assert.Equal(new EngineTabs(2, 1), await Observed("102"));
        await surface.ActivateScreenAsync("102", OperationOn());
        Assert.Equal(new EngineTabs(2, 1), await Observed());
        Assert.Equal(new EngineTabs(2, 0), await Observed(OperationContext.FirstScreen));
        app.Open = [Main];
        Assert.Null(await Observed());
    }

    [Fact]
    public async Task Places_the_observed_window_by_the_listing_that_found_it_when_a_window_closes_while_its_pixels_are_captured()
    {
        var other = Win("103", "Other");
        var (surface, fake, app, scenario) = await LaunchedApp([Main, Panel, other]);
        Answer Form(string windowId) =>
            Replaced(Renamed("macos/sign-in-form", "w-8321", windowId), "\"secure\"", "\"required\"");
        var (width, height) = TreeSize(Form("102"));
        fake.Rescript(
            new Scenario(scenario)
            {
                ["snapshot"] = [Scripted.From((_, args) => Form(((SnapshotRequest)args[0]!).WindowId))],
                ["screenshot"] =
                [
                    Scripted.From(
                        (_, _) =>
                        {
                            app.Open = [Panel, other];
                            return Capture(width, height);
                        }
                    ),
                ],
            }
        );
        var snapshot = await surface.ObserveAsync(OperationOn("102"), new ObserveOptions { Pixels = true });
        Assert.NotNull(snapshot.Pixels);
        Assert.Equal(new EngineTabs(3, 1), snapshot.Tabs);
    }

    [Fact]
    public async Task Orders_windows_one_listing_shows_for_the_first_time_by_their_window_server_ids()
    {
        var (surface, _, _, _) = await LaunchedApp([Main, Win("300", "C"), Win("200", "B")]);
        Assert.Equal(["101", "200", "300"], (await surface.ScreensAsync(OperationOn())).Select(screen => screen.Id));
    }

    [Fact]
    public async Task Activates_a_screen_by_id_or_as_FIRST_SCREEN_which_the_list_then_marks_active()
    {
        var (surface, fake, _, _) = await LaunchedApp([Main, Panel]);
        await surface.ActivateScreenAsync("102", OperationOn());
        Assert.Equal(
            [("101", false, true), ("102", true, false)],
            (await surface.ScreensAsync(OperationOn())).Select(screen => (screen.Id, screen.Active, screen.First))
        );
        await surface.ObserveAsync(OperationOn(), null);
        Assert.Equal("102", ReadOf(fake));
        await surface.ActivateScreenAsync(OperationContext.FirstScreen, OperationOn());
        Assert.Equal("101", await ActiveOf(surface));
        await Rejects(surface.ActivateScreenAsync("404", OperationOn()), "ACTION_FAILED", Closed);
    }

    [Fact]
    public async Task Closes_a_screen_by_id_or_as_FIRST_SCREEN_and_fails_for_one_that_is_not_open()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        await surface.CloseScreenAsync("102", OperationOn());
        await surface.CloseScreenAsync(OperationContext.FirstScreen, OperationOn());
        Assert.Equal(["102", "101"], fake.Of("closeWindow").Select(call => call.Args[1]));
        app.Open = [Main];
        await Rejects(surface.CloseScreenAsync("102", OperationOn()), "ACTION_FAILED");
        app.Open = [];
        await Rejects(surface.CloseScreenAsync(OperationContext.FirstScreen, OperationOn()), "ACTION_FAILED");
        Assert.Equal(2, fake.Of("closeWindow").Count);
    }

    [Fact]
    public async Task Fails_a_listing_that_could_not_be_made_while_the_app_runs_and_never_answers_that_no_window_is_open()
    {
        var (surface, fake, _, scenario) = await LaunchedApp([Main, Panel]);
        foreach (var code in new[] { "WINDOW_NOT_FOUND", "APP_NOT_FOUND" })
        {
            fake.Rescript(new Scenario(scenario) { ["listWindows"] = [Failure(code, "not_delivered")] });
            await Rejects(
                surface.ScreensAsync(OperationOn()),
                "NODE_STALE",
                "could not be listed while it runs",
                retryable: true
            );
        }

        fake.Rescript(scenario);
        Assert.Equal(["101", "102"], (await surface.ScreensAsync(OperationOn())).Select(screen => screen.Id));
    }

    [Fact]
    public async Task Fails_while_a_locked_screen_hides_every_window_listed_as_none_or_as_unreadable()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main, Panel]);
        fake.Locked = true;
        app.Open = [];
        await Rejects(surface.ScreensAsync(OperationOn()), "ENGINE_FAILURE", "screen is locked", retryable: false);
        app.Open = [With(Main, ("accessible", false)), With(Panel, ("accessible", false))];
        await Rejects(surface.ScreensAsync(OperationOn()), "ENGINE_FAILURE", "screen is locked", retryable: false);
        fake.Locked = false;
        app.Open = [Main, Panel];
        Assert.Equal([("101", true), ("102", false)], await FirstFlags(surface));
    }

    [Fact]
    public async Task Lists_no_screen_for_an_app_with_no_window_and_for_one_that_is_not_running_even_behind_a_locked_screen()
    {
        var (surface, fake, app, _) = await LaunchedApp([Main]);
        app.Open = [];
        Assert.Empty(await surface.ScreensAsync(OperationOn()));
        await surface.CloseAppAsync(Operation(timeoutMs: 2_000));
        fake.Locked = true;
        Assert.Empty(await surface.ScreensAsync(OperationOn()));
    }

    [Fact]
    public async Task Launches_the_app_once_per_handle_and_again_after_the_handle_closed_it()
    {
        var (_, scenario) = ScriptedAppOf([Main]);
        var (surface, fake) = await Initialized(NewFake(scenario));
        Open(surface);
        await surface.OpenAppAsync(Operation());
        await surface.OpenAppAsync(Operation());
        Assert.Single(fake.Of("launch"));
        await surface.CloseAppAsync(Operation(timeoutMs: 2_000));
        await surface.OpenAppAsync(Operation());
        Assert.Equal(2, fake.Of("launch").Count);
        await surface.CloseAsync(CancellationToken.None, 2_000);
    }

    [Fact]
    public async Task Declares_screens_with_no_open_since_only_the_app_opens_a_window()
    {
        var fake = NewFake();
        var engine = DesktopEngine.Create(new DesktopOptions { Settle = false }, () => fake, new DesktopHost("darwin"));
        var worker = await engine.Start!(
            new EngineStartOptions<DesktopWorkerData>
            {
                ProjectRoot = Directory.GetCurrentDirectory(),
                App = new EngineAppInfo { BundleId = "dev.e2e.spike.form" },
                OnEvent = notice => Logs.Add(notice.Message),
            }
        );
        try
        {
            var handle = await worker.Open(new EngineOpenOptions());
            var screens = handle.Screens;
            Assert.NotNull(screens);
            Assert.Null(screens.Open);
        }
        finally
        {
            // The worker's dispose closes what the handle holds.
            await worker.Dispose(new EngineDisposeOptions());
        }
    }
}
