// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using EnginePoint = E2E.Engine.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.EngineInput;

/// <summary>Fixtures and helpers shared by the first two describes of <c>engine-input.test.ts</c>.</summary>
internal static class EngineInputHelpers
{
    public const string Hint = "Use demo / secret";

    public static readonly Rect HintRect = new(24, 406, 342, 16);

    public static readonly Rect PhoneScreen = new(0, 0, 390, 844);

    public static readonly Rect SheetButtonRect = new(0, 600, 390, 44);

    public static readonly Rect ScrollerRect = new(0, 80, 390, 764);

    public static ScreenFixture IosNestedText =>
        new()
        {
            Nodes =
            [
                ScreenHelpers.SettingsNodes[0],
                new Node("StaticText")
                {
                    Depth = 1,
                    Subrole = "RCTParagraphComponentView",
                    Label = Hint,
                    Rect = HintRect,
                },
                new Node("StaticText")
                {
                    Depth = 2,
                    Subrole = "RCTAccessibilityElement",
                    Label = Hint,
                    Rect = HintRect,
                },
            ],
        };

    public static ScreenFixture AndroidWrappedScroller =>
        new()
        {
            Nodes =
            [
                ScreenHelpers.AndroidIdNodes[0],
                new Node("android.view.ViewGroup") { Depth = 1, Rect = ScrollerRect },
                new Node("android.view.ViewGroup") { Depth = 2, Rect = ScrollerRect },
                new Node("android.widget.ScrollView") { Depth = 3, Rect = ScrollerRect },
                new Node("android.widget.RadioButton")
                {
                    Depth = 4,
                    Label = "Small",
                    Identifier = "size-small",
                    Rect = new Rect(24, 210, 72, 38),
                },
                new Node("android.widget.RadioButton")
                {
                    Depth = 4,
                    Label = "Medium",
                    Identifier = "size-medium",
                    Rect = new Rect(104, 210, 90, 38),
                },
            ],
        };

    public static Node SheetButton =>
        new("button")
        {
            Depth = 1,
            Label = "Submit",
            Rect = SheetButtonRect,
        };

    public static ScreenFixture SettingsWith(params Node[] extra) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes = [.. ScreenHelpers.SettingsNodes, .. extra],
        };

    public static bool IsScroller(SemanticNode node) =>
        node.Attributes?.GetValueOrDefault("class") == "android.widget.ScrollView";

    public static Node Child(string role, string label, bool? hittable = null) =>
        new(role)
        {
            Depth = 2,
            Label = label,
            Hittable = hittable,
            Rect = new Rect(52, 252, 101, 18),
        };

    public static ScreenFixture Form(
        double y = 237,
        string? role = null,
        string? value = null,
        string? identifier = null,
        bool? focused = null,
        bool? editable = null,
        bool? enabled = null,
        bool? invisible = null,
        bool? hittable = null,
        Node? inside = null
    )
    {
        var field = new Node(role ?? "secure-text-field")
        {
            Depth = 1,
            Secure = role is null,
            Label = "Account",
            Identifier = identifier ?? "account",
            Value = value,
            Focused = focused ?? false,
            Editable = editable,
            Enabled = enabled,
            Invisible = invisible ?? false,
            Hittable = hittable,
            Rect = new Rect(40, y, 322, 49),
        };
        List<Node> nodes =
        [
            ScreenHelpers.SettingsNodes[0],
            field,
            new Node("text-field")
            {
                Depth = 1,
                Label = "Username",
                Identifier = "username",
                Rect = new Rect(40, 218, 322, 49),
            },
        ];
        if (inside is not null)
        {
            nodes.Insert(2, inside);
        }

        return ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
        };
    }

    public static ScreenFixture Unclassified(string? value = null, Node? inside = null, bool? hittable = null) =>
        Form(role: "Other", value: value, inside: inside, hittable: hittable);

    public static Node TargetNode(string role, string label, double y, string? identifier = null) =>
        new(role)
        {
            Depth = 1,
            Label = label,
            Identifier = identifier,
            Rect = new Rect(0, y, 390, 44),
        };

    public static ScreenFixture AboutAt(double y, bool truncated = false)
    {
        var nodes = ScreenHelpers
            .SettingsNodes.Select(node =>
                node.Role == "Cell" && node.Label == "About" ? node with { Rect = new Rect(0, y, 390, 44) } : node
            )
            .ToArray();
        return ScreenHelpers.SettingsSnapshot with { Nodes = nodes, Truncated = truncated };
    }

    public static ScreenFixture KeyboardScreen(double y, double height) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Viewport = new ViewportSize(390, 844),
            Keyboard = new KeyboardInfo.Visible(new Rect(0, y, 390, height)),
        };

    public static ScreenFixture KeyboardScreenNodes(double y, double height) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. ScreenHelpers.SettingsNodes,
                new Node("Keyboard") { OnKeyboard = true, Rect = new Rect(0, y, 390, height) },
            ],
        };

    public static IReadOnlyList<string?> TapLabels(Harness h, int from = 0) =>
        [
            .. h
                .Fake.Of("tap", from)
                .Select(args =>
                    args.Length > 0 && args[0] is TapParams { Target: { } target }
                        ? target.Label ?? target.Identifier ?? target.Role
                        : null
                ),
        ];

    public static string? LastTapLabel(Harness h) => TapLabels(h).LastOrDefault();

    public static T Args<T>(Harness h, string method) => (T)h.Fake.LastArgs(method)![0]!;
}

/// <summary>
/// .NET-only stand-in for vitest's <c>autoAdvanceTimers()</c> with <c>nextTimerAsync</c>: the test drives it while it
/// awaits an operation, firing the next timer in due-time order when no other work has happened for a moment.
/// </summary>
internal sealed class NextTimerClock : TimeProvider
{
    private const int IdleMs = 60;

    /// <summary>
    /// The pause before a timer as far off as an operation's deadline fires. A loaded runner can stall the operation's own work for longer
    /// than <see cref="IdleMs"/>, which vitest's fake timers cannot see happen.
    /// </summary>
    private const int FarIdleMs = 2_000;
    private static readonly TimeSpan s_far = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private readonly List<PendingTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public int PendingCount
    {
        get
        {
            lock (_gate)
            {
                _timers.RemoveAll(timer => timer.Disposed);
                return _timers.Count;
            }
        }
    }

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

    public void Advance(TimeSpan span)
    {
        List<PendingTimer> due;
        lock (_gate)
        {
            _now += span;
            due =
            [
                .. _timers
                    .Where(timer => !timer.Disposed && timer.DueAt <= _now.UtcTicks)
                    .OrderBy(timer => timer.DueAt),
            ];
            foreach (var timer in due)
            {
                _timers.Remove(timer);
            }
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var timer = new PendingTimer(this, callback, state);
        if (dueTime != Timeout.InfiniteTimeSpan)
        {
            timer.Arm(dueTime, period);
        }

        return timer;
    }

    private void Add(PendingTimer timer, TimeSpan dueTime, TimeSpan period)
    {
        lock (_gate)
        {
            timer.Period = period;
            timer.DueAt = _now.UtcTicks + Math.Max(0, dueTime.Ticks);
            if (!_timers.Contains(timer))
            {
                _timers.Add(timer);
            }
        }
    }

    private void Remove(PendingTimer timer)
    {
        lock (_gate)
        {
            _timers.Remove(timer);
        }
    }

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

            var fired = FireNext(Environment.TickCount64 - idleSince);
            if (fired == false)
            {
                await Task.Delay(2).ConfigureAwait(false);
            }

            // A timer that is held back keeps the pause counting.
            if (fired is not null)
            {
                idleSince = Environment.TickCount64;
            }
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

    /// <summary>Fires the next timer: false with none pending, null while a far one still waits for its longer pause.</summary>
    private bool? FireNext(long idleMs)
    {
        PendingTimer? next;
        lock (_gate)
        {
            _timers.RemoveAll(timer => timer.Disposed);
            next = _timers.OrderBy(timer => timer.DueAt).FirstOrDefault();
            if (next is null)
            {
                return false;
            }

            if (next.DueAt - _now.UtcTicks >= s_far.Ticks && idleMs < FarIdleMs)
            {
                return null;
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

    private sealed class PendingTimer(NextTimerClock clock, TimerCallback callback, object? state) : ITimer
    {
        private readonly object? _state = state;

        public long DueAt { get; set; }

        public TimeSpan Period { get; set; } = Timeout.InfiniteTimeSpan;

        public bool Disposed { get; private set; }

        public void Arm(TimeSpan dueTime, TimeSpan period) => clock.Add(this, dueTime, period);

        public void Fire()
        {
            if (Disposed)
            {
                return;
            }

            callback(_state);
            if (!Disposed && Period != Timeout.InfiniteTimeSpan && Period > TimeSpan.Zero)
            {
                clock.Add(this, Period, Period);
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (Disposed)
            {
                return false;
            }

            clock.Remove(this);
            Period = Timeout.InfiniteTimeSpan;
            if (dueTime != Timeout.InfiniteTimeSpan)
            {
                clock.Add(this, dueTime, period);
            }

            return true;
        }

        public void Dispose()
        {
            Disposed = true;
            clock.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// Base class for the input tests: every upstream test runs with vitest's <c>autoAdvanceTimers()</c>; the port's
/// <see cref="NextTimerClock"/> is driven while awaiting each operation, firing its timers in due-time order.
/// </summary>
public abstract class EngineInputTestBase : HarnessTestBase
{
    protected Harness NewAuto(HarnessOptions? options = null, bool pinned = true)
    {
        var given = options ?? new HarnessOptions();
        return NewHarness(given with { Time = given.Time ?? new NextTimerClock() }, pinned);
    }

    private static NextTimerClock Timers(Harness h) => (NextTimerClock)h.Clock;

    protected static void Advance(Harness h, int ms) => Timers(h).Advance(ms);

    protected static TimeProvider ClockOf(Harness h) => h.Clock;

    protected static DateTimeOffset Now(Harness h) => h.Clock.GetUtcNow();

    protected static double MsSince(Harness h, DateTimeOffset start) => (h.Clock.GetUtcNow() - start).TotalMilliseconds;

    protected static Task Delay(Harness h, int ms) => Task.Delay(TimeSpan.FromMilliseconds(ms), h.Clock);

    protected static Task Sleep(Harness h, int ms) => Timers(h).DriveAsync(Delay(h, ms));

    protected static EngineCall TestCall(int timeoutMs = 30_000) => Harness.TestCall(timeoutMs: timeoutMs);

    protected static EngineCall Operation(int timeoutMs = 30_000) => Harness.Operation(timeoutMs: timeoutMs);

    /// <summary>
    /// Upstream's <c>setTimeout(() => controller.abort(), ms)</c>. Call it before the operation starts and dispose it with the test: the clock then
    /// holds the timer beside the operation's own, fires them in due-time order, and the cancel runs on the firing thread.
    /// </summary>
    protected static ITimer CancelAfter(Harness h, int ms, CancellationTokenSource controller) =>
        h.Clock.CreateTimer(_ => controller.Cancel(), null, TimeSpan.FromMilliseconds(ms), Timeout.InfiniteTimeSpan);

    protected static Task Drive(Harness h, Task task) => Timers(h).DriveAsync(task);

    protected static Task<T> Drive<T>(Harness h, Task<T> task) => Timers(h).DriveAsync(task);

    protected static Device ContextOn(Harness h) => new RecordedExtensions().ContextFor(h);

    protected static LocatorExpression TestId(string value) => EngineHelpers.TestIdQuery(value);

    protected static Task<EngineSessionHandle> OpenHandle(Harness h) => Timers(h).DriveAsync(h.OpenHandleAsync());

    protected static Task<EngineSnapshot> Observe(Harness h, ObserveOptions? options = null, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.Observe!(options, call ?? Harness.Operation()));

    protected static async Task<SemanticNode> Observed(Harness h, string name)
    {
        var snapshot = await Observe(h).ConfigureAwait(false);
        return EngineHelpers.Named(snapshot.Root, name);
    }

    protected static async Task<SemanticNode> RootOf(Harness h) => (await Observe(h).ConfigureAwait(false)).Root;

    protected static Task<IReadOnlyList<SemanticNode>> Locate(
        Harness h,
        LocatorExpression expression,
        EngineCall? call = null
    ) => Timers(h).DriveAsync(h.Handle.Locate!(expression, call ?? Harness.Operation()));

    protected static Task Perform(Harness h, SemanticNode node, LocatorAction action, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.Perform!(node.Ref, action, call ?? Harness.Operation()));

    protected static Task Perform(Harness h, NodeRef reference, LocatorAction action, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.Perform!(reference, action, call ?? Harness.Operation()));

    protected static Task PerformAt(Harness h, double x, double y, PointerAction action, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.PerformAt!(new EnginePoint(x, y), action, call ?? Harness.Operation()));

    protected static Task OpenApp(Harness h, object? options = null, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.OpenApp!(options, call ?? Harness.Operation()));

    protected static Task Back(Harness h, EngineCall? call = null) =>
        Timers(h).DriveAsync(h.Handle.Back!(call ?? Harness.Operation()));

    protected static Task KeyboardType(Harness h, string text, bool replace, EngineCall call) =>
        Timers(h).DriveAsync(h.Handle.Keyboard!.Type!(new EngineTypeOptions(text) { Replace = replace }, call));

    protected static Task KeyboardPress(Harness h, string key, EngineCall call) =>
        Timers(h).DriveAsync(h.Handle.Keyboard!.Press!(new EnginePressOptions(key), call));

    protected static Task DismissKeyboard(Harness h, EngineCall? call = null)
    {
        var operation = call ?? Harness.TestCall();
        return Timers(h)
            .DriveAsync(h.Surface.DismissKeyboard(operation, h.Surface.InputBudget("keyboard dismiss", operation)));
    }

    protected static async Task TapsAtOnce(Harness h, SemanticNode node)
    {
        var clock = Timers(h);
        var startedAt = clock.GetUtcNow();
        var before = h.Fake.Of("tap").Count;
        var pending = h.Handle.Perform!(node.Ref, new LocatorAction.Tap(), Harness.TestCall());
        await Task.Delay(20).ConfigureAwait(false);
        Assert.Equal(startedAt, clock.GetUtcNow());
        Assert.Equal(0, clock.PendingCount);
        Assert.True(pending.IsCompleted);
        Assert.Equal(before + 1, h.Fake.Of("tap").Count);
        Assert.Equal(node.Name, EngineInputHelpers.LastTapLabel(h));
        await pending;
    }
}
