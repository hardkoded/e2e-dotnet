// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ReportJson;
using E2E.Tests.ScriptedScreen;

namespace E2E.Tests.ScriptedActions;

/// <summary>
/// Node actions and the app hooks through a session over the scripted reference screen: every action reaches
/// the engine with the node and payload the test named, and <c>app.open</c>, <c>back</c>, restart, and
/// storage clearing reach the session hooks. Upstream runs each case in the real runner and reads the engine
/// calls and the report steps. The port has no runner, so each case runs in the test body, reads what the engine recorded, and
/// reads the steps from <c>report.json</c>. The first test is partial: it does not run
/// <c>setInputFiles</c>, whose files the scripted engine does not read, and
/// because <c>click</c> and <c>dblclick</c> are the port's <c>tap</c> and <c>doubleTap</c> steps, so their api names are not checked.
/// </summary>
public sealed class ScriptedEngineActionsAndAppHooksTests
{
    private const string BaseUrl = "http://127.0.0.1:4599";

    [Fact]
    public async Task Partial_Dispatches_every_action_kind_with_the_expected_ref_and_payload()
    {
        using var report = new ReportDirectory();
        using var scene = ReferenceScene.Create(open: false);
        await using var session = await StartAsync(new ScriptedEngine(scene), report);
        var screen = session.Screen;
        await session.Screen.NavigateAsync("/");
        var submit = screen.GetByRole("button", "Submit");
        await submit.TapAsync();
        await submit.ClickAsync();
        await submit.DoubleTapAsync();
        await submit.DblClickAsync();
        await submit.SecondaryTapAsync();
        await submit.LongPressAsync();
        await submit.LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(800) });
        await screen.GetByLabel("Email").FillAsync("ada@example.test");
        await Expect.That(screen.GetByLabel("Email")).ToHaveValueAsync("ada@example.test");
        await screen.GetByLabel("Email").ClearAsync();
        await Expect.That(screen.GetByLabel("Email")).ToHaveValueAsync("");
        await screen.GetByLabel("City").PressSequentiallyAsync("Wa");
        await Expect.That(screen.GetByLabel("City")).ToHaveValueAsync("Wa");
        await Expect.That(screen.GetByLabel("City")).ToBeFocusedAsync();
        await screen
            .GetByLabel("City")
            .PressSequentiallyAsync("rs", new PressSequentiallyOptions { Delay = TimeSpan.FromMilliseconds(10) });
        await Expect.That(screen.GetByLabel("City")).ToHaveValueAsync("Wars");
        await screen.GetByLabel("City").PressAsync("Backspace");
        await Expect.That(screen.GetByLabel("City")).ToHaveValueAsync("War");
        await screen.GetByLabel("City").PressAsync("Shift+Tab");
        await screen.GetByLabel("City").PressAsync("$");
        await Expect.That(screen.GetByLabel("City")).ToHaveValueAsync("War$");
        await screen.GetByRole("checkbox", "Notifications").CheckAsync();
        await Expect.That(screen.GetByRole("checkbox", "Notifications")).ToBeCheckedAsync();
        await screen.GetByRole("checkbox", "Notifications").UncheckAsync();
        await Expect
            .That(screen.GetByRole("checkbox", "Notifications"))
            .Not.ToBeCheckedAsync(timeout: TimeSpan.FromMilliseconds(500));
        await screen.GetByLabel("Plan").SelectOptionAsync("Pro");
        await Expect.That(screen.GetByLabel("Plan")).ToHaveValueAsync("pro");
        await screen.GetByLabel("Plan").SelectOptionAsync("team");
        await Expect.That(screen.GetByLabel("Plan")).ToHaveValueAsync("team");
        await screen.GetByLabel("Plan").SelectOptionAsync(new SelectOption { Label = "Team" });
        await Expect.That(screen.GetByLabel("Plan")).ToHaveValueAsync("team");
        await screen.GetByLabel("Plan").SelectOptionAsync(new SelectOption { Value = "free" });
        await Expect.That(screen.GetByLabel("Plan")).ToHaveValueAsync("free");
        await screen.GetByLabel("Plan").SelectOptionAsync(new SelectOption { Index = 1 });
        await Expect.That(screen.GetByLabel("Plan")).ToHaveValueAsync("pro");
        await screen.GetByLabel("Focus target").FocusAsync();
        await Expect.That(screen.GetByLabel("Focus target")).ToBeFocusedAsync();
        await Expect.That(screen.GetByLabel("City")).Not.ToBeFocusedAsync(timeout: TimeSpan.FromMilliseconds(500));
        await submit.HoverAsync();
        await screen.GetByTestId("drag").DragToAsync(screen.GetByTestId("drop"));
        await submit.ScrollIntoViewAsync();
        await screen
            .GetByRole("list", "Feed")
            .SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Down,
                    Distance = 0.25,
                    Duration = TimeSpan.FromMilliseconds(1500),
                }
            );
        await screen.GetByRole("list", "Feed").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Left });
        await screen.GetByRole("button", "Increment").TapAsync();
        await screen.GetByRole("button", "Increment").TapAsync();
        await Expect.That(screen.GetByRole("status", "Count")).ToHaveTextAsync("2");
        await screen.GetByRole("button", "Bold").TapAsync();
        await Expect
            .That(screen.GetByRole("button", new RoleOptions { Name = "Bold", Pressed = true }))
            .ToBeVisibleAsync();

        var dragged = Assert.Single(scene.Performs, performed => performed.Action is LocatorAction.DragTo);
        var dropNode = ((LocatorAction.DragTo)dragged.Action).Target;
        Assert.Equal("drop", dropNode.Id);
        Assert.Equal(
            new (string, LocatorAction)[]
            {
                ("submit", new LocatorAction.Tap()),
                ("submit", new LocatorAction.Tap(Pointer: TapPointer.Mouse)),
                ("submit", new LocatorAction.DoubleTap()),
                ("submit", new LocatorAction.DoubleTap(Pointer: TapPointer.Mouse)),
                ("submit", new LocatorAction.SecondaryTap()),
                ("submit", new LocatorAction.LongPress()),
                ("submit", new LocatorAction.LongPress(TimeSpan.FromMilliseconds(800))),
                ("email", new LocatorAction.Fill("ada@example.test", Sensitive: false)),
                ("email", new LocatorAction.Clear()),
                ("city", new LocatorAction.Focus()),
                ("city", new LocatorAction.Focus()),
                ("city", new LocatorAction.Press("Backspace")),
                ("city", new LocatorAction.Press("Shift+Tab")),
                ("city", new LocatorAction.Press("$")),
                ("notify", new LocatorAction.Check()),
                ("notify", new LocatorAction.Uncheck()),
                ("plan", new LocatorAction.Select("Pro")),
                ("plan", new LocatorAction.Select("team")),
                ("plan", new LocatorAction.Select(new SelectOption { Label = "Team" })),
                ("plan", new LocatorAction.Select(new SelectOption { Value = "free" })),
                ("plan", new LocatorAction.Select(new SelectOption { Index = 1 })),
                ("focus-target", new LocatorAction.Focus()),
                ("submit", new LocatorAction.Hover()),
                ("drag", new LocatorAction.DragTo(dropNode)),
                ("submit", new LocatorAction.ScrollIntoView()),
                ("feed", new LocatorAction.Swipe(ScrollDirection.Down, 0.25, TimeSpan.FromMilliseconds(1500))),
                ("feed", new LocatorAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400))),
                ("increment", new LocatorAction.Tap()),
                ("increment", new LocatorAction.Tap()),
                ("bold", new LocatorAction.Tap()),
            },
            scene.Performs
        );
        Assert.Equal([("Wa", false), ("r", false), ("s", false)], scene.Typed);
        session.Complete();
        await session.DisposeAsync();

        var steps = report.LastAttempt()["steps"]!.AsArray();
        var apis = steps.Select(each => (string)each!["api"]!).ToList();
        Assert.All(
            new[]
            {
                "locator.tap",
                "locator.doubleTap",
                "locator.secondaryTap",
                "locator.longPress",
                "locator.hover",
                "locator.dragTo",
                "locator.swipe",
                "locator.fill",
                "locator.clear",
                "locator.pressSequentially",
                "locator.press",
                "locator.check",
                "locator.uncheck",
                "locator.selectOption",
                "locator.focus",
                "locator.scrollIntoView",
            },
            api => Assert.Contains(api, apis)
        );
        Assert.Equal("getByLabel(\"Email\")", (string)report.Step("locator.fill")["label"]!);
        Assert.Equal("getByLabel(\"City\")", (string)report.Step("locator.pressSequentially")["label"]!);
    }

    [Fact]
    public async Task Routes_navigation_restart_and_storage_clearing_to_the_session_hooks()
    {
        using var scene = ReferenceScene.Create(open: false);
        var engine = new ScriptedEngine(scene);
        using var report = new ReportDirectory();
        await using var session = await StartAsync(engine, report);
        await session.Screen.NavigateAsync("/");
        await session.Screen.NavigateAsync("/settings");
        await session.Screen.BackAsync();
        await session.App.OpenAsync(new AppOpenOptions { Restart = true });
        await session.Context.Storage.ClearAsync();
        await session.App.OpenAsync();
        await Expect.That(session.Screen.GetByRole("button", "Submit")).ToBeVisibleAsync();
        // screen.navigate hands the path to the engine as written; the reopen after a restart or a storage clear opens the base URL itself.
        Assert.Equal(
            ["open /", "open /settings", "back", "restart", "open " + BaseUrl + "/", "reset", "open " + BaseUrl + "/"],
            engine.SessionCalls
        );
        session.Complete();
        await session.DisposeAsync();

        Assert.Equal(
            ["screen.navigate", "screen.navigate", "screen.back", "app.open", "context.storage.clear", "app.open"],
            report.LastAttempt()["steps"]!
                .AsArray()
                .Select(each => (string)each!["api"]!)
                .Where(api =>
                    api.StartsWith("app.", StringComparison.Ordinal)
                    || api is "screen.back" or "screen.navigate" or "context.storage.clear"
                )
        );
    }

    private static Task<E2ESession> StartAsync(ScriptedEngine engine, ReportDirectory report)
    {
        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                ResultsDirectory = report.Results,
                EngineHandle = engine.Handle,
                BaseUrl = BaseUrl,
                TestTitle = "scripted actions",
                CacheEnabled = false,
            }
        );
    }
}
