// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>
/// .NET-only: the port's <see cref="AppLogStore.SettleAsync"/> stands in for upstream's <c>settle</c>, waiting for the replays a
/// <c>Subscribe</c> started. A replay's deliveries can wait behind a delivery another thread is making, so the replay must still count as
/// unsettled until those entries are handed to the listener, not only until it queued them.
/// </summary>
public sealed class SubscribeReplayTests
{
    private static AppLogEntry Info(string text) => new(AppLogSource.Console, AppLogLevel.Info, text);

    [Fact]
    [SlopwatchSuppress(
        "SW004",
        "The pause proves SettleAsync has not finished while another thread's delivery holds the replay back"
    )]
    public async Task Settles_a_replay_only_after_the_entries_it_holds_were_delivered()
    {
        var attempt = AppLogsAttempt.Open();
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var blocker = attempt.App.Logs.Subscribe(_ =>
        {
            entered.Set();
            release.Wait();
        });
        await attempt.Steps.AppLogs.SettleAsync();
        var pushing = Task.Run(() => attempt.Report(Info("held")));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
        var seen = new List<string>();
        using var subscription = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        var settle = attempt.Steps.AppLogs.SettleAsync();
        try
        {
            await Task.Delay(50);
            Assert.False(settle.IsCompleted, "SettleAsync finished before the replay was delivered");
        }
        finally
        {
            release.Set();
        }

        await pushing;
        await settle;
        Assert.Equal(["held"], seen);
    }
}
