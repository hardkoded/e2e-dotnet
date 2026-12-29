// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EnginePerform;

/// <summary>
/// .NET-only clock with an explicit queue of timers: tests drive it whenever the engine waits, at exact due times, like
/// upstream's <c>vi.useFakeTimers()</c>.
/// </summary>
internal sealed class FakeClock : TimeProvider
{
    private const int IdleMs = 60;

    private readonly Lock _gate = new();
    private readonly List<FakeTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (_gate)
        {
            return _now.UtcTicks;
        }
    }

    public void Advance(int ms) => Advance(TimeSpan.FromMilliseconds(ms));

    /// <summary>Moves the clock without firing timers, as upstream's mocked <c>Date.now</c> does.</summary>
    public void Jump(TimeSpan span)
    {
        lock (_gate)
        {
            _now += span;
        }
    }

    public void Advance(TimeSpan span)
    {
        lock (_gate)
        {
            var target = _now + span;
            if (target > _now)
            {
                _now = target;
            }
        }

        FireThrough(GetUtcNow());
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var timer = new FakeTimer(this, callback, state);
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            timer.Arm(dueTime, period);
        }

        return timer;
    }

    /// <summary>Runs a task, firing timers in due-time order while it waits.</summary>
    public async Task<T> DriveAsync<T>(Task<T> task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var deadline = Environment.TickCount64 + 30_000;
        var idleSince = Environment.TickCount64;
        while (!task.IsCompleted)
        {
            for (var i = 0; i < 4 && !task.IsCompleted; i++)
            {
                await Task.Yield();
            }

            if (task.IsCompleted)
            {
                break;
            }

            await Task.Delay(2).ConfigureAwait(false);
            if (task.IsCompleted)
            {
                break;
            }

            if (Environment.TickCount64 > deadline)
            {
                throw new TimeoutException("the driven task did not finish");
            }

            if (Environment.TickCount64 - idleSince < IdleMs)
            {
                continue;
            }

            if (ThreadPool.PendingWorkItemCount > 0)
            {
                continue;
            }

            if (!FireNext())
            {
                await Task.Delay(2).ConfigureAwait(false);
            }

            idleSince = Environment.TickCount64;
        }

        return await task.ConfigureAwait(false);
    }

    public async Task DriveAsync(Task task)
    {
        ArgumentNullException.ThrowIfNull(task);
        _ = await DriveAsync(Complete(task)).ConfigureAwait(false);
    }

    private static async Task<bool> Complete(Task task)
    {
        await task.ConfigureAwait(false);
        return true;
    }

    private bool FireNext()
    {
        FakeTimer? next;
        lock (_gate)
        {
            _timers.RemoveAll(timer => timer.Disposed);
            next = _timers.OrderBy(timer => timer.DueAt).FirstOrDefault();
            if (next is null)
            {
                return false;
            }

            if (next.DueAt > _now.UtcTicks)
            {
                _now = new DateTimeOffset(next.DueAt, TimeSpan.Zero);
            }

            _timers.Remove(next);
        }

        next.Fire();
        return true;
    }

    private void FireThrough(DateTimeOffset target)
    {
        while (true)
        {
            FakeTimer? next;
            lock (_gate)
            {
                _timers.RemoveAll(timer => timer.Disposed);
                next = _timers
                    .Where(timer => timer.DueAt <= target.UtcTicks)
                    .OrderBy(timer => timer.DueAt)
                    .FirstOrDefault();
                if (next is null)
                {
                    return;
                }

                if (next.DueAt > _now.UtcTicks)
                {
                    _now = new DateTimeOffset(next.DueAt, TimeSpan.Zero);
                }

                _timers.Remove(next);
            }

            next.Fire();
        }
    }

    private sealed class FakeTimer(FakeClock clock, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public long DueAt { get; private set; }

        public bool Disposed { get; private set; }

        public void Arm(TimeSpan dueTime, TimeSpan period)
        {
            _period = period;
            lock (clock._gate)
            {
                DueAt = clock._now.UtcTicks + Math.Max(0, dueTime.Ticks);
                clock._timers.Add(this);
            }
        }

        public void Fire()
        {
            if (Disposed)
            {
                return;
            }

            callback(state);
            if (!Disposed && _period != Timeout.InfiniteTimeSpan && _period > TimeSpan.Zero)
            {
                lock (clock._gate)
                {
                    DueAt = clock._now.UtcTicks + _period.Ticks;
                    clock._timers.Add(this);
                }
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (Disposed)
            {
                return false;
            }

            lock (clock._gate)
            {
                clock._timers.Remove(this);
                if (dueTime == Timeout.InfiniteTimeSpan)
                {
                    return true;
                }

                _period = period;
                DueAt = clock._now.UtcTicks + Math.Max(0, dueTime.Ticks);
                clock._timers.Add(this);
            }

            return true;
        }

        public void Dispose()
        {
            lock (clock._gate)
            {
                Disposed = true;
                clock._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Upstream's <c>toggling</c>: a screen whose switch values flip when a named control is pressed.</summary>
internal sealed class Toggling(IReadOnlyList<Node> baseNodes, IReadOnlyDictionary<string, int[]> flips)
{
    private readonly HashSet<int> _flipped = [];

    public IReadOnlyList<Node> Nodes =>
        [
            .. baseNodes.Select(
                (node, index) => _flipped.Contains(index) ? node with { Value = node.Value == "1" ? "0" : "1" } : node
            ),
        ];

    public ScreenFixture Snapshot => ScreenHelpers.SettingsSnapshot with { Nodes = Nodes };

    public void Press(FakeArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Args.Length > 0 && args.Args[0] is TapParams tap)
        {
            Press(tap);
        }
    }

    public void Press(TapParams? tap)
    {
        var key = tap?.Target?.Label ?? tap?.Target?.Role ?? "";
        if (!flips.TryGetValue(key, out var indices))
        {
            return;
        }

        foreach (var index in indices)
        {
            if (!_flipped.Remove(index))
            {
                _flipped.Add(index);
            }
        }
    }
}

/// <summary>.NET-only helpers shared by the tests of <c>engine-perform.test.ts</c>.</summary>
internal static class EnginePerformHelpers
{
    private static readonly HashSet<string> s_reads = new(StringComparer.Ordinal)
    {
        "snapshot",
        "screenshot",
        "settle",
        "listApps",
        "foregroundApp",
        "listDevices",
        "bootDevice",
        "openSession",
        "close",
        "doctor",
    };

    private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void AssertSent(FakeDriver fake, int from, string expectedJson)
    {
        ArgumentNullException.ThrowIfNull(fake);
        var actual = SentJson(fake, from);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(actual), JsonNode.Parse(expectedJson)),
            $"expected {expectedJson}, got {actual}"
        );
    }

    /// <summary>Upstream's <c>fake.sent()</c> described calls, without <c>FakeDriver</c>'s parented-node bug.</summary>
    public static string SentJson(FakeDriver fake, int from = 0)
    {
        ArgumentNullException.ThrowIfNull(fake);
        var sent = new JsonArray();
        foreach (var call in fake.Calls.Skip(from).Where(call => !s_reads.Contains(call.Method)))
        {
            sent.Add(Describe(call));
        }

        return sent.ToJsonString();
    }

    private static JsonArray Describe(RecordedCall call)
    {
        if (call.Args.Length == 0)
        {
            return [call.Method];
        }

        var given = call.Args.Length == 1 ? call.Args[0] : call.Args;
        if (given is null)
        {
            return [call.Method, null];
        }

        var node = JsonSerializer.SerializeToNode(given, given.GetType(), s_json);
        if (node is JsonObject obj)
        {
            var point = obj["point"]?.DeepClone();
            var target = obj["target"] as JsonObject;
            var at = (
                target is not null ? target["label"] ?? target["identifier"] ?? target["role"] : point
            )?.DeepClone();
            obj.Remove("point");
            obj.Remove("target");
            if (at is null)
            {
                return obj.Count == 0 ? [call.Method] : [call.Method, obj];
            }

            return obj.Count == 0 ? [call.Method, at] : [call.Method, at, obj];
        }

        return [call.Method, node];
    }

    public static ScreenFixture Snapshot(IReadOnlyList<Node> nodes, bool? truncated = null) =>
        new() { Nodes = nodes, Truncated = truncated };

    public static ScreenFixture Settings(IReadOnlyList<Node> nodes, bool? truncated = null) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
            Truncated = truncated,
        };

    public static IReadOnlyList<Node> WithoutAirplane() =>
        [.. ScreenHelpers.SettingsNodes.Where(node => node.Label != "Airplane Mode")];

    public static Node SwitchRow(
        string label,
        double y,
        string value,
        string? identifier = null,
        string role = "switch"
    ) =>
        new(role)
        {
            Depth = 1,
            Label = label,
            Value = value,
            Identifier = identifier,
            Rect = new Rect(0, y, 390, 44),
        };

    public static SemanticNode FirstSwitch(SemanticNode root) =>
        EngineHelpers.Walk(root).First(node => node.Role == "switch");

    public static IReadOnlyList<string?> TapTargets(Harness h, int from = 0) =>
        [
            .. h
                .Fake.Of("tap", from)
                .Select(args =>
                    args.Length > 0 && args[0] is TapParams { Target: { } target } ? target.Label ?? target.Role : null
                ),
        ];

    public static EngineCall Operation(int timeoutMs = 30_000) => Harness.Operation(timeoutMs: timeoutMs);

    public static EngineCall TestCall(int timeoutMs = 30_000) => Harness.TestCall(timeoutMs: timeoutMs);

    public static Task Perform(Harness h, SemanticNode node, LocatorAction action, EngineCall? call = null) =>
        h.Handle.Perform!(node.Ref, action, call ?? Harness.Operation());

    public static Task Perform(Harness h, NodeRef node, LocatorAction action, EngineCall? call = null) =>
        h.Handle.Perform!(node, action, call ?? Harness.Operation());

    public static void RespondTap(Harness h, Action<FakeArgs> press) => h.Fake.Respond("tap", args =>
        {
            press(args);
            return null;
        });
}
