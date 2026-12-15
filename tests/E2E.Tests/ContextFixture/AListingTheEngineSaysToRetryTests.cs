// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;
using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('a listing the engine says to retry')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class AListingTheEngineSaysToRetryTests
{
    /// <summary>Fails the next <paramref name="failures"/> listings with <paramref name="error"/>, then answers.</summary>
    private static void Failing(FakeScreens windows, int failures, Func<Exception> error)
    {
        var left = failures;
        windows.Relist(open =>
        {
            if (left == 0)
            {
                return open;
            }

            left--;
            throw error();
        });
    }

    private static Exception Stale() =>
        new EngineException("NODE_STALE", "a window closed while the windows were listed", retryable: true);

    private static int Listings(FakeScreensEngine fake) => fake.OperationsOf("screens.list").Count;

    [Fact]
    public async Task Is_asked_again_for_screens_a_screens_own_reads_and_waitForScreen()
    {
        await using var windowed = await Windowed.StartAsync();
        var (fake, context, windows) = (windowed.Fake, windowed.Context, windowed.Windows);
        windows.Add("Popup");
        Failing(windows, 2, Stale);
        Assert.Equal(["Main", "Popup"], await Windowed.Titles(await context.ScreensAsync()));
        Assert.Equal(5, Listings(fake));

        Failing(windows, 1, Stale);
        Assert.Equal("Main", await context.Screen.TitleAsync());
        Failing(windows, 1, Stale);
        Assert.False(await context.Screen.IsClosedAsync());

        Failing(windows, 1, Stale);
        var opened = await context.WaitForScreenAsync(() =>
        {
            Failing(windows, 1, Stale);
            windows.Add("Late");
            return Task.CompletedTask;
        });
        Assert.Equal("Late", await opened.TitleAsync());
    }

    [Fact]
    public async Task Fails_with_the_engines_error_once_the_operations_time_is_up()
    {
        var fake = new FakeScreensEngine(new FakeEngineBehavior { Screens = true });
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(fake.Handle),
                TargetName = ScreenPinningSession.Target,
            }
        );
        fake.Windows!.Relist(_ => throw Stale());
        var started = Stopwatch.StartNew();
        var operation = new OperationContext(OperationOrigin.Test)
        {
            Timeout = TimeSpan.FromMilliseconds(120),
            RunId = "run",
            AttemptId = "attempt",
        };

        var error = await Assert.ThrowsAsync<EngineException>(() => session.Windows.ListAsync(operation));

        Assert.Equal(("NODE_STALE", "a window closed while the windows were listed"), (error.Code, error.Message));
        Assert.True(started.ElapsedMilliseconds < 1_000);
        Assert.True(Listings(fake) > 1);
        // Each later try is told what is left of the budget, not the whole of it.
        var budgets = fake.OperationsOf("screens.list").Select(each => each.Timeout).ToList();
        Assert.Equal(TimeSpan.FromMilliseconds(120), budgets[0]);
        Assert.All(budgets.Skip(1), budget => Assert.True(budget < TimeSpan.FromMilliseconds(120)));
    }

    [Fact]
    public async Task Is_not_asked_again_for_a_failure_the_engine_does_not_call_retryable()
    {
        await using var windowed = await Windowed.StartAsync();
        Failing(windowed.Windows, 1, () => new EngineException("ENGINE_FAILURE", "the window server went away"));

        var error = await Assert.ThrowsAsync<EngineException>(() => windowed.Context.ScreensAsync());

        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Equal(1, Listings(windowed.Fake));
    }
}
