// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.TraceReplay;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.AgentObservation;

/// <summary>
/// Port of upstream's "keeps the replay guard for %j when the capture budget expires in the queue" in
/// <c>agent-observation.test.ts</c>: a host whose capture hands the replay's clock to an <see cref="ObservationFeed"/>
/// and advances time by what is left, so the queue times the capture out before the engine is ever asked.
/// </summary>
public sealed class ReplayGuardCaptureBudgetTests
{
    public static TheoryData<string?> Scopes => new() { "/checkout", null };

    [Theory]
    [MemberData(nameof(Scopes))]
    public async Task Keeps_the_replay_guard_when_the_capture_budget_expires_in_the_queue(string? onPath)
    {
        var captures = 0;
        var target = DispatchProxy.Create<ITargetSession, CountingTarget>();
        ((CountingTarget)(object)target).OnObserve = () => captures++;
        var feed = new ObservationFeed(target, TimeProvider.System)
        {
            Options = new ObservationFeedOptions(4_096, 10_000, 0, 0, 0, PixelsAllowed: false),
        };
        var inner = MakeHost([]);
        inner.Time = new AutoAdvanceClock();
        var host = new FeedHost(inner, feed);
        var recorded = new RecordedAction
        {
            Kind = "tap",
            Summary = "pay",
            Role = "button",
            Name = "Pay",
            OnPath = onPath,
        };

        var outcome = await Replay.ReplayTrace(host, [recorded]);

        Assert.False(outcome.Completed);
        Assert.Equal(0, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, outcome.StopReason);
        Assert.Equal(0, captures);
        Assert.Empty(inner.Calls);
    }

    /// <summary>A host whose capture runs the feed's probe with the replay's clock, after the clock runs out (upstream's <c>host.observe</c> override).</summary>
    private sealed class FeedHost(TestHost inner, ObservationFeed feed) : IReplayHost
    {
        public Task<PreparedObservation> ObserveAsync(SettleMode mode) => inner.ObserveAsync(mode);

        public async Task<PreparedObservation> ObserveAsync(
            SettleMode mode,
            RecordedTarget? target,
            ISettleClock? clock
        )
        {
            if (clock is not null && inner.Time is AutoAdvanceClock auto)
            {
                auto.AdvanceBy(TimeSpan.FromMilliseconds(clock.RemainingMs()));
            }

            var observation = await feed.ProbeAsync(mode, inner.Signal, clock).ConfigureAwait(false);
            return global::E2E.AgentObservation.PrepareObservation(
                observation,
                new PrepareObservationOptions
                {
                    Redactor = Redactor.None,
                    MaxBytes = 4_096,
                    PixelsAllowed = false,
                }
            );
        }

        public IExecutorActions Actions => inner.Actions;

        public CancellationToken Signal => inner.Signal;

        public Redactor Redact => inner.Redact;

        public TimeSpan ReplayTimeout => inner.ReplayTimeout;

        public int RemainingMs() => inner.RemainingMs();

        public TimeProvider Time => inner.Time;

        public bool TraceEligible => inner.TraceEligible;

        public bool TryReserve() => inner.TryReserve();

        public void AuthorizeUpload(IReadOnlyList<string> paths) => inner.AuthorizeUpload(paths);

        public Task BeforeAsync() => inner.BeforeAsync();

        public Task SettleAsync(SettleMode mode) => inner.SettleAsync(mode);

        public Task<ReplayToolResult> CallToolAsync(ReplayToolCall call) => inner.CallToolAsync(call);

        public void CommitReplayedTool(CompletedToolCall call) => inner.CommitReplayedTool(call);

        public void MarkActing() => inner.MarkActing();

        public Task CommitAsync(RecordedAction action) => inner.CommitAsync(action);

        public string ScreenPathOf(PreparedObservation screen) =>
            CacheRoute.AppLocation(screen.Location ?? screen.Route, null);
    }

    public class CountingTarget : DispatchProxy
    {
        public Action? OnObserve { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(ITargetSession.ObserveAsync))
            {
                OnObserve?.Invoke();
                return Task.FromResult<SessionObservation>(null!);
            }

            throw new NotSupportedException(targetMethod?.Name);
        }
    }
}
