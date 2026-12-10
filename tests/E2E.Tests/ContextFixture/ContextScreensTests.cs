// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('context.screens')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class ContextScreensTests
{
    [Fact]
    public async Task Lists_the_screens_in_engine_order_the_first_being_the_screen_fixture_one_object_per_screen()
    {
        await using var windowed = await Windowed.StartAsync();
        var context = windowed.Context;
        Assert.Equal([windowed.Session.Screen], await context.ScreensAsync());
        Assert.Same(windowed.Session.Screen, (await context.ScreensAsync())[0]);

        windowed.Windows.Add("Receipt");
        windowed.Windows.Add("Help");
        var listed = await context.ScreensAsync();

        Assert.Equal(["Main", "Receipt", "Help"], await Windowed.Titles(listed));
        Assert.Same(windowed.Session.Screen, listed[0]);
        var again = await context.ScreensAsync();
        Assert.Equal(3, again.Count);
        for (var index = 0; index < again.Count; index++)
        {
            Assert.Same(listed[index], again[index]);
        }

        Assert.NotSame(listed[1], listed[2]);
    }

    [Fact]
    public async Task Puts_the_screen_fixture_first_whatever_order_the_engine_lists_in()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Receipt");
        windowed.Windows.Add("Help");
        // An engine that lists by window serial, where the first screen is not the lowest.
        windowed.Windows.Relist(open => [.. open.Reverse()]);

        var listed = await windowed.Context.ScreensAsync();

        Assert.Same(windowed.Session.Screen, listed[0]);
        Assert.Equal(["Main", "Help", "Receipt"], await Windowed.Titles(listed));
        Assert.Same(
            windowed.Session.Screen,
            (await windowed.Context.ScreensAsync(new ScreenMatcher { Title = new Regex("Main|Help") }))[0]
        );
    }

    [Fact]
    public async Task Refuses_a_screen_the_engine_lists_under_the_id_that_names_the_first_screen()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Popup");
        windowed.Windows.Relist(open =>
            [.. open.Select(screen => screen.First ? screen : screen with { Id = OperationContext.FirstScreen })]
        );

        var error = await Assert.ThrowsAsync<EngineException>(() => windowed.Context.ScreensAsync());

        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal(
            $"engine {windowed.Fake.Handle.Name} reported a screen with the id \"first\", which names the first screen wherever a screen id goes and is never an id; the engine must give the screen another id",
            error.Message
        );
    }

    // Partial: upstream also refuses an unknown option and a title that is neither a string nor a RegExp; `ScreenMatcher` types both, and a global
    // RegExp carries no state in .NET, so only the filtering is checked.
    [Fact]
    public async Task Partial_Filters_by_title_a_string_whole_and_a_RegExp_tested()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Receipt");
        windowed.Windows.Add("Receipt 2");
        var context = windowed.Context;
        var listed = await context.ScreensAsync();
        var (receipt, second) = (listed[1], listed[2]);

        Assert.Equal([receipt], await context.ScreensAsync(new ScreenMatcher { Title = "Receipt" }));
        Assert.Same(receipt, (await context.ScreensAsync(new ScreenMatcher { Title = "Receipt" }))[0]);
        var matched = await context.ScreensAsync(new ScreenMatcher { Title = new Regex("^Receipt") });
        Assert.Equal(2, matched.Count);
        Assert.Same(receipt, matched[0]);
        Assert.Same(second, matched[1]);
        Assert.Same(
            windowed.Session.Screen,
            (await context.ScreensAsync(new ScreenMatcher { Title = "Main" }))[0]
        );
        Assert.Empty(await context.ScreensAsync(new ScreenMatcher { Title = "receipt" }));
        Assert.Equal([receipt], await context.ScreensAsync(new ScreenMatcher { Title = new Regex("^Receipt$") }));
    }

    // Partial: upstream also refuses a url that is neither a string nor a RegExp, which `ScreenMatcher` types.
    [Fact]
    public async Task Partial_Filters_by_url_with_the_title_when_both_are_given_and_matches_no_screen_that_has_no_URL()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Receipt");
        windowed.Windows.Add("Receipt");
        var context = windowed.Context;
        var listed = await context.ScreensAsync();
        var (receipt, second) = (listed[1], listed[2]);
        Assert.Empty(await context.ScreensAsync(new ScreenMatcher { Url = new Regex("receipt") }));

        windowed.Windows.Relist(open =>
            [
                .. open.Select(
                    (each, index) => index == 0 ? each : each with { Location = $"https://shop.test/receipt/{index}" }
                ),
            ]
        );

        Assert.Equal([second], await context.ScreensAsync(new ScreenMatcher { Url = "https://shop.test/receipt/2" }));
        Assert.Equal([receipt, second], await context.ScreensAsync(new ScreenMatcher { Url = new Regex("/receipt/") }));
        Assert.Equal(
            [receipt],
            await context.ScreensAsync(new ScreenMatcher { Title = "Receipt", Url = new Regex("1$") })
        );
        Assert.Empty(await context.ScreensAsync(new ScreenMatcher { Title = "Main", Url = new Regex("receipt") }));
    }
}
