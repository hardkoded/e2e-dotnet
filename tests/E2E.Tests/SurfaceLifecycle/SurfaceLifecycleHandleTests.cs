// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Dialogs;

namespace E2E.Tests.SurfaceLifecycle;

/// <summary>
/// Upstream's <c>keeps a late %s failure on the handle that registered it</c> (<c>packages/web/tests/unit/surface-lifecycle.test.ts</c>,
/// tester-army/e2e#2991). The port models the two handles as two <see cref="BackgroundHandlers"/> report sinks: the handle that
/// registered the handler reports the failure as an <c>error</c> event and holds it for its own pending errors, the next handle
/// reports none and its pending errors stay empty, so a step over it is clean.
/// Not ported: the route variant, which needs a route handler over a fake browser.
/// </summary>
public sealed class SurfaceLifecycleHandleTests
{
    [Fact]
    public async Task Keeps_a_late_dialog_handler_failure_on_the_handle_that_registered_it()
    {
        List<Exception> openedReported = [];
        List<Exception> nextReported = [];
        var openedPending = new PendingErrors();
        var nextPending = new PendingErrors();

        var openedHandlers = new BackgroundHandlers(error =>
        {
            openedReported.Add(error);
            openedPending.Report(error);
        });
        var router = new DialogRouter(openedHandlers);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        router.Add(
            (DialogHandler)(
                async _ =>
                {
                    await release.Task;
                    throw new TestException("ASSERTION_FAILED", "old handler failed");
                }
            )
        );
        var pending = router.DispatchAsync(new FakeNativeDialog());

        release.SetResult();
        await pending;

        var error = Assert.Single(openedReported);
        Assert.Contains("old handler failed", error.Message, StringComparison.Ordinal);
        Assert.Empty(nextReported);
        Assert.True(openedPending.Waiting);
        Assert.False(nextPending.Waiting);
        var clean = await nextPending.StepAsync(OperationContext.Test, _ => Task.FromResult("clean"), true);
        Assert.Equal("clean", clean);
    }
}
