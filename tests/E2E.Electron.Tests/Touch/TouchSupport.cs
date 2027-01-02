// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Engine.Cdp;
using E2E.Engine.InPage;
using E2E.Internal;
using AppWindows = E2E.Electron.Windows;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Touch;

/// <summary>One command a <see cref="TouchWindow"/> recorded, with the time it reached the window.</summary>
internal sealed record SentEvent(JsonObject Data, double At);

/// <summary>What a <see cref="TouchWindow"/>'s protocol session does with the commands it gets. Upstream's <c>WindowOptions</c> of <c>unit/touch.test.ts</c>.</summary>
internal sealed class TouchWindowOptions
{
    /// <summary>Fails the send of this touch event type, as a renderer that rejects it.</summary>
    public string? FailAt { get; init; }

    /// <summary>Fails the send of a touch or key event this picks, as a renderer that rejects it.</summary>
    public Func<JsonObject, bool>? FailWhen { get; init; }

    /// <summary>Closes the window as the send of this touch event type reaches it, as a button that closes its window on touchstart.</summary>
    public string? CloseAt { get; init; }

    /// <summary>Drops the connection once the send of this touch event type was answered: the window closes with no target destroyed.</summary>
    public string? DropAfter { get; init; }

    /// <summary>Takes the window to another document once the send of this touch event type was answered.</summary>
    public string? NavigateAfter { get; init; }

    /// <summary>Crashes the renderer once the send of this touch event type was answered.</summary>
    public string? CrashAfter { get; init; }

    /// <summary>Answers the send of this touch event type only after 500ms, as a renderer busy with a long task.</summary>
    public string? SlowAt { get; init; }

    /// <summary>Never answers the first send of this input event type, as a renderer stuck in a long task.</summary>
    public string? HangAt { get; init; }

    /// <summary>Sees every send as it reaches the window.</summary>
    public Action<JsonObject>? OnSend { get; init; }

    /// <summary>Holds <c>nextFrame</c> indefinitely, as a blocking alert dialog or stalled hidden window does.</summary>
    public bool StallFrame { get; init; }

    /// <summary>The content box of each node, by its backend id, read again on each call.</summary>
    public Func<int, Box>? Box { get; init; }

    /// <summary>Runs as each check that the window is open reaches it, numbered from 1: one before every gesture's first touch.</summary>
    public Action<int>? OnOpenCheck { get; init; }

    /// <summary>Runs when the window asks for the next animation frame after a gesture.</summary>
    public Action? OnNextFrame { get; init; }

    /// <summary>Awaits before answering a command the transport otherwise answers: the test can hold it, or reject it.</summary>
    public Func<JsonObject, Task>? BeforeAnswer { get; init; }
}

/// <summary>
/// A 400x300 window that records the input it is sent, over a real <see cref="PageTarget"/> and a transport the test plays. Port of upstream
/// <c>windowOf</c> in <c>unit/touch.test.ts</c>.
/// </summary>
internal sealed class TouchWindow
{
    public static readonly Size Viewport = new() { Width = 400, Height = 300 };

    private readonly List<SentEvent> _sent = [];
    private readonly Dictionary<JsonObject, double> _times = new(ReferenceEqualityComparer.Instance);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly TouchTransport _transport;
    private readonly E2E.Engine.Cdp.Connection _connection;
    private readonly AppWindows _windows = new();
    private int _openChecks;
    private bool _hung;

    public TouchWindow(TouchWindowOptions? options = null)
    {
        Options = options ?? new TouchWindowOptions();
        _transport = new TouchTransport(this);
        _connection = new E2E.Engine.Cdp.Connection(_transport);
        Page = new PageTarget("1", _connection.Session("S1"), "about:blank");
        Window = _windows.Add(Page) ?? new AppWindow(Page, 1);
        Page.EvaluateHook = EvaluateAsync;
    }

    public TouchWindowOptions Options { get; }

    public PageTarget Page { get; }

    public AppWindow Window { get; }

    public AppWindows Windows => _windows;

    public bool Closed { get; private set; }

    public IReadOnlyList<JsonObject> Sent
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent.Select(each => each.Data)];
            }
        }
    }

    public IReadOnlyList<SentEvent> Events
    {
        get
        {
            lock (_sent)
            {
                return [.. _sent];
            }
        }
    }

    public double TimeOf(JsonObject? sent) =>
        sent is not null && _times.TryGetValue(sent, out var at) ? at : double.NaN;

    /// <summary>Closes the window; <paramref name="alone"/> when the browser destroyed its target while the app stays open.</summary>
    public void Close(bool alone = false)
    {
        Closed = true;
        _transport.Closed = true;
        if (alone)
        {
            Page.Destroyed(() => Task.FromResult(true));
        }
        else
        {
            Page.Emit(PageEvent.Close);
        }
    }

    public void Crash()
    {
        Page.Crashed();
        Page.Emit(PageEvent.Crash);
    }

    public void Navigate() => Page.DocumentChanged();

    private Task<object?> EvaluateAsync(string function, object?[] args)
    {
        if (Closed)
        {
            throw new InvalidOperationException("Target closed");
        }

        if (function == NodeOps.NextFrame)
        {
            Options.OnNextFrame?.Invoke();
            if (Options.StallFrame)
            {
                return new TaskCompletionSource<object?>().Task;
            }

            return Task.FromResult<object?>(null);
        }

        if (function == NodeOps.ViewportSize)
        {
            return Task.FromResult<object?>(Viewport);
        }

        if (function == NodeOps.ScrollTarget)
        {
            var direction = args.Length > 0 ? args[0] as string : null;
            var extent = direction is "left" or "right" ? Viewport.Width : Viewport.Height;
            var anchor = args.Length > 1 ? args[1] : null;
            var start = args.Length > 2 ? args[2] : null;
            var chosen = start is not null && HasPoint(start) ? start : anchor;
            return Task.FromResult<object?>(
                new ScrollTargetResult
                {
                    Extent = extent,
                    Start = new LabelPointResult { X = Coordinate(chosen, "x"), Y = Coordinate(chosen, "y") },
                }
            );
        }

        return Task.FromResult<object?>(null);
    }

    private static bool HasPoint(object? value)
    {
        if (value is Point)
        {
            return true;
        }

        if (value is null)
        {
            return false;
        }

        var names = value.GetType().GetProperties().Select(property => property.Name.ToLowerInvariant()).ToHashSet();
        return names.Contains("x") && names.Contains("y");
    }

    internal static double Coordinate(object? value, string name)
    {
        if (value is null)
        {
            throw new InvalidOperationException("expected a point");
        }

        var property = value
            .GetType()
            .GetProperties()
            .FirstOrDefault(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return property is not null
            ? Convert.ToDouble(property.GetValue(value), System.Globalization.CultureInfo.InvariantCulture)
            : throw new InvalidOperationException($"no {name} on {value}");
    }

    internal void Record(JsonObject flat, double at)
    {
        lock (_sent)
        {
            _sent.Add(new SentEvent(flat, at));
            _times[flat] = at;
        }
    }

    internal double Now => _clock.Elapsed.TotalMilliseconds;

    internal int OpenChecks => _openChecks;

    internal void OpenCheck(Action<int>? callback) => callback?.Invoke(Interlocked.Increment(ref _openChecks));

    internal bool TakeHang()
    {
        if (_hung)
        {
            return false;
        }

        _hung = true;
        return true;
    }
}

/// <summary>The transport under a <see cref="TouchWindow"/>: what the test plays as the window's renderer. Port of the hand-made session of upstream's <c>unit/touch.test.ts</c>.</summary>
internal sealed class TouchTransport : ITransport
{
    private readonly TouchWindow _window;
    private Action<string> _onMessage = _ => { };

    public TouchTransport(TouchWindow window) => _window = window;

    public bool Closed { get; set; }

    public void Send(string message)
    {
        var sent = JsonNode.Parse(message)!.AsObject();
        var id = sent["id"]!.GetValue<long>();
        var method = sent["method"]!.GetValue<string>();
        var parameters = sent["params"] as JsonObject;
        var flat = Flatten(method, parameters);

        // The check that the window is open before an input starts.
        if (method == "Runtime.evaluate")
        {
            _window.OpenCheck(_window.Options.OnOpenCheck);
        }

        if (Closed)
        {
            _ = FailAsync(id, "Target closed");
            return;
        }

        if (method == "Runtime.evaluate")
        {
            // An open check sees the window open; the page's own evaluate goes through its hook.
            var expression = parameters?["expression"]?.GetValue<string>() ?? "";
            _ = AnswerAsync(id, expression == "!window.closed" ? "true" : "null");
            return;
        }

        _window.Record(flat, _window.Now);
        _window.Options.OnSend?.Invoke(flat);
        var type = parameters?["type"]?.GetValue<string>() ?? "none";

        if (type == _window.Options.FailAt || _window.Options.FailWhen?.Invoke(flat) == true)
        {
            _ = FailAsync(id, $"{method}: Internal error");
            return;
        }

        if (type == _window.Options.CloseAt)
        {
            _window.Close(alone: true);
            _ = FailAsync(id, "Target closed");
            return;
        }

        if (type == _window.Options.DropAfter)
        {
            _window.Page.Emit(PageEvent.Close);
        }

        if (type == _window.Options.NavigateAfter)
        {
            _window.Navigate();
        }

        if (type == _window.Options.CrashAfter)
        {
            _window.Crash();
        }

        _ = AnswerCommandAsync(id, method, parameters, flat);
    }

    private async Task AnswerCommandAsync(long id, string method, JsonObject? parameters, JsonObject flat)
    {
        try
        {
            if (_window.Options.BeforeAnswer is { } before)
            {
                await before(flat).ConfigureAwait(false);
            }

            var type = parameters?["type"]?.GetValue<string>() ?? "none";
            if (type == _window.Options.SlowAt)
            {
                await Task.Delay(500).ConfigureAwait(false);
            }

            if (type == _window.Options.HangAt && _window.TakeHang())
            {
                await new TaskCompletionSource().Task.ConfigureAwait(false);
            }

            if (method == "Page.getLayoutMetrics")
            {
                await AnswerAsync(
                        id,
                        JsonSerializer.Serialize(
                            new
                            {
                                cssVisualViewport = new
                                {
                                    clientWidth = TouchWindow.Viewport.Width,
                                    clientHeight = TouchWindow.Viewport.Height,
                                },
                            }
                        )
                    )
                    .ConfigureAwait(false);
                return;
            }

            if (method == "Accessibility.getPartialAXTree")
            {
                await AnswerAsync(id, "{\"nodes\":[]}").ConfigureAwait(false);
                return;
            }

            if (method == "DOM.getContentQuads")
            {
                var backend = parameters?["backendNodeId"]?.GetValue<int>() ?? 0;
                var box = _window.Options.Box?.Invoke(backend) ?? new Box(0, 0, 20, 20);
                var quad = new JsonArray(
                    box.X,
                    box.Y,
                    box.X + box.Width,
                    box.Y,
                    box.X + box.Width,
                    box.Y + box.Height,
                    box.X,
                    box.Y + box.Height
                );
                await AnswerAsync(id, new JsonObject { ["quads"] = new JsonArray(quad) }.ToJsonString())
                    .ConfigureAwait(false);
                return;
            }

            await AnswerAsync(id, "{}").ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A hook that throws fails the command, as a renderer refusing it does.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            await FailAsync(id, cause.Message).ConfigureAwait(false);
        }
    }

    private Task AnswerAsync(long id, string? resultJson) =>
        Task.Run(() =>
        {
            var node = resultJson is null ? new JsonObject() : JsonNode.Parse(resultJson)!;
            _onMessage(new JsonObject { ["id"] = id, ["result"] = node }.ToJsonString());
        });

    private Task FailAsync(long id, string message) =>
        Task.Run(() =>
            _onMessage(
                new JsonObject
                {
                    ["id"] = id,
                    ["error"] = new JsonObject { ["code"] = -32000, ["message"] = message },
                }.ToJsonString()
            )
        );

    public void OnMessage(Action<string> handler) => _onMessage = handler;

    public void OnClose(Action handler) { }

    public void Close() { }

    internal static JsonObject Flatten(string method, JsonObject? parameters)
    {
        var flat = new JsonObject { ["method"] = method };
        if (parameters is not null)
        {
            foreach (var (name, value) in parameters)
            {
                flat[name] = value?.DeepClone();
            }
        }

        return flat;
    }
}

/// <summary>
/// The page side of a node, whose hit test answers <see cref="Hit"/> at each point it is asked about, whose part in view is <see cref="Shown"/>,
/// and which runs <see cref="OnCentre"/> when the node is scrolled to the window's centre. Port of upstream's <c>nodeOps</c> of
/// <c>unit/touch.test.ts</c>.
/// </summary>
internal class TouchNodeOps : DevTools
{
    public Func<double, double, global::E2E.Engine.InPage.Readiness> Hit { get; init; } =
        (_, _) => new global::E2E.Engine.InPage.Readiness { Ok = true };

    public Func<Box?> Shown { get; init; } = () => null;

    /// <summary>The part in view of each node by its backend id, read again on each call; <see cref="Shown"/> when null.</summary>
    public Func<int, Box?>? ShownFor { get; init; }

    public Action OnCentre { get; init; } = () => { };

    public Func<string, int>? BackendNode { get; init; }

    public override Task<JsonElement> CallOnAsync(
        PageTarget page,
        int backendNodeId,
        string name,
        params object?[] args
    )
    {
        if (name is NodeOps.CheckEnabled or NodeOps.CheckControlEnabled)
        {
            return Task.FromResult(JsonSerializer.SerializeToElement(new { ok = true }));
        }

        if (name == NodeOps.StableBox)
        {
            return Task.FromResult(Answers.StableBox(InView(backendNodeId)));
        }

        if (name == NodeOps.ProbeActionable)
        {
            return Task.FromResult(Answers.Probed(Hit, InView(backendNodeId)));
        }

        if (name == NodeOps.HitTest)
        {
            var answer = Hit(
                args.Length > 0 ? Convert.ToDouble(args[0], System.Globalization.CultureInfo.InvariantCulture) : 0,
                args.Length > 1 ? Convert.ToDouble(args[1], System.Globalization.CultureInfo.InvariantCulture) : 0
            );
            return Task.FromResult(JsonSerializer.SerializeToElement(answer));
        }

        if (name == NodeOps.ScrollIntoView)
        {
            OnCentre();
        }

        return Task.FromResult(default(JsonElement));
    }

    private Box? InView(int backendNodeId) => ShownFor is not null ? ShownFor(backendNodeId) : Shown();

    public override Task<Box?> VisibleBoxAsync(PageTarget page, int backendNodeId) =>
        Task.FromResult(ShownFor is not null ? ShownFor(backendNodeId) : Shown());

    public override Task<int> BackendNodeOfAsync(PageTarget page, string id) =>
        Task.FromResult(BackendNode?.Invoke(id) ?? 8);
}

/// <summary>What the page side answers a pointer action's probes with. Port of upstream's <c>probed</c> of <c>unit/touch.test.ts</c>.</summary>
internal static class Answers
{
    public static JsonElement StableBox(Box? box) =>
        JsonSerializer.SerializeToElement(
            new
            {
                box = box is { } at
                    ? new
                    {
                        x = at.X,
                        y = at.Y,
                        width = at.Width,
                        height = at.Height,
                    }
                    : null,
                moving = false,
            }
        );

    public static JsonElement Probed(Func<double, double, global::E2E.Engine.InPage.Readiness> hit, Box? box)
    {
        if (box is not { } at)
        {
            return JsonSerializer.SerializeToElement(
                new
                {
                    ok = false,
                    reason = "it is outside the viewport",
                    outside = true,
                }
            );
        }

        var point = new { x = at.X + (at.Width / 2), y = at.Y + (at.Height / 2) };
        var tested = hit(point.x, point.y);
        return tested.Ok
            ? JsonSerializer.SerializeToElement(new { ok = true, point })
            : JsonSerializer.SerializeToElement(
                new
                {
                    ok = false,
                    reason = tested.Reason,
                    covered = true,
                }
            );
    }
}

/// <summary>Helpers the touch unit tests repeat, as upstream's <c>unit/touch.test.ts</c> does.</summary>
internal static class TouchSupport
{
    public static OperationContext Call(int timeoutMs = 5_000, CancellationToken signal = default) =>
        OperationContext.Test with
        {
            Signal = signal,
            Timeout = TimeSpan.FromMilliseconds(timeoutMs),
            RunId = "run",
            AttemptId = "attempt",
        };

    public static ActionContext Context(bool touchscreen, DevTools? devtools = null, int? chromiumMajor = null) =>
        new(devtools ?? new TouchNodeOps(), new AppWindows(), "/", null, touchscreen, chromiumMajor);

    public static Task WithBudgetAsync(OperationContext operation, string label, Func<ElectronBudget, Task> work) =>
        Budgets.WithBudgetAsync(operation, label, async budget =>
        {
            await work(budget).ConfigureAwait(false);
            return true;
        });

    public static Task AtAsync(
        AppWindow window,
        PointerAction action,
        bool touchscreen = true,
        OperationContext? operation = null
    ) =>
        WithBudgetAsync(operation ?? Call(), EngineActionKinds.Of(action), budget =>
            ElectronActions.PerformAtPointAsync(Context(touchscreen), window, new Point(100, 150), action, budget)
        );

    public static Task SwipeOnAsync(
        AppWindow window,
        DevTools devtools,
        OperationContext? operation = null,
        double distance = 0.5
    ) =>
        WithBudgetAsync(operation ?? Call(), "swipe", budget =>
            ElectronActions.PerformOnNodeAsync(
                Context(true, devtools),
                window,
                7,
                new LocatorAction.Swipe(ScrollDirection.Down, distance, TimeSpan.FromMilliseconds(400)),
                budget
            )
        );

    public static Task DragOnAsync(AppWindow window, DevTools devtools, OperationContext? operation = null)
    {
        var target = new NodeRef($"{window.Serial}.{window.Page.Generation}.e10", "1");
        var windows = new AppWindows();
        var registered = windows.Add(window.Page) ?? window;
        var context = new ActionContext(new DragDevTools(devtools), windows, "/", null, true);
        return WithBudgetAsync(operation ?? Call(), "dragTo", budget =>
            ElectronActions.PerformOnNodeAsync(context, registered, 7, new LocatorAction.DragTo(target), budget)
        );
    }

    /// <summary>The devtools of a drag: the test's page side, with the drop node bound to backend node 8. Upstream's <c>{ ...devtools, backendNodeOf: () =&gt; 8 }</c>.</summary>
    private sealed class DragDevTools(DevTools inner) : DevTools
    {
        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        ) => inner.CallOnAsync(page, backendNodeId, name, args);

        public override Task<Box?> VisibleBoxAsync(PageTarget page, int backendNodeId) =>
            inner.VisibleBoxAsync(page, backendNodeId);

        public override Task<int> BackendNodeOfAsync(PageTarget page, string id) => Task.FromResult(8);
    }

    public static string KindOf(JsonObject sent)
    {
        var method = (sent["method"]?.GetValue<string>() ?? "").Replace("Input.dispatch", "", StringComparison.Ordinal);
        var type = sent["type"]?.GetValue<string>() ?? "";
        var kind = $"{method} {type}".Trim();
        return kind;
    }

    public static string[] Kinds(IEnumerable<JsonObject> sent) => [.. sent.Select(KindOf)];

    public static string[] KeysAndTouches(IEnumerable<JsonObject> sent) =>
        [
            .. sent.Where(each =>
                    each["method"]?.GetValue<string>() is "Input.dispatchKeyEvent" or "Input.dispatchTouchEvent"
                )
                .Select(each =>
                {
                    var type = each["type"]?.GetValue<string>() ?? "";
                    var key = each["key"]?.GetValue<string>() ?? "";
                    var modifiers = each["modifiers"] is { } mod
                        ? mod.GetValue<int>().ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "";
                    return string.Join(
                        ' ',
                        $"{type} {key} {modifiers}".Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    );
                }),
        ];

    public static JsonObject[] TouchesOf(IEnumerable<JsonObject> sent) =>
        [.. sent.Where(each => each["method"]?.GetValue<string>() == "Input.dispatchTouchEvent")];

    public static JsonObject[] TouchEvents(IEnumerable<JsonObject> sent) => TouchesOf(sent);

    public static IReadOnlyList<Point> TouchPoints(JsonObject sent)
    {
        if (sent["touchPoints"] is not JsonArray points)
        {
            return [];
        }

        return
        [
            .. points
                .OfType<JsonObject>()
                .Select(each => new Point(each["x"]!.GetValue<double>(), each["y"]!.GetValue<double>())),
        ];
    }

    public static async Task<EngineException> RejectsAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (EngineException error)
        {
            return error;
        }

        throw new Xunit.Sdk.XunitException("expected the call to fail, but it succeeded");
    }

    public static async Task<IReadOnlyList<string>> WaitUntilAsync(
        Func<Task<IReadOnlyList<string>>> read,
        Func<IReadOnlyList<string>, bool> match,
        int timeoutMs = 2_000
    )
    {
        var until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        IReadOnlyList<string> last;
        while (true)
        {
            last = await read().ConfigureAwait(false);
            if (match(last) || DateTime.UtcNow >= until)
            {
                return last;
            }

            await Task.Delay(10).ConfigureAwait(false);
        }
    }
}
