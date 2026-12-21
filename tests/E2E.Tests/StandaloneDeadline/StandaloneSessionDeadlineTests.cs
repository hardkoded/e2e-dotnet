// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.OpenSession;
using E2E.Tests.ReportJson;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.StandaloneDeadline;

/// <summary>
/// Upstream: packages/e2e/tests/integration/standalone-deadline.test.ts, describe('standalone session deadline'): a bounded standalone session (<c>e2e mcp</c>
/// passes a timeout) times out at its deadline. Partial for 'ends a session closed within its deadline with no failure' (the port releases the session's token at close, so "its signal is aborted afterwards" is not observable; the port checks it was not aborted before) and for 'times out a session closed past its deadline before its timer ran': upstream holds the event loop
/// for 60 ms so the 20 ms timer cannot run; the port moves a fake clock past the deadline without running the timer that is due, which is the same state.
/// </summary>
public sealed class StandaloneSessionDeadlineTests : IAsyncLifetime
{
    private readonly ReportDirectory _report = new();
    private readonly List<global::E2E.StandaloneHost> _workers = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        try
        {
            foreach (var opened in _workers)
            {
                await opened.CloseAsync();
            }
        }
        finally
        {
            _report.Dispose();
        }
    }

    private async Task<global::E2E.StandaloneHost> OpenOnAsync(HostFakeEngine engine)
    {
        var opened = await Standalone.OpenWorkerAsync(
            new StandaloneHostOptions
            {
                EngineHandle = EngineHandleAdapter.ToHandle(engine),
                TargetName = "fake",
                ProjectRoot = _report.Output,
                Env = new Dictionary<string, string?>(),
            }
        );
        _workers.Add(opened);
        return opened;
    }

    private E2ESessionOptions Options(HostFakeEngine engine, TimeSpan timeout, TimeProvider? clock = null) =>
        new()
        {
            ResultsDirectory = _report.Results,
            ProjectRoot = _report.Output,
            TargetName = "fake",
            EngineHandle = EngineHandleAdapter.ToHandle(engine),
            CacheEnabled = false,
            TestTitle = "deadline",
            TestTimeout = timeout,
            Clock = clock ?? TimeProvider.System,
        };

    [Fact]
    public async Task Cuts_an_operation_the_engine_never_finishes_when_its_timer_fires_then_opens_the_next_session()
    {
        var engine = new HostFakeEngine { OnPerform = (_, _) => new TaskCompletionSource().Task };
        var opened = await OpenOnAsync(engine);
        var attempt = await opened.OpenAttemptAsync(
            Options(engine, TimeSpan.FromMilliseconds(100)),
            default,
            hosted: true
        );
        var started = DateTimeOffset.UtcNow;

        // The wait is bounded here too, so a regression of the cut fails this test instead of hanging the run.
        var error = await Assert.ThrowsAsync<TestException>(() =>
            attempt.Session.Screen.GetByRole("button", "Submit").ClickAsync().WaitAsync(TimeSpan.FromSeconds(30))
        );

        Assert.Equal("TEST_TIMEOUT", error.Code);
        Assert.True(DateTimeOffset.UtcNow - started < TimeSpan.FromSeconds(5));
        Assert.True(attempt.Session.TimeoutSignal.IsCancellationRequested);
        var failures = await attempt.CloseAsync();
        Assert.Contains(failures, failure =>
            failure is E2EException { Code: "TEST_TIMEOUT" } && failure.Message == "session timed out after 100 ms"
        );
        var next = await opened.OpenAttemptAsync(Options(engine, TimeSpan.FromSeconds(5)), default, hosted: true);
        Assert.Empty(await next.CloseAsync());
    }

    [Fact]
    public async Task Partial_Times_out_a_session_closed_past_its_deadline_before_its_timer_ran()
    {
        var engine = new HostFakeEngine();
        var clock = new FakeTimeProvider();
        var opened = await OpenOnAsync(engine);
        var attempt = await opened.OpenAttemptAsync(
            Options(engine, TimeSpan.FromMilliseconds(20), clock),
            default,
            hosted: true
        );
        // AdjustTime moves the clock without running the timer that is due, which is the state upstream's busy loop leaves.
        clock.AdjustTime(clock.GetUtcNow() + TimeSpan.FromMilliseconds(60));
        Assert.False(attempt.Session.TimeoutSignal.IsCancellationRequested);

        var failure = Assert.IsAssignableFrom<E2EException>(Assert.Single(await attempt.CloseAsync()));

        Assert.Equal("TEST_TIMEOUT", failure.Code);
        Assert.Equal("session timed out after 20 ms", failure.Message);
    }

    [Fact]
    public async Task Partial_Ends_a_session_closed_within_its_deadline_with_no_failure()
    {
        var engine = new HostFakeEngine();
        var opened = await OpenOnAsync(engine);
        var attempt = await opened.OpenAttemptAsync(Options(engine, TimeSpan.FromSeconds(5)), default, hosted: true);

        Assert.False(attempt.Session.TimeoutSignal.IsCancellationRequested);
        Assert.Empty(await attempt.CloseAsync());
    }
}
