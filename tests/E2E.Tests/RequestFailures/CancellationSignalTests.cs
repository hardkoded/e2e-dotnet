// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Core;
using E2E.Tests.RequestFetchOptions;

namespace E2E.Tests.RequestFailures;

/// <summary>
/// .NET-only: <see cref="CancellationSignal"/> and the reason registry behind it, which have no upstream counterpart because a
/// <see cref="CancellationToken"/> carries no cancel reason.
/// </summary>
public sealed class CancellationSignalTests
{
    [Fact]
    public void Publishes_the_reason_before_any_cancellation_callback_runs_and_keeps_the_first_one()
    {
        using var signal = new CancellationSignal();
        var reason = new InvalidOperationException("first");
        Exception? seenInCallback = null;
        signal.Token.Register(() => seenInCallback = CancelReasons.For(signal.Token));

        signal.Cancel(reason);

        Expect.That(ReferenceEquals(seenInCallback, reason)).ToBe(true);
        Expect.That(ReferenceEquals(signal.Reason, reason)).ToBe(true);
        var second = new InvalidOperationException("second");
        signal.Cancel(second);
        Expect.That(ReferenceEquals(signal.Reason, reason)).ToBe(true);
        Expect.That(ReferenceEquals(CancelReasons.For(signal.Token), reason)).ToBe(true);
    }

    [Fact]
    public async Task Concurrent_cancels_choose_one_reason_for_the_signal_and_the_request_lookup()
    {
        for (var round = 0; round < 50; round++)
        {
            using var signal = new CancellationSignal();
            var reasons = Enumerable
                .Range(0, 8)
                .Select(index => new InvalidOperationException($"reason-{round}-{index}"))
                .ToArray();
            using var start = new ManualResetEventSlim();
            var cancels = reasons
                .Select(reason =>
                    Task.Run(() =>
                    {
                        start.Wait();
                        signal.Cancel(reason);
                    })
                )
                .ToArray();
            start.Set();
            await Task.WhenAll(cancels);

            var winner = signal.Reason;
            Expect.That(winner).Not.ToBeNull();
            Expect.That(reasons.Any(reason => ReferenceEquals(reason, winner))).ToBe(true);
            Expect.That(ReferenceEquals(CancelReasons.For(signal.Token), winner)).ToBe(true);
        }
    }

    [Fact]
    public async Task Timeout_and_manual_cancel_keep_the_same_reason()
    {
        for (var round = 0; round < 50; round++)
        {
            using var signal = CancellationSignal.Timeout(TimeSpan.FromMilliseconds(1));
            var manual = new InvalidOperationException($"manual-{round}");
            var cancelling = Task.Run(() => signal.Cancel(manual));
            var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = signal.Token.Register(() => cancelled.TrySetResult());
            await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await cancelling;

            var reason = signal.Reason;
            Expect.That(reason).Not.ToBeNull();
            Expect.That(ReferenceEquals(CancelReasons.For(signal.Token), reason)).ToBe(true);
            Expect.That(reason is TimeoutException || ReferenceEquals(reason, manual)).ToBe(true);
        }
    }

    [Fact]
    public async Task Keeps_a_pending_calls_reason_after_the_signal_is_disposed()
    {
        await using var silent = new SilentServer();
        var project = RunProject.CreateProject();
        try
        {
            var config = new JsonObject { ["targets"] = new JsonArray(new JsonObject { ["name"] = "api" }) };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config.ToJsonString(),
                    Tests = [new InMemoryTest("disposed signal", async session =>
                        {
                            var reason = new InvalidOperationException("disposed reason");
                            using var signal = new CancellationSignal();
                            var token = signal.Token;
                            var pending = session.Request.GetAsync(silent.Url, null, token);
                            signal.Cancel(reason);
                            signal.Dispose();
                            try
                            {
                                await pending;
                            }
                            catch (APIRequestError caught)
                            {
                                Expect.That(caught.Kind).ToBe(APIRequestErrorKind.Aborted);
                                Expect.That(ReferenceEquals(caught.InnerException, reason)).ToBe(true);
                                return;
                            }

                            throw new InvalidOperationException("The call was expected to fail.");
                        })],
                }
            );
            Expect.That(RunProject.ResultByTitle(outcome, "disposed signal").Attempts[0].Error).ToBeNull();
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public void Dispose_during_a_cancellation_callback_does_not_deadlock()
    {
        using var signal = new CancellationSignal();
        var done = new ManualResetEventSlim(false);
        signal.Token.Register(() =>
        {
            signal.Dispose();
            done.Set();
        });
        signal.Cancel(new InvalidOperationException("reason"));
        Expect.That(done.Wait(5000)).ToBe(true);
        Assert.Throws<ObjectDisposedException>(() => _ = signal.Token);
    }

    [Fact]
    public async Task A_concurrent_cancel_returns_without_waiting_and_disposal_waits_for_every_cancel()
    {
        using var signal = new CancellationSignal();
        var first = new InvalidOperationException("first");
        var inCallback = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        signal.Token.Register(() =>
        {
            inCallback.Set();
            release.Wait(5000);
        });
        try
        {
            var winner = Task.Run(() => signal.Cancel(first));
            Expect.That(inCallback.Wait(5000)).ToBe(true);

            // The losing cancel returns while the winner's callback is still running, and keeps the first reason.
            signal.Cancel(new InvalidOperationException("second"));
            Expect.That(signal.Reason).ToBe(first);

            // Disposal during the running callback is deferred until the winner finishes.
            signal.Dispose();
            release.Set();
            await winner.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Throws<ObjectDisposedException>(() => _ = signal.Token);
        }
        finally
        {
            release.Set();
        }
    }
}
