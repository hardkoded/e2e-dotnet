// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.Dialogs;

/// <summary>Upstream's <c>describe('BackgroundHandlers')</c> (<c>packages/web/tests/unit/dialogs.test.ts</c>).</summary>
public sealed class BackgroundHandlersTests
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task Waits_for_a_tracked_handler_still_running_whose_failure_goes_out_once_it_finishes()
    {
        List<Exception> reported = [];
        var handlers = new BackgroundHandlers(reported.Add);
        var router = new DialogRouter(handlers);
        var waiting = new TaskCompletionSource();
        router.Add(
            (DialogHandler)(
                async dialog =>
                {
                    await dialog.AcceptAsync();
                    await waiting.Task;
                    throw new TestException("ASSERTION_FAILED", "late");
                }
            )
        );
        _ = router.DispatchAsync(new FakeDialog());
        var flushing = handlers.FlushAsync(Budget, CancellationToken.None);
        waiting.SetResult();
        await flushing;
        var error = Assert.IsType<TestException>(Assert.Single(reported));
        Assert.Equal("ASSERTION_FAILED", error.Code);
        await handlers.FlushAsync(Budget, CancellationToken.None);
        Assert.Single(reported);
    }

    [Fact]
    public async Task Fails_closed_with_CLEANUP_TIMEOUT_naming_a_handler_that_outlives_the_budget_and_drops_what_it_throws_later()
    {
        List<Exception> reported = [];
        var handlers = new BackgroundHandlers(reported.Add);
        var router = new DialogRouter(handlers);
        router.Add(
            (DialogHandler)(
                async dialog =>
                {
                    await dialog.AcceptAsync();
                    await Task.Delay(300);
                    throw new TestException("ASSERTION_FAILED", "too late to count");
                }
            )
        );
        var dispatched = router.DispatchAsync(new FakeDialog());
        await handlers.FlushAsync(TimeSpan.FromMilliseconds(20), CancellationToken.None);
        var error = Assert.IsType<InfrastructureException>(Assert.Single(reported));
        Assert.Equal("CLEANUP_TIMEOUT", error.Code);
        Assert.Contains("a dialog handler was still running", error.Message, StringComparison.Ordinal);
        await dispatched;
        await handlers.FlushAsync(Budget, CancellationToken.None);
        Assert.Single(reported);
    }

    [Fact]
    public async Task Waits_only_for_the_paths_running_when_it_was_called_so_one_starting_during_the_wait_is_no_timeout()
    {
        List<Exception> reported = [];
        var handlers = new BackgroundHandlers(reported.Add);
        var first = new TaskCompletionSource();
        handlers.Track("route", first.Task);
        _ = first.Task.ContinueWith(_ => handlers.Track("route", Task.Delay(300)), TaskScheduler.Default);
        var flushing = handlers.FlushAsync(Budget, CancellationToken.None);
        first.SetResult();
        await flushing;
        Assert.Empty(reported);
    }

    [Fact]
    public async Task Reports_a_failure_at_once_ahead_of_handlers_still_running_and_names_every_kind_still_running_at_the_timeout()
    {
        List<Exception> reported = [];
        var handlers = new BackgroundHandlers(reported.Add);
        handlers.Fail(new TestException("ASSERTION_FAILED", "landed in time"));
        handlers.Track("route", new TaskCompletionSource().Task);
        Assert.Equal("ASSERTION_FAILED", Assert.IsType<TestException>(Assert.Single(reported)).Code);

        List<Exception> bareReported = [];
        var bare = new BackgroundHandlers(bareReported.Add);
        bare.Track("route", new TaskCompletionSource().Task);
        bare.Track("dialog", new TaskCompletionSource().Task);
        await bare.FlushAsync(TimeSpan.FromMilliseconds(20), CancellationToken.None);
        Assert.Contains(
            "a dialog and route handler was still running",
            Assert.Single(bareReported).Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Waits_for_a_handler_running_beside_one_that_failed_which_may_still_fail_or_hang()
    {
        List<Exception> reported = [];
        var handlers = new BackgroundHandlers(reported.Add);
        var release = new TaskCompletionSource();
        handlers.Track("dialog", release.Task);
        handlers.Fail(new TestException("ASSERTION_FAILED", "the route handler threw"));

        // A test caught the failure, so the flush waits for the dialog handler still running.
        var flushing = handlers.FlushAsync(Budget, CancellationToken.None);
        await Task.Delay(10);
        Assert.False(flushing.IsCompleted);
        release.SetResult();
        await flushing;
        Assert.Equal("ASSERTION_FAILED", Assert.IsType<TestException>(Assert.Single(reported)).Code);
    }

    [Fact]
    public async Task Never_fails_the_engine_when_its_report_listener_throws()
    {
        var handlers = new BackgroundHandlers(_ => throw new InvalidOperationException("listener failed"));
        handlers.Fail(new TestException("ASSERTION_FAILED", "reported"));
        await handlers.FlushAsync(Budget, CancellationToken.None);
    }

    private sealed class FakeDialog : IDialog
    {
        public string DefaultValue => "";

        public string Message => "Proceed?";

        public IPage Page => throw new NotSupportedException();

        public string Type => "confirm";

        public Task AcceptAsync(string? promptText = null) => Task.CompletedTask;

        public Task DismissAsync() => Task.CompletedTask;
    }
}
