// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.EngineTargets;
using E2E.Tests.ReportJson;

namespace E2E.Tests.OpenHostLifecycle;

/// <summary>
/// Upstream's <c>describe('openHost: lifecycle')</c> (<c>tests/integration/open-host-lifecycle.test.ts</c>). The port's host
/// (<c>Standalone.OpenWorkerAsync</c>) is upstream's <c>one-shot</c> worker: it prepares the engine, opens one attempt at a time, and finishes the
/// engine on close. The other <c>it</c> are not ported, because the port has no such feature: they test the hosted kind of upstream's host,
/// which publishes each session for <c>expect.soft</c> and <c>expect.poll</c>, hands out fixtures, and writes a host trace, or they start
/// declared app processes and load a config file, which the port's host leaves to its caller. The first <c>it</c> below is partial because the
/// toy's <c>dispose</c> is the end of an attempt's session; the failed-launch <c>it</c> run over a <see cref="LaunchFailureEngine"/> handle, whose <c>Dispose</c> is the worker's.
/// </summary>
public sealed class OpenHostLifecycleTests : IDisposable
{
    private readonly ReportDirectory _report = new();

    public void Dispose() => _report.Dispose();

    private E2ESessionOptions Options(ToyEngine engine) =>
        new()
        {
            ResultsDirectory = _report.Results,
            TargetName = "kiosk",
            EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
            CacheEnabled = false,
            TestTitle = "cancel opening",
        };

    private StandaloneHostOptions HostOptions(ToyEngine engine) =>
        new()
        {
            EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
            TargetName = "kiosk",
            ProjectRoot = _report.Output,
        };

    /// <summary>
    /// Partial: the toy's <c>dispose</c> is the end of an attempt's session, which never started here, so upstream's count of one worker
    /// disposal has nothing to count. Everything else is checked: the cancel, the single finish, and the closed host.
    /// </summary>
    [Fact]
    public async Task Partial_Host_close_cancels_an_opening_session_and_waits_for_disposal_and_finish_exactly_once()
    {
        var starting = new TaskCompletionSource();
        var toy = new ToyEngine
        {
            OnStart = (_, token) =>
            {
                starting.TrySetResult();
                return Task.Delay(Timeout.Infinite, token);
            },
        };
        var opened = await Standalone.OpenWorkerAsync(HostOptions(toy));
        var opening = opened
            .OpenAttemptAsync(Options(toy))
            .ContinueWith(task => task.IsCompletedSuccessfully ? "opened" : "cancelled", TaskScheduler.Default);
        await starting.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var closes = await Task.WhenAll(opened.CloseAsync(), opened.CloseAsync());

        Assert.Equal("cancelled", await opening);
        Assert.Equal(closes[0], closes[1]);
        Assert.Equal(["prepare", "init", "finish"], toy.Lifecycle);
        var closed = await Assert.ThrowsAsync<EngineException>(() => opened.OpenAttemptAsync(Options(toy)));
        Assert.Equal("WORKER_PROTOCOL", closed.Code);

        // The cancelled opening released the host's slot: another host opens at once.
        var other = new ToyEngine();
        var next = await Standalone.OpenAttemptAsync(Options(other));
        next.Session.Complete();
        Assert.Empty(await next.CloseAsync());
    }

    /// <summary>
    /// Upstream's <c>it('retires the host when a launch cancelled after it opened cannot end its attempt')</c>. The two failed-launch <c>it</c> that follow
    /// it in this class port the commit's other host tests, over an engine handle whose <c>StartAttempt</c> throws and whose <c>EndAttempt</c> throws too.
    /// Not ported: the <c>it('retires the worker when a launch whose fixtures failed cannot end its attempt')</c> calls <c>openWorker</c> with a
    /// <c>launched</c> policy and <c>EngineSessions</c>, which the port's <c>Standalone</c> has no counterpart for (#2976). The commit's <c>core.test.ts</c> <c>it</c> is not ported either, because <c>Launch</c> takes no engine handle (#2975).
    /// </summary>
    [Fact]
    public async Task Retires_the_host_when_a_launch_cancelled_after_it_opened_cannot_end_its_attempt()
    {
        using var controller = new CancellationTokenSource();
        var toy = new ToyEngine
        {
            OnStart = (_, _) =>
            {
                controller.Cancel();
                return Task.CompletedTask;
            },
            OnDispose = () => throw new InvalidOperationException("isolation did not close"),
        };
        var opened = await Standalone.OpenWorkerAsync(HostOptions(toy));
        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            opened.OpenAttemptAsync(Options(toy), controller.Token)
        );
        Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);
        Assert.Equal(["prepare", "init", "dispose", "finish"], toy.Lifecycle);

        var reuse = await Assert.ThrowsAsync<EngineException>(() => opened.OpenAttemptAsync(Options(toy)));
        Assert.Equal("WORKER_PROTOCOL", reuse.Code);
        Assert.Equal(1, toy.Lifecycle.Count(step => step == "init"));
        Assert.Equal(1, toy.Lifecycle.Count(step => step == "finish"));
        var errors = await opened.CloseAsync();
        Assert.Contains("isolation did not close", string.Join("\n", errors.Select(error => error.Message)));
        Assert.Equal(1, toy.Lifecycle.Count(step => step == "finish"));
    }

    /// <summary>
    /// Upstream's launch policy is <c>launched: () => { throw ... }</c> over <c>EngineSessions</c>; the port's is <see cref="AttemptPolicy.Launched"/>.
    /// </summary>
    [Fact]
    public async Task Retires_the_worker_when_a_launch_whose_fixtures_failed_cannot_end_its_attempt()
    {
        var toy = new ToyEngine { OnDispose = () => throw new InvalidOperationException("isolation did not close") };
        var worker = await Standalone.OpenWorkerAsync(
            HostOptions(toy),
            new AttemptPolicy { Launched = _ => throw new InvalidOperationException("fixtures broke") }
        );
        var failed = await Assert.ThrowsAnyAsync<Exception>(() => worker.OpenAttemptAsync(Options(toy)));
        Assert.Contains("fixtures broke", failed.Message);

        var reuse = await Assert.ThrowsAsync<EngineException>(() => worker.OpenAttemptAsync(Options(toy)));
        Assert.Equal("WORKER_PROTOCOL", reuse.Code);
        Assert.Equal(1, toy.Lifecycle.Count(step => step == "init"));
        Assert.Equal(1, toy.Lifecycle.Count(step => step == "dispose"));
        Assert.Contains("isolation did not close", Messages(await worker.CloseAsync()));
    }

    private StandaloneHostOptions HostOptions(LaunchFailureEngine engine) =>
        new()
        {
            EngineHandle = engine.Handle,
            TargetName = "kiosk",
            ProjectRoot = _report.Output,
        };

    private E2ESessionOptions Options(LaunchFailureEngine engine, string title) =>
        new()
        {
            ResultsDirectory = _report.Results,
            TargetName = "kiosk",
            EngineHandle = engine.Handle,
            CacheEnabled = false,
            TestTitle = title,
        };

    private static string Messages(IEnumerable<Exception> errors) =>
        string.Join("\n", errors.Select(error => error.Message));

    [Fact]
    public async Task Retires_the_host_when_a_failed_launch_cannot_end_its_attempt_either()
    {
        var fake = new LaunchFailureEngine(
            onStartAttempt: index =>
                index == 0 ? throw new InvalidOperationException("launch broke") : Task.CompletedTask,
            onEndAttempt: () => throw new InvalidOperationException("isolation did not close")
        );
        var opened = await Standalone.OpenWorkerAsync(HostOptions(fake));

        var failed = await Assert.ThrowsAnyAsync<Exception>(() =>
            opened.OpenAttemptAsync(Options(fake, "broken start and cleanup"))
        );
        Assert.Contains("launch broke", failed.Message);
        Assert.Equal(1, fake.AttemptsStarted);
        Assert.Equal(1, fake.AttemptsEnded);

        var reuse = await Assert.ThrowsAsync<EngineException>(() =>
            opened.OpenAttemptAsync(Options(fake, "unsafe reuse after failed launch"))
        );
        Assert.Equal("WORKER_PROTOCOL", reuse.Code);
        Assert.Equal(1, fake.AttemptsStarted);
        Assert.Equal(1, fake.Disposes);
        Assert.Equal(1, fake.Finishes);
        Assert.Contains("isolation did not close", Messages(await opened.CloseAsync()));
        Assert.Equal(1, fake.Disposes);
    }

    [Fact]
    public async Task Host_close_during_a_failed_launchs_retirement_waits_for_the_launch_to_release_publication()
    {
        var disposing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new LaunchFailureEngine(
            onStartAttempt: _ => throw new InvalidOperationException("launch broke"),
            onEndAttempt: () => throw new InvalidOperationException("isolation did not close"),
            onDispose: async () =>
            {
                disposing.TrySetResult();
                await release.Task;
            }
        );
        var opened = await Standalone.OpenWorkerAsync(HostOptions(fake));
        var replacement = new LaunchFailureEngine();
        var other = await Standalone.OpenWorkerAsync(HostOptions(replacement));
        try
        {
            var opening = opened
                .OpenAttemptAsync(Options(fake, "retiring launch"))
                .ContinueWith(
                    task => task.IsCompletedSuccessfully ? "opened" : task.Exception!.GetBaseException().Message,
                    TaskScheduler.Default
                );
            await disposing.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var closing = opened.CloseAsync();
            release.TrySetResult();

            Assert.Contains("isolation did not close", Messages(await closing));
            var next = await other.OpenAttemptAsync(Options(replacement, "after retired host closed"));
            next.Session.Complete();
            Assert.Empty(await next.CloseAsync());
            Assert.Contains("launch broke", await opening);
        }
        finally
        {
            release.TrySetResult();
            await other.CloseAsync();
        }
    }
}
