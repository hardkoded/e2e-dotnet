// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// Upstream's <c>makeHost</c> of <c>trace-replay.test.ts</c>: a host whose every look, however far it settles, reads
/// <see cref="Capture"/>; a test swaps the screen sequence in through it. Every action is logged under upstream's name for its verb.
/// </summary>
internal sealed class TestHost : IReplayHost
{
    private readonly Action<string, object?>? _onAction;

    private TestHost(IReadOnlyList<SemanticNode> nodes, Action<string, object?>? onAction, TraceViewport? viewport)
    {
        _onAction = onAction;
        Actions = new Grammar(this);
        Capture = () =>
        {
            Observations++;
            return Screen(nodes, viewport);
        };
    }

    public static SemanticNode Upgrade { get; } =
        new SemanticNode(new NodeRef("n1", ""), Role: "button", Name: "Upgrade");

    public static SemanticNode Email { get; } = new SemanticNode(new NodeRef("n2", ""), Role: "textbox", Name: "Email");

    public static RecordedAction TapUpgrade { get; } =
        new()
        {
            Kind = "tap",
            Role = "button",
            Name = "Upgrade",
        };

    public static RecordedAction TypeEmail { get; } =
        new()
        {
            Kind = "fill",
            Role = "textbox",
            Name = "Email",
            Value = "x",
        };

    public List<string> Calls { get; } = [];

    public int Observations { get; set; }

    /// <summary>How far each look asked to settle, in order.</summary>
    public List<SettleMode> Looks { get; } = [];

    /// <summary>The actions the replay recorded, in order.</summary>
    public List<RecordedAction> Committed { get; } = [];

    public Func<Observation> Capture { get; set; }

    public IExecutorActions Actions { get; }

    public CancellationToken Signal { get; set; } = CancellationToken.None;

    public Redactor Redact => Redactor.None;

    public TimeSpan ReplayTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Upstream's <c>remainingMs</c> option of <c>makeHost</c>: what is left of the step's clock, in milliseconds.</summary>
    public int Remaining { get; set; } = 60_000;

    public int RemainingMs() => Remaining;

    /// <summary>The clock the replay reads; a test swaps in a fake one, as upstream's fake timers.</summary>
    public TimeProvider Time { get; set; } = new AutoAdvanceClock();

    public static TestHost MakeHost(
        IReadOnlyList<SemanticNode>? nodes = null,
        Action<string, object?>? onAction = null,
        TraceViewport? viewport = null
    ) => new(nodes ?? [Upgrade, Email], onAction, viewport);

    /// <summary>The viewport every screen is observed in unless a test names another (upstream's <c>VIEWPORT</c>).</summary>
    public static TraceViewport Viewport { get; } = new(1280, 720);

    /// <summary>One observed screen over the given nodes.</summary>
    public static Observation Screen(
        IReadOnlyList<SemanticNode> nodes,
        TraceViewport? viewport = null,
        string route = "/plan"
    ) =>
        new()
        {
            Route = route,
            Roots = [.. (nodes).Select(n => n)],
            Viewport = viewport ?? Viewport,
        };

    public Task<PreparedObservation> ObserveAsync(SettleMode mode)
    {
        Looks.Add(mode);
        return Task.FromResult(Prepare(Capture(), Redact));
    }

    /// <summary>Upstream's <c>observe(mode, target, clock)</c>: a test host ignores the target and clock the way its capture does.</summary>
    public Task<PreparedObservation> ObserveAsync(SettleMode mode, RecordedTarget? target, ISettleClock? clock) =>
        ObserveAsync(mode);

    /// <summary>A raw look as the feed prepares it: redacted, indexed, and cut at the default byte budget.</summary>
    internal static PreparedObservation Prepare(Observation observation, Redactor redactor) =>
        global::E2E.AgentObservation.PrepareObservation(
            observation.ToSession(),
            new PrepareObservationOptions { Redactor = redactor, MaxBytes = E2EDefaults.MaxObservationBytes }
        );

    /// <summary>The order the replay asked the host for its upload authorization, an action slot, and the before hook (.NET-only).</summary>
    public List<string> Gates { get; } = [];

    /// <summary>The upload policy: throws to refuse the paths (.NET-only; upstream's dispatcher owns it).</summary>
    public Action<IReadOnlyList<string>>? UploadPolicy { get; set; }

    public void AuthorizeUpload(IReadOnlyList<string> paths)
    {
        Gates.Add("authorize");
        UploadPolicy?.Invoke(paths);
    }

    public bool TryReserve()
    {
        Gates.Add("reserve");
        return true;
    }

    public Task BeforeAsync()
    {
        Gates.Add("before");
        return Task.CompletedTask;
    }

    /// <summary>Upstream's host <c>callTool</c> (<c>makeHost</c> of <c>helpers/replay-host.ts</c>): none of the tools a test names is found by default.</summary>
    public Func<ReplayToolCall, Task<ReplayToolResult>> CallTool { get; set; } =
        _ => Task.FromResult(new ReplayToolResult(ReplayToolStatus.Failed, Why: "no project tools"));

    /// <summary>The calls the replay ran and recorded, in order (upstream's <c>commitReplayedTool</c>).</summary>
    public List<E2E.Cache.CompletedToolCall> ReplayedTools { get; } = [];

    /// <summary>Upstream's host <c>settle</c> override of <c>makeHost</c>: what a test swaps in for the settling look. None looks like <c>ObserveAsync</c>.</summary>
    public Func<SettleMode, Task>? OnSettle { get; set; }

    /// <summary>Upstream's host <c>settle</c>: waits for the screen to settle, a look the replay keeps no evidence of.</summary>
    public Task SettleAsync(SettleMode mode) => OnSettle is { } settle ? settle(mode) : ObserveAsync(mode);

    /// <summary>Upstream's host <c>traceEligible</c>: false once a look has lost its semantic evidence, which a test flips as upstream's getter does.</summary>
    public bool TraceEligible { get; set; } = true;

    public Task<ReplayToolResult> CallToolAsync(ReplayToolCall call) => CallTool(call);

    public void CommitReplayedTool(E2E.Cache.CompletedToolCall call) => ReplayedTools.Add(call);

    public void MarkActing() { }

    public Task CommitAsync(RecordedAction action)
    {
        Committed.Add(action);
        return Task.CompletedTask;
    }

    /// <summary>The options of each tap and double tap, in call order.</summary>
    public List<ClickOptions?> Clicks { get; } = [];

    private Task Click(string name, ExecutorTarget target, ClickOptions? options)
    {
        Clicks.Add(options);
        return Act(name, target.Id);
    }

    private Task Act(string name, object? detail = null)
    {
        Calls.Add(name);
        _onAction?.Invoke(name, detail);
        return Task.CompletedTask;
    }

    private sealed class Grammar(TestHost host) : IExecutorActions
    {
        public Task TapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => host.Click("tap", target, options);

        public Task DoubleTapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => host.Click("doubleTap", target, options);

        public Task SecondaryTapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => host.Click("secondaryTap", target, options);

        public Task LongPressAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            host.Act("longPress", target.Id);

        public Task HoverAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            host.Act("hover", target.Id);

        public Task DragAsync(
            ExecutorTarget source,
            ExecutorTarget destination,
            CancellationToken cancellationToken = default
        ) => host.Act("drag", (source.Id, destination.Id));

        public Task TypeAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default) =>
            host.Act("type", (target.Id, value));

        public async Task<TypeParamResult> TypeParamAsync(
            ExecutorTarget target,
            string path,
            CancellationToken cancellationToken = default
        )
        {
            await host.Act("typeParam", (target.Id, path));
            return TypeParamResult.Filled;
        }

        public Task TypeSecretAsync(
            ExecutorTarget target,
            string secretName,
            CancellationToken cancellationToken = default
        ) => host.Act("typeSecret", (target.Id, secretName));

        public Task ClearAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            host.Act("clear", target.Id);

        public Task PressAsync(ExecutorTarget? target, string key, CancellationToken cancellationToken = default) =>
            host.Act("press", (target?.Id, key));

        public Task TypeTextAsync(
            string value,
            TypeTextOptions? options = null,
            CancellationToken cancellationToken = default
        ) => host.Act("typeText", (value, options?.Replace == true));

        public Task PressKeyAsync(string key, CancellationToken cancellationToken = default) =>
            host.Act("pressKey", key);

        public Task DismissKeyboardAsync(CancellationToken cancellationToken = default) => host.Act("dismissKeyboard");

        public Task SelectAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default) =>
            host.Act("select", (target.Id, value));

        public Task CheckAsync(ExecutorTarget target, bool check, CancellationToken cancellationToken = default) =>
            host.Act("check", (target.Id, check));

        public Task UploadAsync(
            ExecutorTarget target,
            IReadOnlyList<string> paths,
            CancellationToken cancellationToken = default
        ) => host.Act("upload", (target.Id, paths));

        public Task ScrollToAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            host.Act("scrollTo", target.Id);

        public async Task<PointTapResult> TapAtAsync(Point point, CancellationToken cancellationToken = default)
        {
            await host.Act("tapAt", (point.X, point.Y)).ConfigureAwait(false);
            return new PointTapResult(point, null, "");
        }

        public async Task<PointTapResult> HoverAtAsync(Point point, CancellationToken cancellationToken = default)
        {
            await host.Act("hoverAt", (point.X, point.Y)).ConfigureAwait(false);
            return new PointTapResult(point, null, "");
        }

        public async Task<PointDragResult> DragAtAsync(
            Point from,
            Point to,
            CancellationToken cancellationToken = default
        )
        {
            await host.Act("dragAt", (from.X, from.Y, to.X, to.Y)).ConfigureAwait(false);
            return new PointDragResult(from, to, null, null, "");
        }

        public async Task<PointDragResult> SwipeAtAsync(
            Point from,
            Point to,
            CancellationToken cancellationToken = default
        )
        {
            await host.Act("swipeAt", (from.X, from.Y, to.X, to.Y)).ConfigureAwait(false);
            return new PointDragResult(from, to, null, null, "");
        }

        public Task<PointHit> HitTestAsync(Point point, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PointHit(point, null, null, ""));

        public Task ScrollUntilAsync(
            string text,
            ScrollDirection direction,
            ExecutorTarget? list = null,
            CancellationToken cancellationToken = default
        ) => host.Act("scrollUntil", (text, direction, list?.Id));

        public Task ScrollAsync(
            ExecutorTarget? list,
            ScrollDirection direction,
            int times = 1,
            CancellationToken cancellationToken = default
        ) => host.Act("scroll", (direction, list?.Id));

        public Task NavigateAsync(string url, CancellationToken cancellationToken = default) =>
            host.Act("navigate", url);

        public Task BackAsync(CancellationToken cancellationToken = default) => host.Act("back");

        public Task ResizeAsync(TraceViewport size, CancellationToken cancellationToken = default) =>
            host.Act("resize", size);

        public Task SwitchTabAsync(int tab, CancellationToken cancellationToken = default) =>
            host.Act("switchTab", tab);

        public Task CloseTabAsync(int tab, CancellationToken cancellationToken = default) => host.Act("closeTab", tab);
    }
}
