// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('a screen of the context')</c> of <c>context-fixture.test.ts</c> (e2e-inc/e2e#2689).</summary>
public sealed class AScreenOfTheContextTests
{
    private static readonly ActionOptions Short = new() { Timeout = TimeSpan.FromMilliseconds(50) };

    private static string[] MethodsWithoutListings(FakeScreensEngine fake) =>
        [
            .. fake
                .Operations.Select(operation => operation.Method)
                .Where(method => !method.StartsWith("screens.list", StringComparison.Ordinal)),
        ];

    [Fact]
    public async Task Names_itself_on_every_engine_call_it_makes()
    {
        await using var windowed = await Windowed.StartAsync();
        var id = windowed.Windows.Add("Popup");
        var popup = (await windowed.Context.ScreensAsync())[1];
        windowed.Fake.Forget();

        await popup.GetByRole("button").TapAsync();
        await popup.TreeAsync();

        Assert.Equal(
            ["locate", "perform(node-1,tap)", "observe"],
            windowed.Fake.Operations.Select(operation => operation.Method)
        );
        Assert.Equal([id], windowed.Fake.Operations.Select(operation => operation.Screen).Distinct());
    }

    [Fact]
    public async Task Reads_its_title_and_whether_it_closed_from_the_engine_and_activates_and_closes_by_its_id()
    {
        await using var windowed = await Windowed.StartAsync();
        var (fake, windows) = (windowed.Fake, windowed.Windows);
        var id = windows.Add("Popup");
        var listed = await windowed.Context.ScreensAsync();
        var (first, popup) = (listed[0], listed[1]);
        Assert.Equal(new[] { "Main", "Popup" }, new[] { await first.TitleAsync(), await popup.TitleAsync() });
        Assert.Equal(new[] { false, false }, new[] { await first.IsClosedAsync(), await popup.IsClosedAsync() });
        Assert.Equal(new[] { true, false }, new[] { await first.IsActiveAsync(), await popup.IsActiveAsync() });

        await popup.ActivateAsync();
        Assert.Equal([false, true], windows.List().Select(screen => screen.Active));
        Assert.Equal(new[] { false, true }, new[] { await first.IsActiveAsync(), await popup.IsActiveAsync() });
        // The first screen is named by the constant, not by its id: it is another one after a relaunch.
        await ((WindowScreen)windowed.Session.Screen).ActivateAsync();
        Assert.Equal([true, false], windows.List().Select(screen => screen.Active));
        await popup.CloseAsync();
        Assert.Equal(
            [$"screens.activate({id})", $"screens.activate({OperationContext.FirstScreen})", $"screens.close({id})"],
            MethodsWithoutListings(fake)
        );
        Assert.Equal(["screen.activate:passed", "screen.activate:passed", "screen.close:passed"], windowed.Apis());

        Assert.True(await popup.IsClosedAsync());
        Assert.False(await popup.IsActiveAsync());
        var title = await Assert.ThrowsAsync<TestException>(() => popup.TitleAsync());
        Assert.Equal("ACTION_FAILED", title.Code);
        Assert.Contains("the screen has closed", title.Message, StringComparison.Ordinal);
        Assert.Equal([first], await windowed.Context.ScreensAsync());
        var activate = await Assert.ThrowsAsync<TestException>(() => popup.ActivateAsync());
        Assert.Equal("ACTION_FAILED", activate.Code);
    }

    [Fact]
    public async Task Closes_a_screen_that_has_closed_already_as_a_no_op_the_first_screen_too()
    {
        await using var windowed = await Windowed.StartAsync();
        var id = windowed.Windows.Add("Popup");
        var popup = (await windowed.Context.ScreensAsync())[1];
        await popup.CloseAsync();
        await popup.CloseAsync();
        var first = (WindowScreen)windowed.Session.Screen;
        await first.CloseAsync();
        await first.CloseAsync();

        Assert.Equal(
            [$"screens.close({id})", $"screens.close({OperationContext.FirstScreen})"],
            windowed
                .Fake.Operations.Select(operation => operation.Method)
                .Where(method => method.StartsWith("screens.close", StringComparison.Ordinal))
        );
        Assert.Equal(
            ["screen.close:passed", "screen.close:passed", "screen.close:passed", "screen.close:passed"],
            windowed.Apis()
        );
    }

    [Fact]
    public async Task Forgets_what_it_remembered_of_a_screen_once_the_screen_closed_or_is_no_longer_listed()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Actions = ["tap", "swipe"] });
        var (fake, windows) = (windowed.Fake, windowed.Windows);
        var id = windows.Add("Popup");
        var other = windows.Add("Other");
        var listed = await windowed.Context.ScreensAsync();
        var (popup, last) = (listed[1], listed[2]);

        // The engine calls a viewport swipe on a screen makes: an observation first only when the session holds no root of that screen.
        async Task<string[]> SwipeCalls(WindowScreen screen)
        {
            fake.Forget();
            await screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Up });
            return [.. fake.Operations.Select(operation => operation.Method.Split('(')[0])];
        }

        await popup.TreeAsync();
        await last.TreeAsync();
        Assert.Equal(["perform"], await SwipeCalls(popup));
        Assert.Equal(["perform"], await SwipeCalls(last));

        // Nothing is held of a closed screen: the session reads it again, which the engine refuses, and swipes no root it remembered.
        await popup.CloseAsync();
        fake.Forget();
        var swipe = await Assert.ThrowsAsync<TestException>(() =>
            popup.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Up })
        );
        Assert.Equal("ACTION_FAILED", swipe.Code);
        Assert.Equal(["observe"], fake.Operations.Select(operation => operation.Method.Split('(')[0]));

        windows.Relist(open => [.. open.Where(screen => screen.Id != other)]);
        await windowed.Context.ScreensAsync();
        windows.Relist(open => open);
        Assert.Equal(["observe", "perform"], await SwipeCalls(last));
        Assert.NotEqual(id, other);
    }

    [Fact]
    public async Task Refuses_a_locator_another_screen_made_and_takes_one_that_names_no_screen()
    {
        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { Fixtures = true });
        windowed.Windows.Add("Popup");
        var screen = windowed.Session.Screen;
        var popup = (await windowed.Context.ScreensAsync())[1];

        var drag = await Assert.ThrowsAsync<TestException>(() =>
            screen.GetByRole("button").DragToAsync(popup.GetByRole("button"))
        );
        var or = Assert.Throws<TestException>(() => popup.GetByRole("button").Or(screen.GetByRole("button")));
        var scroll = await Assert.ThrowsAsync<TestException>(() =>
            popup.ScrollUntilVisibleAsync(screen.GetByRole("button"))
        );
        Assert.All([drag, or, scroll], error =>
        {
            Assert.Equal("INVALID_LOCATOR", error.Code);
            Assert.Contains("belongs to another screen", error.Message, StringComparison.Ordinal);
        });

        // A mask resolves on the screen the screenshot is of, so one from another screen would cover the wrong element.
        var store = new ScreenshotContext
        {
            ProjectRoot = Path.GetTempPath(),
            TargetName = ScreenPinningSession.Target,
            PathTemplate = "{arg}",
            Title = "popup",
            TitlePath = ["popup"],
            TitleShared = false,
            ResultsDirectory = Path.GetTempPath(),
            Tolerance = ScreenshotTolerance.Default.Tolerance,
            Scale = ScreenshotScale.Css,
            Observe = (_, _, _) => throw new InvalidOperationException(),
        };
        ScreenshotAssertion.ScreenshotCall Masked(Locator mask) =>
            ScreenshotAssertion.ParseScreenshotCall(
                "toHaveScreenshot",
                popup,
                store,
                null,
                "popup",
                new ScreenScreenshotOptions { Mask = [mask] }
            );
        var masked = Assert.Throws<TestException>(() => Masked(screen.GetByRole("button")));
        Assert.Equal("INVALID_LOCATOR", masked.Code);
        Assert.Contains("belongs to another screen", masked.Message, StringComparison.Ordinal);
        Assert.Single(Masked(popup.GetByText("Submit")).Masks);

        // An engine fixture's locator is on the active screen, whichever that is, so it goes with any screen.
        var gadget = new FakeGadget(windowed.Fake.FixtureContext!);
        _ = popup.GetByRole("button").Or(gadget.Frame().GetByRole("button"));
        _ = popup.GetByRole("button").Or(popup.GetByText("Submit"));
    }
}
