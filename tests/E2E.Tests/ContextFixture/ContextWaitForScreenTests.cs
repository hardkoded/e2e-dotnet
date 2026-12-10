// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('context.waitForScreen')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class ContextWaitForScreenTests
{
    private static readonly ActionOptions Short = new() { Timeout = TimeSpan.FromMilliseconds(60) };

    [Fact]
    public async Task Resolves_with_the_screen_that_opened_during_the_trigger_as_a_step()
    {
        await using var windowed = await Windowed.StartAsync();
        var (fake, context, windows) = (windowed.Fake, windowed.Context, windowed.Windows);
        windows.Add("Already open");

        var popup = await context.WaitForScreenAsync(() =>
        {
            windows.Add("Popup");
            return Task.CompletedTask;
        });

        Assert.Equal("Popup", await popup.TitleAsync());
        Assert.NotSame(windowed.Session.Screen, popup);
        Assert.Same(popup, (await context.ScreensAsync())[2]);
        var step = windowed.Session.StepRecords[0];
        Assert.Equal(("context.waitForScreen", StepStatus.Passed), (step.Api, step.Status));
        // Waiting for it made no screen the active one.
        Assert.DoesNotContain(fake.Operations, operation =>
            operation.Method.StartsWith("screens.activate", StringComparison.Ordinal)
        );
        Assert.Equal([true, false, false], windows.List().Select(screen => screen.Active));
    }

    [Fact]
    public async Task Keeps_looking_after_the_trigger_returned_for_a_screen_that_opens_a_little_later()
    {
        await using var windowed = await Windowed.StartAsync();
        var windows = windowed.Windows;

        var popup = await windowed.Context.WaitForScreenAsync(() =>
        {
            _ = Task.Delay(30).ContinueWith(_ => windows.Add("Late"), TaskScheduler.Default);
            return Task.CompletedTask;
        });

        Assert.Equal("Late", await popup.TitleAsync());
    }

    [Fact]
    public async Task Fails_with_ACTION_FAILED_when_no_screen_opens_in_time()
    {
        await using var windowed = await Windowed.StartAsync();

        var error = await Assert.ThrowsAsync<TestException>(() =>
            windowed.Context.WaitForScreenAsync(() => Task.CompletedTask, Short)
        );

        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("no new screen was open in time", error.Message, StringComparison.Ordinal);
        var last = windowed.Session.StepRecords[^1];
        Assert.Equal(("context.waitForScreen", StepStatus.Failed), (last.Api, last.Status));
    }

    [Fact]
    public async Task Stops_at_its_own_timeout_while_the_screens_cannot_be_listed_and_names_that_as_the_cause()
    {
        await using var windowed = await Windowed.StartAsync();
        var unreadable = new EngineException("NODE_STALE", "the screen is locked", retryable: true);
        var started = Stopwatch.StartNew();

        var failed = await Assert.ThrowsAsync<TestException>(() =>
            windowed.Context.WaitForScreenAsync(
                () =>
                {
                    windowed.Windows.Relist(_ => throw unreadable);
                    return Task.CompletedTask;
                },
                Short
            )
        );

        Assert.Equal("ACTION_FAILED", failed.Code);
        Assert.Contains("no new screen was open in time", failed.Message, StringComparison.Ordinal);
        Assert.Same(unreadable, failed.InnerException);
        Assert.True(started.ElapsedMilliseconds < 1_000);
    }

    [Fact]
    public async Task Closes_a_screen_once_when_close_runs_twice_at_the_same_time()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Popup");
        var popup = (await windowed.Context.ScreensAsync())[1];

        await Task.WhenAll(popup.CloseAsync(), popup.CloseAsync());

        Assert.True(await popup.IsClosedAsync());
    }

    [Fact]
    public async Task With_a_matcher_resolves_with_a_screen_that_is_open_already_or_opens_later_without_activating_it()
    {
        await using var windowed = await Windowed.StartAsync();
        var (fake, context, windows) = (windowed.Fake, windowed.Context, windowed.Windows);
        windows.Add("Settings");

        var settings = await context.WaitForScreenAsync(new ScreenMatcher { Title = "Settings" });

        Assert.Same((await context.ScreensAsync())[1], settings);
        _ = Task.Delay(30).ContinueWith(_ => windows.Add("About"), TaskScheduler.Default);
        var about = await context.WaitForScreenAsync(new ScreenMatcher { Title = new Regex("^About") });
        Assert.Equal("About", await about.TitleAsync());
        Assert.DoesNotContain(fake.Operations, operation =>
            operation.Method.StartsWith("screens.activate", StringComparison.Ordinal)
        );
        Assert.Equal(
            ["context.waitForScreen:passed", "context.waitForScreen:passed"],
            windowed.Apis().Where(api => api.StartsWith("context.", StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task With_a_matcher_fails_with_ACTION_FAILED_naming_what_it_waited_for_and_what_was_open()
    {
        await using var windowed = await Windowed.StartAsync();
        windowed.Windows.Add("Popup");

        var error = await Assert.ThrowsAsync<TestException>(() =>
            windowed.Context.WaitForScreenAsync(
                new ScreenMatcher { Title = "Settings", Url = new Regex("settings") },
                Short
            )
        );

        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Equal(
            "context.waitForScreen: no screen with title \"Settings\" and url /settings/ was open in time; open: \"Main\", \"Popup\"",
            error.Message
        );
    }

    // Partial: upstream also refuses a trigger that is no function and an unknown option, which the C# signatures type; what is left is the matcher that
    // names nothing, a refusal that ran no step.
    [Fact]
    public async Task Partial_Refuses_a_matcher_that_names_nothing_before_any_step()
    {
        await using var windowed = await Windowed.StartAsync();

        var error = await Assert.ThrowsAsync<TestException>(() =>
            windowed.Context.WaitForScreenAsync(new ScreenMatcher())
        );

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains("a title or a url", error.Message, StringComparison.Ordinal);
        Assert.Empty(windowed.Session.StepRecords);
    }
}
