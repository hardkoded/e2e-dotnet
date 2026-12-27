// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AppLogs;

/// <summary>Upstream's <c>describe('subscribe')</c> (<c>packages/e2e/tests/unit/app-logs.test.ts</c>).</summary>
public sealed class SubscribeTests
{
    private static AppLogEntry Info(string text) => new(AppLogSource.Console, AppLogLevel.Info, text);

    [Fact]
    public async Task Replays_what_the_view_holds_then_hands_over_each_new_entry_until_unsubscribed()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(Info("one"));
        attempt.Report(Info("two"));
        var seen = new List<string>();
        var unsubscribe = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        Assert.Equal(["one", "two"], seen);
        attempt.Report(Info("three"));
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "not a log"));
        Assert.Equal(["one", "two", "three"], seen);
        unsubscribe.Dispose();
        unsubscribe.Dispose();
        attempt.Report(Info("four"));
        Assert.Equal(["one", "two", "three"], seen);
    }

    [Fact]
    public async Task Replays_only_what_a_watch_holds()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "old"));
        var watched = attempt.App.Errors.Watch();
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "new"));
        var seen = new List<AppError>();
        using var subscription = watched.Subscribe(seen.Add);
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(new AppLogEntry(AppLogSource.Error, AppLogLevel.Error, "newer"));
        Assert.Equal(["new", "newer"], AppLogsAttempt.Messages(seen));
    }

    [Fact]
    public async Task Stops_when_its_signal_aborts_and_never_calls_the_listener_for_a_signal_aborted_already()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(Info("held"));
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var never = new List<string>();
        var unsubscribe = attempt.App.Logs.Subscribe(entry => never.Add(entry.Text), aborted.Token);
        unsubscribe.Dispose();

        using var controller = new CancellationTokenSource();
        var seen = new List<string>();
        using var subscription = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text), controller.Token);
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("live"));
        await controller.CancelAsync();
        attempt.Report(Info("too late"));
        Assert.Empty(never);
        Assert.Equal(["held", "live"], seen);
    }

    [Fact]
    public async Task Stops_replaying_when_the_listener_aborts_its_own_signal()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(Info("one"));
        attempt.Report(Info("two"));
        using var controller = new CancellationTokenSource();
        var seen = new List<string>();
        using var subscription = attempt.App.Logs.Subscribe(
            entry =>
            {
                seen.Add(entry.Text);
                controller.Cancel();
            },
            controller.Token
        );
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("three"));
        Assert.Equal(["one"], seen);
    }

    [Fact]
    public async Task Keeps_delivering_past_a_listener_that_throws_to_it_and_to_the_others()
    {
        var attempt = AppLogsAttempt.Open();
        var seen = new List<string>();
        using var throwing = attempt.App.Logs.Subscribe(entry =>
        {
            seen.Add($"throwing {entry.Text}");
            throw new InvalidOperationException("listener bug");
        });
        using var steady = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("one"));
        attempt.Report(Info("two"));
        Assert.Equal(["throwing one", "one", "throwing two", "two"], seen);
    }

    [Fact]
    public async Task Delivers_an_entry_once_to_a_listener_that_another_listener_subscribes_while_that_entry_is_delivered()
    {
        var attempt = AppLogsAttempt.Open();
        var seen = new List<string>();
        var subscribed = false;
        var inner = new List<IDisposable>();
        using var outer = attempt.App.Logs.Subscribe(_ =>
        {
            if (subscribed)
            {
                return;
            }

            subscribed = true;
            inner.Add(attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text)));
        });
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("one"));
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("two"));
        Assert.Equal(["one", "two"], seen);
        inner.ForEach(each => each.Dispose());
    }

    [Fact]
    public async Task Lets_a_listener_stop_itself_with_what_subscribe_returned_from_the_first_entry_it_replays()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(Info("one"));
        attempt.Report(Info("two"));
        var seen = new List<string>();
        IDisposable? stop = null;
        // The replay runs on a pool thread: holding it until `stop` holds what `Subscribe` returned keeps the order of upstream's test.
        using var release = new ManualResetEventSlim();
        attempt.Steps.AppLogs.HoldReplays(release);
        stop = attempt.App.Logs.Subscribe(entry =>
        {
            seen.Add(entry.Text);
            stop!.Dispose();
        });
        release.Set();
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("three"));
        Assert.Equal(["one"], seen);
    }

    [Fact]
    public async Task Hands_every_listener_the_entries_in_the_order_the_stream_holds_them_when_a_listener_logs_while_it_runs()
    {
        var attempt = AppLogsAttempt.Open();
        var first = new List<string>();
        var second = new List<string>();
        using var logging = attempt.App.Logs.Subscribe(entry =>
        {
            first.Add(entry.Text);
            if (entry.Text == "one")
            {
                attempt.Report(Info("two"));
            }
        });
        using var other = attempt.App.Logs.Subscribe(entry => second.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("one"));
        Assert.Equal(["one", "two"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
        Assert.Equal(["one", "two"], first);
        Assert.Equal(["one", "two"], second);
    }

    [Fact]
    public async Task Delivers_once_an_entry_that_arrives_while_it_replays_or_before_it_replays_after_the_ones_before_it()
    {
        var attempt = AppLogsAttempt.Open();
        attempt.Report(Info("held"));
        var seen = new List<string>();
        // The replay runs on a pool thread: holding it until the entry before the replay arrives keeps the order of upstream's test.
        using var release = new ManualResetEventSlim();
        attempt.Steps.AppLogs.HoldReplays(release);
        using var subscription = attempt.App.Logs.Subscribe(entry =>
        {
            seen.Add(entry.Text);
            if (entry.Text == "held")
            {
                attempt.Report(Info("during the replay"));
            }
        });
        attempt.Report(Info("before the replay"));
        Assert.Empty(seen);
        release.Set();
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("live"));
        Assert.Equal(["held", "before the replay", "during the replay", "live"], seen);
    }

    [Fact]
    public async Task Replays_every_entry_the_view_held_when_subscribe_was_called_though_a_new_entry_pushes_the_oldest_out_before_the_replay()
    {
        var attempt = AppLogsAttempt.Open();
        for (var index = 1; index <= 500; index++)
        {
            attempt.Report(Info($"entry {index}"));
        }

        var seen = new List<string>();
        using var release = new ManualResetEventSlim();
        attempt.Steps.AppLogs.HoldReplays(release);
        using var subscription = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        attempt.Report(Info("entry 501"));
        release.Set();
        await attempt.Steps.AppLogs.SettleAsync();
        Assert.Equal(Enumerable.Range(1, 501).Select(index => $"entry {index}"), seen);
    }

    [Fact]
    public async Task Ends_with_the_attempt_which_keeps_what_it_held_readable()
    {
        var attempt = AppLogsAttempt.Open();
        var seen = new List<string>();
        using var subscription = attempt.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        attempt.Report(Info("during"));
        attempt.Steps.AppLogs.Close();
        attempt.Report(Info("after the end"));
        Assert.Equal(["during"], seen);
        Assert.Equal(["during"], AppLogsAttempt.Texts(await attempt.App.Logs.SnapshotAsync()));
        var late = new List<string>();
        using var later = attempt.App.Logs.Subscribe(entry => late.Add(entry.Text));
        await attempt.Steps.AppLogs.SettleAsync();
        Assert.Equal(["during"], late);
    }
}
