// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Surface;

/// <summary>
/// Ported from <c>describe('BidiSurface budgets')</c> in upstream's <c>packages/bidi/tests/unit/surface.test.ts</c>. A cancellation token
/// carries no reason, so the budget's reason is <see cref="OperationContext.TimeoutSignal"/> here.
/// </summary>
public sealed class BidiSurfaceBudgetsTests
{
    /// <summary>Long enough that the first command goes out before the budget ends on a loaded machine; the stalled answer is what ends it.</summary>
    private const int BudgetMs = 400;

    private const string Done = """{"partitionKey":{}}""";

    private static BrowserCookie Cookie(string name) => new(name, "v", "localhost", "/");

    private static TaskCompletionSource<FakeAnswer> Pending() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task Rejects(Func<Task> run, string code) =>
        Assert.Equal(code, (await Assert.ThrowsAsync<EngineException>(run)).Code);

    private static string? UserContextOf(Sent sent) =>
        sent.Params.TryGetProperty("userContext", out var value) ? value.GetString() : null;

    [Fact]
    public async Task Sends_no_more_cookies_once_the_step_timed_out_and_says_one_may_have_reached_the_browser()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var stalled = Pending();
        fake.Stall("storage.setCookie", stalled);
        await Rejects(
            () => surface.SetCookiesAsync([Cookie("a"), Cookie("b"), Cookie("c")], Fake.Operation(BudgetMs)),
            "ACTION_MAY_HAVE_COMMITTED"
        );
        fake.Unanswer("storage.setCookie");
        stalled.SetResult(FakeAnswer.Success(Done));
        await Task.Delay(20);
        Assert.Single(fake.Calls("storage.setCookie"));
    }

    [Fact]
    public async Task Deletes_no_more_cookies_once_the_step_timed_out()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var stalled = Pending();
        fake.Stall("storage.deleteCookies", stalled);
        await Rejects(
            () => surface.ClearCookiesAsync([Cookie("a"), Cookie("b")], Fake.Operation(BudgetMs)),
            "ACTION_MAY_HAVE_COMMITTED"
        );
        fake.Unanswer("storage.deleteCookies");
        stalled.SetResult(FakeAnswer.Success(Done));
        await Task.Delay(20);
        Assert.Single(fake.Calls("storage.deleteCookies"));
    }

    [Fact]
    public async Task Reads_the_call_timing_out_as_OPERATION_TIMEOUT_before_input_went_out_and_as_ACTION_MAY_HAVE_COMMITTED_after()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var stalled = Pending();
        fake.Stall("storage.setCookie", stalled);
        using var timeout = new CancellationTokenSource();
        var setting = surface.SetCookiesAsync(
            [Cookie("a")],
            OperationContext.Test with
            {
                Signal = timeout.Token,
                TimeoutSignal = timeout.Token,
                Timeout = TimeSpan.FromSeconds(5),
            }
        );
        await Fake.WaitForAsync(() => fake.Calls("storage.setCookie").Count == 1);
        await timeout.CancelAsync();
        await Rejects(() => setting, "ACTION_MAY_HAVE_COMMITTED");

        // The same budget reason on a call that sent nothing: a timeout, not a cancel.
        await Rejects(
            () =>
                surface.CookiesAsync(
                    OperationContext.Test with
                    {
                        Signal = timeout.Token,
                        TimeoutSignal = timeout.Token,
                        Timeout = TimeSpan.FromSeconds(5),
                    }
                ),
            "OPERATION_TIMEOUT"
        );

        // Nothing went out before this call: a cancel is no commit.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Rejects(
            () =>
                surface.CookiesAsync(
                    OperationContext.Test with
                    {
                        Signal = cancelled.Token,
                        Timeout = TimeSpan.FromSeconds(5),
                    }
                ),
            "CANCELLED"
        );
        stalled.SetResult(FakeAnswer.Success(Done));
    }

    [Fact]
    public async Task Shows_and_keeps_no_tab_a_restart_opened_after_its_step_timed_out()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var shown = surface.ShownTab()!.Context;
        var created = Pending();
        fake.Stall("browsingContext.create", created);
        await Rejects(() => surface.RestartAsync(Fake.Operation(BudgetMs)), "ACTION_MAY_HAVE_COMMITTED");
        fake.Unanswer("browsingContext.create");
        created.SetResult(FakeAnswer.Success("""{"context":"late"}"""));
        await Fake.WaitForAsync(() =>
            fake.Calls("browsingContext.close").Any(each => each.Params.GetProperty("context").GetString() == "late")
        );
        Assert.Equal(shown, surface.ShownTab()!.Context);
        Assert.Equal([shown], surface.OpenTabs().Select(tab => tab.Context));
    }

    [Fact]
    public async Task Sizes_the_user_context_in_one_command_and_reports_ACTION_MAY_HAVE_COMMITTED_on_timeout()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        await surface.OpenTabAsync(Fake.Operation());
        var before = fake.Calls("browsingContext.setViewport").Count;
        Assert.Equal(1, before);
        Assert.Equal(["uc1"], UserContexts(fake.Calls("browsingContext.setViewport")[0]));
        var stalled = Pending();
        fake.Stall("browsingContext.setViewport", stalled);
        await Rejects(
            () => surface.ResizeAsync(new ViewportSize { Width = 800, Height = 600 }, Fake.Operation(BudgetMs)),
            "ACTION_MAY_HAVE_COMMITTED"
        );
        fake.Unanswer("browsingContext.setViewport");
        stalled.SetResult(FakeAnswer.Success("{}"));
        await Task.Yield();
        Assert.Equal(before + 1, fake.Calls("browsingContext.setViewport").Count);
        Assert.Equal(["uc1"], UserContexts(fake.Calls("browsingContext.setViewport")[before]));
    }

    private static string[] UserContexts(Sent sent) =>
        [.. sent.Params.GetProperty("userContexts").EnumerateArray().Select(each => each.GetString()!)];

    [Fact]
    public async Task Keeps_the_previous_viewport_when_resize_fails_or_expires_before_sending()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        fake.Answer("browsingContext.setViewport", FakeAnswer.Error("unknown error"));
        await Rejects(
            () => surface.ResizeAsync(new ViewportSize { Width = 800, Height = 600 }, Fake.Operation()),
            "ACTION_MAY_HAVE_COMMITTED"
        );
        fake.Unanswer("browsingContext.setViewport");
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        await Rejects(
            () =>
                surface.ResizeAsync(
                    new ViewportSize { Width = 640, Height = 480 },
                    OperationContext.Test with
                    {
                        Signal = aborted.Token,
                        Timeout = TimeSpan.FromSeconds(5),
                    }
                ),
            "CANCELLED"
        );
        await surface.ResetAsync(Fake.Operation());
        var last = fake.Calls("browsingContext.setViewport")[^1];
        var viewport = last.Params.GetProperty("viewport");
        Assert.Equal(1280, viewport.GetProperty("width").GetInt32());
        Assert.Equal(720, viewport.GetProperty("height").GetInt32());
    }

    [Fact]
    public async Task Waits_for_an_in_flight_user_context_replacement_before_applying_resize()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        var removed = Pending();
        fake.Stall("browser.removeUserContext", removed);
        var resetting = surface.ResetAsync(Fake.Operation());
        await Fake.WaitForAsync(() => fake.Calls("browser.removeUserContext").Count == 1);
        var resizing = surface.ResizeAsync(new ViewportSize { Width = 900, Height = 700 }, Fake.Operation());
        fake.Unanswer("browser.removeUserContext");
        removed.SetResult(FakeAnswer.Success("{}"));
        await Task.WhenAll(resetting, resizing);
        var last = fake.Calls("browsingContext.setViewport")[^1];
        Assert.Equal(["uc3"], UserContexts(last));
        var viewport = last.Params.GetProperty("viewport");
        Assert.Equal(900, viewport.GetProperty("width").GetInt32());
        Assert.Equal(700, viewport.GetProperty("height").GetInt32());
    }

    [Fact]
    public async Task Discards_the_user_context_when_initial_viewport_sizing_fails_during_reset()
    {
        var fake = await Fake.StartAsync();
        var surface = await fake.StartedAsync();
        fake.Answer("browsingContext.setViewport", FakeAnswer.Error("unknown error"));
        await Assert.ThrowsAnyAsync<Exception>(() => surface.ResetAsync(Fake.Operation()));
        fake.Unanswer("browsingContext.setViewport");
        Assert.Equal(["uc1", "uc3"], fake.Calls("browser.removeUserContext").Select(UserContextOf));

        // Subsequent tab creation cannot reuse the unsized context.
        await Rejects(() => surface.OpenTabAsync(Fake.Operation()), "INVALID_STATE");
    }

    [Fact]
    public async Task Removes_the_created_user_context_if_open_is_cancelled_while_setViewport_is_still_pending()
    {
        var fake = await Fake.StartAsync();
        var worker = await fake.StartedWorkerAsync();
        var stalled = Pending();
        fake.Stall("browsingContext.setViewport", stalled);
        using var controller = new CancellationTokenSource();
        var opening = worker.OpenSurfaceAsync(Fake.Listening(signal: controller.Token));
        await Fake.WaitForAsync(() => fake.Calls("browsingContext.setViewport").Count == 1);
        await controller.CancelAsync();
        await Rejects(() => opening, "CANCELLED");

        // Even while `setViewport` never resolves, teardown removes the created user context.
        Assert.Equal(["uc1"], fake.Calls("browser.removeUserContext").Select(UserContextOf));

        // Resolving the stale `setViewport` later does not double-remove the context.
        stalled.SetResult(FakeAnswer.Success("{}"));
        await Task.Yield();
        Assert.Single(fake.Calls("browser.removeUserContext"));
    }
}
