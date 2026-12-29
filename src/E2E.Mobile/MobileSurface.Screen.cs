// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>Who acts through a <see cref="MobileSurface"/>. Replaced by the <see cref="OperationContext"/> every action carries.</summary>
[Obsolete(
    "Every action now carries an OperationContext; the session no longer has an origin of its own. Removed in the next release."
)]
public enum ActionOrigin
{
    /// <summary>A test's own step.</summary>
    Test,

    /// <summary>The agent.</summary>
    Agent,
}

/// <summary>
/// Action data only: a bound node never retains a projected snapshot through parent links. <c>RefsGeneration</c> is the
/// capture <c>Ref</c> and <c>ControlRef</c> came from, pinned on every action so agent-device refuses them once a newer capture supersedes it.
/// <c>OriginUnknown</c> is whether the capture <c>Node.Rect</c> came from could not place its window on the screen.
/// <c>CaptureViewport</c> is the size that capture reported for the screen, which <c>ViewportIntersectionAsync</c> confirms before it measures.
/// <c>TakesText</c> is whether <c>fill</c> and <c>clear</c> may type into the node, judged with the children <c>Node</c> leaves out.
/// <c>LocatedBy</c> is the locator a locate matched the node with, when one did, so a covered action's retry finds it again.
/// </summary>
internal sealed record NodeBinding(
    string Id,
    string Ref,
    SemanticNode Node,
    string ControlRef,
    IReadOnlyDictionary<string, bool> States,
    long? RefsGeneration,
    bool TakesText,
    bool OriginUnknown,
    ViewportSize? CaptureViewport,
    int Ordinal,
    int Lookalikes,
    ScreenRead Read,
    LocatorExpression? LocatedBy,
    TapBlock? TapBlock = null,
    TapBlock? ControlTapBlock = null
);

/// <summary>
/// What a read of the screen says about itself: when it started and how long it took, the actions sent before it, whether it lists the
/// whole screen, a digest of where things are on it, and its keyboard. Upstream's <c>ScreenRead</c>.
/// </summary>
internal sealed record ScreenRead(
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    int Action,
    bool Complete,
    string Layout,
    bool? KeyboardVisible,
    bool KeyboardSettling,
    CaptureBlock? KeyboardBlock,
    double? KeyboardTop
);

/// <summary>
/// Why a capture does not let a tap go out; <paramref name="AllowPress"/> when a plain press by ref may, since the driver
/// hit-tests it. Upstream's <c>CaptureBlock</c>.
/// </summary>
internal sealed record CaptureBlock(string Message, bool AllowPress = false);

/// <summary>
/// What keeps a tap off a node: the keyboard covers it (<see cref="Covered"/>, upstream's <c>'covered'</c>), or what
/// <see cref="Capture"/> says. Upstream's <c>TapBlock</c>.
/// </summary>
internal sealed record TapBlock(CaptureBlock? Capture)
{
    /// <summary>The keyboard covers the node.</summary>
    public static TapBlock Covered { get; } = new((CaptureBlock?)null);
}

/// <summary>The commands that tap a node's ref. Upstream's <c>TapMethod</c>.</summary>
internal enum TapMethod
{
    Press,
    LongPress,
    Fill,
}

internal sealed partial class MobileSurface
{
    /// <summary>
    /// How far the dismissing drag travels, as a share of the viewport: short enough that a list under the finger
    /// barely moves, long enough for a scroll view to read it as a drag and let go of the keyboard. The same ratio
    /// Maestro's <c>hideKeyboard</c> uses.
    /// </summary>
    private const double KeyboardDragRatio = 0.03;

    /// <summary>How long the downward pan that dismisses an interactive keyboard takes. Upstream's <c>KEYBOARD_PAN_MS</c>.</summary>
    private static readonly TimeSpan KeyboardPan = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// Waits between captures while the keyboard reads as moving (<see cref="KeyboardUnknown.Settling"/>): an iPhone keyboard
    /// slides in or out in about a third of a second, longer on a loaded simulator, and a reading taken mid-slide can say
    /// neither way. Upstream's <c>KEYBOARD_SETTLE_BACKOFF_MS</c>.
    /// </summary>
    private static readonly int[] KeyboardSettleBackoffMilliseconds = [0, 250, 500, 1_000];

    /// <summary>What a test does instead when the engine cannot send the keyboard away.</summary>
    private const string KeyboardAlternatives =
        "Tap the app's own Done or close control, or press Enter on the field when submitting is what you want.";

    /// <summary>Why a tap the soft keyboard covers is refused. Upstream's <c>KEYBOARD_COVER</c>.</summary>
    private const string KeyboardCover =
        "The soft keyboard covers the tap point. Use screen.keyboard.dismiss(), the app's Done button, or scroll the target above the keyboard";

    /// <summary>The <see cref="Exception.Data"/> key of the refusal <see cref="KeyboardCoverError"/> builds. .NET-only: <see cref="EngineException"/> is sealed, so upstream's <c>KeyboardCoverError</c> subclass is a marker.</summary>
    private const string KeyboardCoverMarker = "E2E.Mobile.KeyboardCover";

    /// <summary>How many located bindings a session keeps; the oldest goes first. Upstream's <c>MAX_LOCATED_REFS</c>.</summary>
    private const int MaxLocatedRefs = 2048;

    private Dictionary<string, NodeBinding> _generation = [];

    /// <summary>Action data of the nodes a locate matched, in the order it bound them, independent of the observation's generation.</summary>
    private readonly OrderedDictionary<string, NodeBinding> _located = [];

    /// <summary>Locators of one test may resolve at once, and an action reads the map while a locate fills it.</summary>
    private readonly Lock _locatedLock = new();

    /// <summary>The newest projected screen, whose capture generation the refs of an action must come from.</summary>
    private ProjectedSnapshot? _latestScreen;

    /// <summary>
    /// Latest capture taken before any further input, reused by screen swipes to read the scroll container and keyboard bounds without
    /// re-capturing. Upstream's <c>unchangedCapture</c>.
    /// </summary>
    private (RawSnapshot Raw, ProjectedSnapshot Projected, DateTimeOffset At)? _unchangedCapture;

    /// <summary>
    /// How long a screen swipe reuses the latest capture to locate its scroll container. Older captures are discarded because the app can
    /// update on its own, such as loading a list or showing a banner. Kept separate from <c>transition</c> because tests can set
    /// <c>transition: 0</c> while <c>scrollUntilVisible</c> still swipes right after each read. Upstream's <c>CAPTURE_REUSE_MS</c>.
    /// </summary>
    private static readonly TimeSpan CaptureReuse = TimeSpan.FromMilliseconds(500);

    /// <summary>The screen as last projected before the last action, with its keyboard state, to tell controls that were already there from ones that came with it.</summary>
    private ProjectedSnapshot? _screenBeforeAction;

    /// <summary>When this session last acted on the device (an input or an app launch). The screen may be in transition for a while after.</summary>
    private DateTimeOffset _lastActionAt = DateTimeOffset.MinValue;

    /// <summary>How many actions this session has sent. A read records it, so a later check knows whether an action went out since. Upstream's <c>actions</c>.</summary>
    private int _actions;

    /// <summary>The action count of the newest read a caller saw, so a point placed from it is current. Null before the first read. Upstream's <c>screenReadAction</c>.</summary>
    private int? _screenReadAction;

    /// <summary>
    /// Until when the next action on a control after an Android launch checks that the screen stopped moving: unbounded until the first
    /// such action starts its two seconds. Null once an input went out, and on iOS. Upstream's <c>launchRestUntil</c>.
    /// </summary>
    private DateTimeOffset? _launchRestUntil;

    /// <summary>When a test's swipe or scroll last went out without agent-device's stabilization wait; <see cref="DateTimeOffset.MinValue"/> when nothing is pending.</summary>
    private DateTimeOffset _skippedStabilizationAt = DateTimeOffset.MinValue;

    /// <summary>
    /// How long after the last action a read must start to be compared with the screen before it: a transition can start shortly after
    /// a tap. Upstream's <c>SAME_SCREEN_READ_MS</c>.
    /// </summary>
    private static readonly TimeSpan SameScreenRead = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// How long after a test's swipe or scroll skipped agent-device's stabilization wait, or after the first control action of an
    /// Android launch, an action first confirms the screen stopped moving. A list still coasting swallows a tap to stop itself, so the
    /// press would report success and change nothing. Upstream's <c>STEADY_MS</c>.
    /// </summary>
    private static readonly TimeSpan Steady = TimeSpan.FromSeconds(2);

    /// <summary>Pause between the reads that confirm the screen stopped moving. Upstream's <c>STEADY_POLL_MS</c>.</summary>
    private static readonly TimeSpan SteadyPoll = TimeSpan.FromMilliseconds(100);

    /// <summary>Pause between the tries of an action whose target a view or the keyboard covers. Upstream's <c>COVER_POLL_MS</c>.</summary>
    private static readonly TimeSpan CoverPoll = TimeSpan.FromMilliseconds(100);

    /// <summary>Pause between the reads that confirm a toggle took the state a check or uncheck tapped it into. Upstream's <c>CHECKED_POLL_MS</c>.</summary>
    private static readonly TimeSpan CheckedPoll = TimeSpan.FromMilliseconds(100);

    /// <summary>Time left below which a read-back stops, so the last read is not begun just to be cut off. Upstream's <c>CHECKED_MARGIN_MS</c>.</summary>
    private static readonly TimeSpan CheckedMargin = TimeSpan.FromMilliseconds(50);

    /// <summary>The screen size this session learned, when it has one. Upstream's <c>knownViewport</c>.</summary>
    internal ViewportSize? KnownViewport => _knownViewport;

    /// <summary>Whether the last action is still within the transition budget.</summary>
    internal bool InTransition =>
        _runtime.Clock.GetUtcNow() - _lastActionAt < TimeSpan.FromMilliseconds(Options.TransitionMilliseconds);

    /// <summary>The screen as the last look projected it. An action records it as the screen before the action.</summary>
    internal ProjectedSnapshot? LatestScreen => _latestScreen;

    /// <summary>The clock the surface reads. Upstream reads <c>Date.now()</c>.</summary>
    internal DateTimeOffset NowUtc => _runtime.Clock.GetUtcNow();

    /// <summary>
    /// Pauses up to <see cref="CoverPoll"/> before the next try of an action whose target is covered, ending early when the operation
    /// aborted, as upstream's <c>sleep</c> does when its signal aborts.
    /// </summary>
    internal async Task PauseCoverAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _runtime.Delay(CoverPoll, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The pause ends at once; the next try reports the abort.
            return;
        }
    }

    /// <summary>What agent-device is told about settling after an action: the quiet window, or nothing when <c>Settle</c> is off.</summary>
    internal JsonObject SettleArgs() =>
        Options.Settle
            ? DeviceArgs.Of(
                ("settle", JsonValue.Create(true)),
                ("settleQuietMs", JsonValue.Create(Options.SettleMilliseconds))
            )
            : new JsonObject();

    /// <summary>The settle wait one action carries: a test's step carries none.</summary>
    internal JsonObject ActionSettle(OperationContext context) =>
        context.Origin == OperationOrigin.Test ? new JsonObject() : SettleArgs();

    /// <summary>
    /// Runs a fixture command that changes the screen (a back, the home screen, a dismissed alert or keyboard, a
    /// rotation) and records it as an action, so a control that arrives with the change waits out the transition
    /// budget before a test acts on it, as it does after a tap. Without this a <c>context.back()</c> followed by a tap
    /// lands where the returning screen has not yet arrived.
    /// </summary>
    internal async Task<T> ScreenCommandAsync<T>(
        string label,
        Func<IDeviceClient, CancellationToken, Task<T>> run,
        CancellationToken cancellationToken
    )
    {
        var before = _latestScreen;
        // The screen can change even when the command fails.
        _unchangedCapture = null;
        var result = await CommandAsync(label, run, cancellationToken).ConfigureAwait(false);
        MarkAction(before);
        return result;
    }

    /// <summary>
    /// Runs a device command that changes the screen (the home screen, a dismissed alert, a rotation, a fold, a locale change) through
    /// <see cref="DeviceCommandAsync{T}"/> and records it as an action, so a control that arrives with the change waits out the transition budget
    /// before a test acts on it, as it does after a tap. Upstream's <c>deviceScreenCommand</c>.
    /// </summary>
    internal async Task<T> DeviceScreenCommandAsync<T>(
        string label,
        Func<IDeviceClient, CancellationToken, Task<T>> run,
        CancellationToken cancellationToken
    )
    {
        var before = _latestScreen;
        // The screen can change even when the command fails.
        _unchangedCapture = null;
        var result = await DeviceCommandAsync(label, run, cancellationToken).ConfigureAwait(false);
        MarkAction(before);
        return result;
    }

    /// <summary>
    /// Records an action the device received: the screen as it was projected before it, and when it returned. The
    /// transition budget counts from the return, since the input lands late in the command's own round trip.
    /// </summary>
    internal void MarkAction(ProjectedSnapshot? before)
    {
        _screenBeforeAction = before is not null && ReadsLastAction(before.Read) ? before : null;
        _actions++;
        _lastActionAt = _runtime.Clock.GetUtcNow();
        _unchangedCapture = null;
        _launchRestUntil = null;
    }

    /// <summary>
    /// Forgets the screen after a launch or a close. There is no screen before it worth matching against: every
    /// control of whatever shows next is arriving, whatever the previous screen looked like, and none of its
    /// bindings names a node that still exists.
    /// </summary>
    private void ScreenReplaced()
    {
        MarkAction(null);
        _generation = [];
        ClearLocated();
    }

    private void ClearLocated()
    {
        lock (_locatedLock)
        {
            _located.Clear();
        }
    }

    /// <summary>
    /// Resolves a locator against a fresh snapshot of the screen and binds only the matches, so the observation's ids stay valid.
    /// Upstream's <c>locate</c>.
    /// </summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        RequireApp();
        var raw = await LocateSnapshotAsync(InputBudget("locate", timeout, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        if (raw is null)
        {
            return [];
        }

        var projected = Project(raw);
        TraceScreen(raw, projected);
        var matches = DeviceLocator.ResolveExpression(expression, projected.Index, Options.Platform);
        lock (_locatedLock)
        {
            foreach (var entry in matches)
            {
                _located[entry.Id] = Bind(entry, projected, expression);
            }

            while (_located.Count > MaxLocatedRefs)
            {
                _located.RemoveAt(0);
            }
        }

        return
        [
            .. matches.Select(entry =>
            {
                var node = SnapshotProjection.WithEmptyState(entry.Node);
                // A box read while the keyboard moves is not where the node ends up.
                return projected.Read.KeyboardSettling ? node with { Rect = null } : node;
            }),
        ];
    }

    /// <summary>
    /// Snapshot for a locate; null for a screen agent-device could not read yet (an app still on its splash, or one iOS does not
    /// report running yet after a launch). The harness polls a locate until its deadline, so that screen matches nothing and the
    /// poll waits for it to render. When what is left of the budget cannot fit another capture as long as this one, the locate fails
    /// with the reason instead: the budget bounds every capture, so an unreadable one never outlasts it, and the wait that ends on
    /// an unreadable screen says so.
    /// </summary>
    private async Task<RawSnapshot?> LocateSnapshotAsync(InputBudget budget, CancellationToken cancellationToken)
    {
        var started = _runtime.Clock.GetUtcNow();
        try
        {
            return await SnapshotOrEmptyAsync(false, budget, cancellationToken).ConfigureAwait(false);
        }
        catch (EngineException cause)
            when (!cancellationToken.IsCancellationRequested
                && (DeviceErrors.IsUnreadableCapture(cause) || (_launching && DeviceErrors.IsAppNotRunning(cause)))
                && budget.Remaining >= _runtime.Clock.GetUtcNow() - started
            )
        {
            return null;
        }
    }

    /// <summary>
    /// Hands the harness the capture a locate matched against, for the trace: the screen the step acted on, at no cost of another
    /// snapshot. A screen whose viewport is not known yet is skipped rather than probed.
    /// </summary>
    private void TraceScreen(RawSnapshot raw, ProjectedSnapshot projected)
    {
        if (_screenSink is not { } sink || _knownViewport is not { } known)
        {
            return;
        }

        var viewport = ShownViewport(known);

        try
        {
            sink(
                new Observation
                {
                    Route = LocationFor(raw, projected, viewport) ?? "",
                    Roots = [SnapshotProjection.ScreenRoot(projected.Roots, viewport)],
                    Viewport = new TraceViewport((int)Math.Round(viewport.Width), (int)Math.Round(viewport.Height)),
                    Truncated = raw.Truncated || raw.Sparse,
                }
            );
        }
        catch (Exception)
        {
            // The trace is a reader of the attempt, never a reason it fails.
        }
    }

    public bool MeasuresViewport => true;

    /// <summary>
    /// Whether a positive area of a node is on the screen, read off the capture that located it. agent-device clips each rect to the window
    /// and to its scrolling ancestors, and leaves out a node with nothing on screen, so a rect is only the visible part of a box: the share
    /// of the whole is unknown, and the answer carries no <c>Ratio</c>. The screen is the one <c>ViewportForAsync</c> confirms, as
    /// <c>ObserveAsync</c> does: a capture whose size is not the known screen's asks the device. A rect whose window could not be placed on
    /// the screen is refused rather than guessed at. Upstream's <c>viewportIntersection</c>.
    /// </summary>
    public async Task<ViewportIntersection> ViewportIntersectionAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        RequireApp();
        var entry = Resolve(node);
        if (entry.OriginUnknown)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"whether node {node.Ref.Id} is in the viewport is unknown: the {DeviceErrors.OriginUnknownBounds}",
                retryable: false
            );
        }

        if (entry.Node.Rect is not { } rect)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"node {node.Ref.Id} has no bounds on the screen, so whether it is in the viewport is unknown",
                retryable: false
            );
        }

        var screen = await ViewportForAsync(
                entry.CaptureViewport,
                InputBudget(
                    "viewport intersection",
                    context.Timeout ?? ActionTimeout,
                    cancellationToken,
                    context.TimeoutSignal
                ),
                cancellationToken
            )
            .ConfigureAwait(false);
        var width = Math.Min(rect.X + rect.Width, screen.Width) - Math.Max(rect.X, 0);
        var height = Math.Min(rect.Y + rect.Height, screen.Height) - Math.Max(rect.Y, 0);
        return new ViewportIntersection(width > 0 && height > 0);
    }

    /// <summary>The binding of a located node, or of a node of the newest observation, or <c>NODE_STALE</c>.</summary>
    internal NodeBinding Resolve(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Resolve(node.Ref);
    }

    /// <summary>The binding of a located node, or of a node of the newest observation, or <c>NODE_STALE</c>.</summary>
    internal NodeBinding Resolve(NodeRef node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (TryGetLocated(node.Id, out var located))
        {
            return located;
        }

        return _generation.TryGetValue(node.Id, out var entry)
            ? entry
            : throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"node {node.Id} is not part of the newest observation",
                retryable: true
            );
    }

    private bool TryGetLocated(string id, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out NodeBinding? entry)
    {
        lock (_locatedLock)
        {
            return _located.TryGetValue(id, out entry);
        }
    }

    /// <summary>The target of a command: the node's agent-device ref, or its toggle's inner control when <paramref name="control"/> is set.</summary>
    internal static (string Key, JsonNode? Value) ActionTarget(NodeBinding entry, bool control = false)
    {
        var reference = control ? entry.ControlRef : entry.Ref;
        return reference.Length == 0
            ? throw DeviceSupport.NotActionable($"node {entry.Id} has no agent-device ref to act on")
            : (
                "ref",
                JsonValue.Create(
                    entry.RefsGeneration is { } generation ? $"@{reference}~s{generation}" : "@" + reference
                )
            );
    }

    /// <summary>
    /// The node a toggle press must land on. UIKit reports a settings row as a labelled <c>Switch</c> spanning the
    /// whole row with the real control as an unlabelled <c>Switch</c> child at its trailing edge. A press at the
    /// row's centre hits the label and changes nothing. The innermost same-role descendant with a ref is the control.
    /// A SwiftUI <c>Menu</c>'s control is the button inside it (<see cref="SnapshotProjection.MenuTriggerOf"/>).
    /// A node without one is its own.
    /// </summary>
    private static ProjectedNode ControlOf(ProjectedNode entry, IReadOnlyList<ProjectedNode> snapshot)
    {
        var role = entry.Node.Role;
        if (role is not ("switch" or "checkbox"))
        {
            return SnapshotProjection.MenuTriggerOf(entry, snapshot) ?? entry;
        }

        var control = entry;
        var depth = 0;
        foreach (var candidate in snapshot)
        {
            if (
                candidate.Ref.Length == 0
                || candidate.Node.Role != role
                || !SnapshotProjection.IsWithin(candidate, entry)
            )
            {
                continue;
            }

            var candidateDepth = DepthBelow(candidate, entry);
            if (candidateDepth > depth)
            {
                control = candidate;
                depth = candidateDepth;
            }
        }

        return control;
    }

    /// <summary>Number of parent hops from <paramref name="entry"/> up to <paramref name="ancestor"/>.</summary>
    private static int DepthBelow(ProjectedNode entry, ProjectedNode ancestor)
    {
        var hops = 0;
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            hops++;
            if (ReferenceEquals(current, ancestor))
            {
                return hops;
            }
        }

        return hops;
    }

    /// <summary>A covered retry whose locator no longer finds one node of the role the action aimed at: re-resolve. Upstream's <c>coverMoved</c>.</summary>
    private static EngineException CoverMoved(NodeBinding entry) =>
        new(
            EngineErrorCodes.NodeStale,
            $"node {entry.Id} changed while the action waited for its cover to go; re-resolve",
            retryable: true
        );

    /// <summary>Copies the fields actions use and pre-resolves a toggle's inner control.</summary>
    private static NodeBinding Bind(
        ProjectedNode entry,
        ProjectedSnapshot snapshot,
        LocatorExpression? locatedBy = null
    )
    {
        var placed = LookalikesIn(snapshot.Index).Places.TryGetValue(entry, out var place);
        var control = ControlOf(entry, snapshot.Index);
        return new(
            entry.Id,
            entry.Ref,
            entry.Node,
            control.Ref,
            entry.States,
            snapshot.RefsGeneration,
            SnapshotProjection.MayTakeText(entry.Node),
            snapshot.OriginUnknown,
            snapshot.Screen,
            placed ? place.Ordinal : -1,
            placed ? place.Group.Count : 0,
            snapshot.Read,
            locatedBy,
            TapBlockOf(entry, snapshot),
            TapBlockOf(control, snapshot)
        );
    }

    /// <summary>
    /// What keeps a tap off a node in this read. A key or button of the keyboard itself, with a ref and a box, is tapped whatever
    /// the capture could not tell. Upstream's <c>tapBlock</c>.
    /// </summary>
    private static TapBlock? TapBlockOf(ProjectedNode entry, ProjectedSnapshot snapshot)
    {
        if (entry.KeyboardCovered)
        {
            return TapBlock.Covered;
        }

        var measured = entry.Node.Rect is { Width: > 0, Height: > 0 };
        if (entry.OnKeyboard && entry.Ref.Length > 0 && measured)
        {
            return null;
        }

        return snapshot.Read.KeyboardBlock is { } block ? new TapBlock(block) : null;
    }

    private static (string? Role, string? TestId, string? Name, string? Text) LookalikeKey(SemanticNode node) =>
        (node.Role, node.TestId, node.Name, node.Text);

    /// <summary>A read's nodes grouped by role, test id, name, and text, and each node's place in its group. Upstream's <c>Lookalikes</c>.</summary>
    private sealed record LookalikeGroups(
        IReadOnlyDictionary<(string?, string?, string?, string?), List<ProjectedNode>> Groups,
        IReadOnlyDictionary<ProjectedNode, (int Ordinal, List<ProjectedNode> Group)> Places
    );

    private static readonly ConditionalWeakTable<IReadOnlyList<ProjectedNode>, LookalikeGroups> LookalikesByIndex = [];

    /// <summary>Upstream's <c>lookalikesIn</c>.</summary>
    private static LookalikeGroups LookalikesIn(IReadOnlyList<ProjectedNode> index) =>
        LookalikesByIndex.GetValue(index, static nodes =>
        {
            var groups = new Dictionary<(string?, string?, string?, string?), List<ProjectedNode>>();
            var places = new Dictionary<ProjectedNode, (int, List<ProjectedNode>)>();
            foreach (var entry in nodes)
            {
                var key = LookalikeKey(entry.Node);
                if (!groups.TryGetValue(key, out var group))
                {
                    groups[key] = group = [];
                }

                places[entry] = (group.Count, group);
                group.Add(entry);
            }

            return new LookalikeGroups(groups, places);
        });

    /// <summary>The nodes of a read that share the entry's role and test id (<c>Named</c>), and also its name and text (<c>Alike</c>). Upstream's <c>lookalikes</c>.</summary>
    private static (
        Func<IReadOnlyList<ProjectedNode>, List<ProjectedNode>> Named,
        Func<IReadOnlyList<ProjectedNode>, IReadOnlyList<ProjectedNode>> Alike
    ) Lookalikes(NodeBinding entry)
    {
        var node = entry.Node;
        List<ProjectedNode> Named(IReadOnlyList<ProjectedNode> nodes) =>
            [.. nodes.Where(candidate => candidate.Node.Role == node.Role && candidate.Node.TestId == node.TestId)];
        IReadOnlyList<ProjectedNode> Alike(IReadOnlyList<ProjectedNode> nodes) =>
            LookalikesIn(nodes).Groups.TryGetValue(LookalikeKey(node), out var group) ? group : [];
        return (Named, Alike);
    }

    /// <summary>Whether <see cref="FindTapped"/> can follow the entry at all: it stood alone in the read the tap aimed at. Upstream's <c>standsAlone</c>.</summary>
    private static bool StandsAlone(NodeBinding entry, IReadOnlyList<ProjectedNode> before)
    {
        var (named, alike) = Lookalikes(entry);
        return (entry.Node.TestId is not null && named(before).Count == 1) || alike(before).Count == 1;
    }

    /// <summary>
    /// The toggle a check or uncheck tapped, in a read taken after the tap, or null when the screen cannot tell it (the caller counts
    /// that as replaced and confirms nothing). The tree holds no identity, so only a toggle that stood alone before the tap is followed:
    /// the one node with its role and test id, else the one with its role, test id, name and text. It is then looked up by its test id
    /// when it has one, wherever it stands and whatever it reads, else by role, name and text at its old bounds. With lookalikes on the
    /// screen nothing is confirmed, since a row that left, moved or was refilled cannot be told from the tapped one. Nor can a lookalike
    /// that takes its place at its bounds, or a control on the next screen that has its test id. Upstream's <c>findTapped</c>.
    /// </summary>
    private static ProjectedNode? FindTapped(
        NodeBinding entry,
        IReadOnlyList<ProjectedNode> index,
        IReadOnlyList<ProjectedNode> before
    )
    {
        var (named, alike) = Lookalikes(entry);
        if (entry.Node.TestId is not null && named(before).Count == 1)
        {
            var now = named(index);
            return now.Count == 1 ? now[0] : null;
        }

        var here = alike(index);
        if (alike(before).Count != 1 || here.Count != 1)
        {
            return null;
        }

        return SameRect(here[0].Node.Rect, entry.Node.Rect) ? here[0] : null;
    }

    /// <summary>
    /// Re-reads a toggle after the tap of a check or uncheck until it reports the wanted state, as the web engine does after its click:
    /// a tap the app ignores, or one that lands beside the control, fails at the end of the budget instead of passing. A control the
    /// screen no longer shows (an app that replaces a picked option, removes a row, or navigates on change) took the tap, or cannot be
    /// told from a lookalike, so nothing is confirmed and the action is done, as it was before the read-back; only a control found still
    /// in its old state fails. Lookalikes are counted in <paramref name="pressed"/>, the screen the tap aimed at. Reads go on until the
    /// budget is nearly spent, each bounded by what is left of it. When no read showed the control's state (every capture cut short,
    /// unreadable, or failed), the tap's effect is unknown and the failure is <c>ACTION_MAY_HAVE_COMMITTED</c>, so a replay hands the
    /// action off as uncertain instead of failed. Nothing here is retryable: the tap went out, and a retry reading a state the app has
    /// not reported yet would tap it again and flip it back. Upstream's <c>confirmChecked</c>.
    /// </summary>
    internal async Task ConfirmCheckedAsync(
        NodeBinding entry,
        bool wanted,
        ProjectedSnapshot? pressed,
        InputBudget budget,
        CancellationToken cancellationToken
    )
    {
        var verb = wanted ? "check" : "uncheck";
        var before = pressed?.Index ?? [];
        EngineException Unchanged(string detail = "", Exception? cause = null) =>
            new(
                EngineErrorCodes.NotActionable,
                $"{verb} tapped node {entry.Id} but its checked state did not change{detail}",
                retryable: false,
                cause
            );
        EngineException Unconfirmed(Exception? cause = null) =>
            new(
                EngineErrorCodes.ActionMayHaveCommitted,
                $"{verb} tapped node {entry.Id} but no read after the tap showed its checked state; the tap may have changed it",
                retryable: false,
                cause
            );

        // A control that was ambiguous when tapped is never followed, so no read, truncated or not, can show its state: the action is
        // done, as before the read-back.
        if (!StandsAlone(entry, before))
        {
            return;
        }

        // Whether a read after the tap found the control still in its old state.
        var seenUnchanged = false;
        while (true)
        {
            ProjectedNode? found = null;
            var truncated = false;
            Exception? unreadable = null;
            try
            {
                var raw = await SnapshotAsync(false, budget, cancellationToken).ConfigureAwait(false);
                var index = Project(raw).Index;
                truncated = IsTruncated(raw);
                found = FindTapped(entry, index, before);
            }
            catch (EngineException cause)
            {
                if (cancellationToken.IsCancellationRequested || cause.Code == EngineErrorCodes.Cancelled)
                {
                    throw;
                }

                if (!DeviceErrors.IsUnreadableCapture(cause))
                {
                    if (!seenUnchanged)
                    {
                        throw Unconfirmed(cause);
                    }

                    if (cause.Code is EngineErrorCodes.ActionMayHaveCommitted or EngineErrorCodes.OperationTimeout)
                    {
                        throw Unchanged(" before the device answered the last read", cause);
                    }

                    throw;
                }

                // A capture the app is still drawing says nothing about the toggle.
                unreadable = cause;
                truncated = true;
            }

            var remaining = budget.Remaining;

            // A truncated or sparse capture may simply omit the control, so a miss there says nothing about replacement: read again.
            if (found is null && !truncated)
            {
                return;
            }

            bool? isChecked = found is not null && found.States.TryGetValue("checked", out var state) ? state : null;
            if (isChecked == wanted)
            {
                return;
            }

            if (isChecked is not null)
            {
                seenUnchanged = true;
            }

            // Read again while a read can still start with a margin to spare: each read is bounded by the budget, so a slow one cannot
            // overrun it, and the last one is not begun just to be cut off.
            if (remaining <= CheckedMargin)
            {
                throw seenUnchanged ? Unchanged("", unreadable) : Unconfirmed(unreadable);
            }

            var sleep = remaining - CheckedMargin < CheckedPoll ? remaining - CheckedMargin : CheckedPoll;
            try
            {
                await _runtime.Delay(sleep, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw DeviceSupport.Cancelled($"{verb} cancelled");
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled($"{verb} cancelled");
            }
        }
    }

    /// <summary>The same control in the newest capture: the binding itself when it came from that capture, else found there again where it was.</summary>
    internal NodeBinding Current(NodeBinding entry)
    {
        if (_latestScreen is not { } latest || entry.RefsGeneration == latest.RefsGeneration)
        {
            return entry;
        }

        return SamePlace(entry, latest.Index) is { } found
            ? Bind(found, latest)
            : throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"node {entry.Id} changed since it was located; re-resolve",
                retryable: true
            );
    }

    /// <summary>The node a binding stands for in a snapshot, when it is still where it was.</summary>
    private static ProjectedNode? SamePlace(NodeBinding entry, IReadOnlyList<ProjectedNode> index) =>
        Refind(entry, index) is { } found && SameRect(found.Node.Rect, entry.Node.Rect) ? found : null;

    /// <summary>The node a binding stands for, in a fresh snapshot: same role, test id, name, and text, and of those the one closest to where it was.</summary>
    private static ProjectedNode? Refind(NodeBinding entry, IReadOnlyList<ProjectedNode> index)
    {
        var candidates = Lookalikes(entry).Alike(index);
        if (candidates.Count <= 1 || entry.Node.Rect is not { } rect)
        {
            return candidates.Count == 0 ? null : candidates[0];
        }

        var was = CentreOf(rect);
        var best = candidates[0];
        var bestDistance = double.PositiveInfinity;
        // Of equally near lookalikes, the one in the same place in document order, when as many stand there as did.
        var ordered = candidates.Count == entry.Lookalikes;
        for (var position = 0; position < candidates.Count; position++)
        {
            var candidate = candidates[position];
            if (candidate.Node.Rect is not { } box)
            {
                continue;
            }

            var at = CentreOf(box);
            var distance = Math.Sqrt(Math.Pow(at.X - was.X, 2) + Math.Pow(at.Y - was.Y, 2));
            if (distance < bestDistance || (distance == bestDistance && ordered && position == entry.Ordinal))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// The single node a covered action's locator finds again in a fresh capture, of the role it aimed at, or <c>NODE_STALE</c>.
    /// A key press also refuses a node that stopped taking keys, since the key would reach whichever field has focus. Upstream's
    /// <c>onlyMatch</c>.
    /// </summary>
    internal ProjectedNode OnlyMatch(
        LocatorExpression locatedBy,
        NodeBinding original,
        IReadOnlyList<ProjectedNode> index,
        bool keyed
    )
    {
        var matches = DeviceLocator.ResolveExpression(locatedBy, index, Options.Platform);
        var found = matches.Count == 1 ? matches[0] : null;
        if (matches.Count != 1 || found is null)
        {
            throw CoverMoved(original);
        }

        if (
            keyed
            && !Keyboard.TypesIntoNode(
                original with
                {
                    Node = found.Node,
                    TakesText = SnapshotProjection.MayTakeText(found.Node),
                }
            )
        )
        {
            throw DeviceSupport.NotActionable(
                $"node {original.Id} stopped taking keys while it waited for its cover to go, so the key would reach whichever field has focus; nothing was sent"
            );
        }

        if (found.Node.Role != original.Node.Role)
        {
            throw CoverMoved(original);
        }

        return found;
    }

    /// <summary>
    /// The drop target of a drag: its newest binding, or on a covered retry the node its locator finds again in the newest capture.
    /// Upstream's <c>dropTarget</c>.
    /// </summary>
    internal NodeBinding DropTarget(NodeRef node, bool retrying)
    {
        var entry = Resolve(node);
        if (!retrying)
        {
            return Current(entry);
        }

        if (LatestScreen is not { } latest || entry.LocatedBy is null)
        {
            throw CoverMoved(entry);
        }

        return Bind(OnlyMatch(entry.LocatedBy, entry, latest.Index, false), latest);
    }

    /// <summary>
    /// Whether a failed try of a test's own action waits for its cover to go and tries again: only when a view or the keyboard refused
    /// it with nothing sent and the budget still fits a pause and another try as slow as the last. Upstream's <c>retriesCover</c>.
    /// </summary>
    internal bool RetriesCover(Exception? cause, OperationContext operation, InputBudget input, TimeSpan nextTry) =>
        operation.Origin == OperationOrigin.Test
        && (cause?.Data[KeyboardCoverMarker] is true || DeviceErrors.IsCoveredRefusal(cause))
        && !input.Sent
        && input.Remaining > CoverPoll + nextTry;

    private static Point CentreOf(BoundingBox box) => new(box.X + (box.Width / 2), box.Y + (box.Height / 2));

    /// <summary>Whether two rects are the same to the pixel. A missing rect never matches, so a target must be measurable to be stable.</summary>
    private static bool SameRect(BoundingBox? a, BoundingBox? b) =>
        a is not null
        && b is not null
        && Math.Abs(a.X - b.X) < 1
        && Math.Abs(a.Y - b.Y) < 1
        && Math.Abs(a.Width - b.Width) < 1
        && Math.Abs(a.Height - b.Height) < 1;

    /// <summary>Whether a read started long enough after the last action to speak for the screen it left. Upstream's <c>readsLastAction</c>.</summary>
    private bool ReadsLastAction(ScreenRead read) =>
        read.Action == _actions && read.StartedAt - _lastActionAt >= SameScreenRead;

    /// <summary>
    /// How long after the last action a test still waits before acting on a control, zero to act now. Once the transition budget has
    /// passed, nothing waits. Within it, the control is acted on only when a read taken at least <see cref="SameScreenRead"/> after the
    /// action shows the screen and the control where they were before it, with the keyboard unchanged; an older read is taken again
    /// after that long, and a changed screen waits out the whole budget. Upstream's <c>transitionWait</c>.
    /// </summary>
    private TimeSpan TransitionWait(NodeBinding entry)
    {
        var transition = TimeSpan.FromMilliseconds(Options.TransitionMilliseconds);
        if (_runtime.Clock.GetUtcNow() - _lastActionAt >= transition)
        {
            return TimeSpan.Zero;
        }

        if (_screenBeforeAction is not { } before)
        {
            return transition;
        }

        if (!ReadsLastAction(entry.Read))
        {
            return SameScreenRead < transition ? SameScreenRead : transition;
        }

        var unchanged =
            before.Read.Complete
            && entry.Read.Complete
            && before.Read.KeyboardVisible == entry.Read.KeyboardVisible
            && before.Read.Layout == entry.Read.Layout
            && SamePlace(entry, before.Index) is not null;
        return unchanged ? TimeSpan.Zero : transition;
    }

    /// <summary>
    /// A digest of where things are on the screen, the keyboard aside. Text counts only by test id and position, so a counter or a
    /// status label that changes in place is no change. Upstream's <c>layoutOf</c>.
    /// </summary>
    private static string LayoutOf(IReadOnlyList<ProjectedNode> index)
    {
        static string Round(double value) => Invariant(Math.Floor(value + 0.5));
        var rects = new List<string>();
        foreach (var entry in index)
        {
            if (entry.OnKeyboard)
            {
                continue;
            }

            var node = entry.Node;
            if (node.Role == "text")
            {
                if (node.TestId is { } id)
                {
                    rects.Add(node.Rect is { } at ? $"text {id} {Round(at.X)},{Round(at.Y)}" : $"text {id}");
                }
            }
            else if (node.Rect is { } box)
            {
                rects.Add(
                    $"{node.Role} {node.TestId} {Round(box.X)},{Round(box.Y)},{Round(box.Width)},{Round(box.Height)}"
                );
            }
        }

        rects.Sort(StringComparer.Ordinal);
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', rects))));
    }

    /// <summary>
    /// Waits until the control may be acted on (<see cref="TransitionWait"/>) and finds it again after each wait, since the screen
    /// can move while it waits. <paramref name="read"/> asks for a fresh read even when there is nothing to wait for. The budget is the
    /// only signal that a transition is over, since the tree cannot tell a sliding control from a landed one: Android reports a window's
    /// frames while it slides in. When the input's budget cannot cover the wait, it throws <c>OPERATION_TIMEOUT</c> and sends nothing.
    /// Upstream's <c>settled</c>.
    /// </summary>
    internal async Task<NodeBinding> SettledAsync(
        NodeBinding entry,
        InputBudget input,
        CancellationToken cancellationToken,
        bool forInput,
        bool read,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    )
    {
        var current = entry;
        var fresh = !read;
        while (true)
        {
            var wait = TransitionWait(current);
            if (wait == TimeSpan.Zero && fresh)
            {
                return current;
            }

            await WaitOutTransitionAsync(input, wait, cancellationToken).ConfigureAwait(false);
            current = await RelocatedAsync(current, input, cancellationToken, forInput, pick).ConfigureAwait(false);
            fresh = true;
        }
    }

    /// <summary>
    /// Re-reads the control until two complete reads show the same screen layout and the control in the same place, or the
    /// <paramref name="deadline"/> passes, so an action does not land on a screen still moving. An input action keeps the checks
    /// <see cref="RelocatedAsync"/> makes on every read, and a check the action's budget cannot fit fails. Upstream's <c>steadied</c>.
    /// </summary>
    internal async Task<NodeBinding> SteadiedAsync(
        NodeBinding entry,
        InputBudget input,
        CancellationToken cancellationToken,
        bool forInput,
        DateTimeOffset deadline,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    )
    {
        var current = entry;
        while (true)
        {
            var startsAt = _runtime.Clock.GetUtcNow() + SteadyPoll;
            if (startsAt >= deadline)
            {
                return current;
            }

            if (SteadyPoll + current.Read.Duration >= input.Remaining)
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    "the action budget cannot fit the check that the screen stopped moving",
                    retryable: false
                );
            }

            try
            {
                await TimedAsync("wait.stability", () => _runtime.Delay(SteadyPoll, cancellationToken))
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw DeviceSupport.Cancelled("stability wait cancelled");
            }

            if (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled("stability wait cancelled");
            }

            var next = await RelocatedAsync(current, input, cancellationToken, forInput, pick).ConfigureAwait(false);
            var steady =
                current.Read.Complete
                && next.Read.Complete
                && next.Read.Layout == current.Read.Layout
                && SameRect(current.Node.Rect, next.Node.Rect);
            current = next;
            if (steady)
            {
                return current;
            }
        }
    }

    /// <summary>
    /// The binding an action lands on: the control found again where a test or an input needs a fresh read, after the screen it came
    /// with has arrived and, after a launch or a gesture, stopped moving. <paramref name="refuseFill"/> refuses a <c>fill</c> or
    /// <c>clear</c> whose field no longer takes text. The second half of the result, <c>SteadyUntil</c>, is the deadline the screen had
    /// to hold still until, so a covered retry keeps the same rest. Upstream's <c>aimed</c>.
    /// </summary>
    internal async Task<(NodeBinding Target, DateTimeOffset SteadyUntil)> AimedAsync(
        NodeBinding entry,
        string kind,
        OperationContext context,
        InputBudget input,
        Func<NodeBinding, EngineException> refuseFill,
        CancellationToken cancellationToken
    )
    {
        var deterministic = context.Origin == OperationOrigin.Test;
        var filling = kind is "fill" or "clear";
        var reads = filling || kind == "swipe";
        var target = kind == "dragTo" ? Current(entry) : entry;
        if (deterministic && kind == "focus" && FieldFocus(target) == FieldFocusState.Pending)
        {
            await WaitOutTransitionAsync(input, cancellationToken).ConfigureAwait(false);

            // Only the locator knows the scope. An identical field can move into the old position.
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"recheck focus on node {target.Id} after the transition",
                retryable: true
            );
        }

        if (deterministic)
        {
            target = await SettledAsync(target, input, cancellationToken, filling, reads).ConfigureAwait(false);
        }
        else if (reads)
        {
            target = await RelocatedAsync(target, input, cancellationToken, filling).ConfigureAwait(false);
        }

        if (filling && !target.TakesText)
        {
            throw refuseFill(target);
        }

        if (!deterministic)
        {
            return (target, DateTimeOffset.MinValue);
        }

        var now = _runtime.Clock.GetUtcNow();
        if (_launchRestUntil is { } rest && !filling && now + Steady < rest)
        {
            _launchRestUntil = now + Steady;
        }

        var afterGesture =
            _skippedStabilizationAt == DateTimeOffset.MinValue
                ? DateTimeOffset.MinValue
                : _skippedStabilizationAt + Steady;
        var launch = filling ? DateTimeOffset.MinValue : _launchRestUntil ?? DateTimeOffset.MinValue;
        var deadline = afterGesture > launch ? afterGesture : launch;
        if (deadline > now)
        {
            target = await SteadiedAsync(target, input, cancellationToken, filling, deadline).ConfigureAwait(false);
            target = await SettledAsync(target, input, cancellationToken, filling, read: false).ConfigureAwait(false);
            if (filling && !target.TakesText)
            {
                throw refuseFill(target);
            }
        }

        _skippedStabilizationAt = DateTimeOffset.MinValue;
        return (target, deadline);
    }

    /// <summary>Tapping a focused field a second time can select the last word before typing. Upstream's <c>focusField</c>.</summary>
    internal async Task FocusFieldAsync(
        IDeviceClient client,
        NodeBinding field,
        OperationContext context,
        JsonObject settle,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        // A touch surface focuses by tapping, and a tap on anything but an editable field activates it.
        if (field.Node.Role != "textbox")
        {
            throw DeviceSupport.Unsupported(
                $"agent-device can only focus editable fields; node {field.Id} is {field.Node.Role ?? "unknown"}"
            );
        }

        if (context.Origin == OperationOrigin.Test && FieldFocus(field) == FieldFocusState.Confirmed)
        {
            return;
        }

        await DeviceActions
            .PressAsync(this, client, field, context, settle, [], input, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Whether the latest complete capture settles a field's focus. Only the latest complete capture can establish focus,
    /// including with a hardware keyboard. Upstream's <c>fieldFocus</c>.
    /// </summary>
    internal FieldFocusState FieldFocus(NodeBinding field)
    {
        var states = field.Node.States;
        if (
            _unchangedCapture is not { } capture
            || capture.Raw.FocusRead is null
            || IsTruncated(capture.Raw)
            || field.Ref.Length == 0
            || field.Node.Role != "textbox"
            || states?.Disabled == true
            || states?.Hidden == true
            || states?.Secure == true
            || states?.Readonly == true
        )
        {
            return FieldFocusState.Unknown;
        }

        // Each capture mints new ids, even when the driver reuses a ref.
        var index = capture.Projected.Index;
        if (!index.Any(entry => entry.Id == field.Id))
        {
            return FieldFocusState.Unknown;
        }

        // Switching fields needs the usual tap. Only wait for focus that might belong to this field.
        if (index.Any(entry => entry.Id != field.Id && entry.Node.States?.Focused == true))
        {
            return FieldFocusState.Unknown;
        }

        // A placeholder tap can open the keyboard before the tree reports focus or moves the field.
        if (capture.Raw.FocusRead == FocusRead.Transition)
        {
            return FieldFocusState.Pending;
        }

        return states?.Focused == true ? FieldFocusState.Confirmed : FieldFocusState.Unknown;
    }

    /// <summary>
    /// The stabilization wait a gesture carries: none for a test's own step (<c>postGestureStabilization: false</c>),
    /// agent-device's default for the agent. A test's <c>expect</c> polls the screen itself, and agent-device otherwise
    /// waits up to 3.5 s for a swipe that left the tree unchanged. Upstream's <c>gestureStabilization</c>.
    /// </summary>
    internal static JsonObject GestureStabilization(OperationContext context) =>
        context.Origin == OperationOrigin.Test
            ? DeviceArgs.Of(("postGestureStabilization", JsonValue.Create(false)))
            : new JsonObject();

    /// <summary>Records that a test's gesture skipped the stabilization wait, so the next action on a control checks it stopped moving. Upstream's <c>noteGesture</c>.</summary>
    internal void NoteGesture(OperationContext context)
    {
        if (context.Origin == OperationOrigin.Test)
        {
            _skippedStabilizationAt = _runtime.Clock.GetUtcNow();
        }
    }

    /// <summary>
    /// Waits out the remainder of the transition budget without outlasting the input's own budget. When the input's budget
    /// cannot cover the rest of the transition, it throws <c>OPERATION_TIMEOUT</c> rather than sending an input the
    /// transition has not finished for. Upstream's <c>waitOutTransition</c>.
    /// </summary>
    internal Task WaitOutTransitionAsync(InputBudget? input, CancellationToken cancellationToken) =>
        WaitOutTransitionAsync(input, TimeSpan.FromMilliseconds(Options.TransitionMilliseconds), cancellationToken);

    /// <summary>
    /// <see cref="WaitOutTransitionAsync(InputBudget?, CancellationToken)"/> for an <paramref name="interval"/> since the last action, which
    /// is the transition budget unless the caller shortens it (upstream's <c>waitOutTransition(operation, budget, interval)</c>).
    /// </summary>
    internal async Task WaitOutTransitionAsync(
        InputBudget? input,
        TimeSpan interval,
        CancellationToken cancellationToken
    )
    {
        // The wait resolves on cancellation, and the clock can move before a cancelled wait is noticed. Nothing waits and
        // nothing goes out once the caller has already been told the operation was cancelled.
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled("transition wait cancelled");
        }

        var since = _runtime.Clock.GetUtcNow() - _lastActionAt;
        var remaining = interval - since;
        if (remaining <= TimeSpan.Zero)
        {
            return;
        }

        // The screen can change during the wait, so a capture from before it isn't reused.
        _unchangedCapture = null;

        var available = input?.Remaining ?? remaining;
        if (available > TimeSpan.Zero)
        {
            try
            {
                await TimedAsync(
                        "wait.transition",
                        () =>
                            // A whole wait is rounded up to the millisecond a timer counts in, so it never ends short of the interval.
                            _runtime.Delay(
                                available < remaining
                                    ? available
                                    : TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),
                                cancellationToken
                            )
                    )
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw DeviceSupport.Cancelled("transition wait cancelled");
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled("transition wait cancelled");
        }

        // A wait the budget capped leaves the transition unfinished, so the input it was for is not sent.
        if (available < remaining)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                "transition could not finish within the action budget",
                retryable: false
            );
        }
    }

    /// <summary>
    /// The same control in a fresh snapshot. A snapshot that no longer lists it is a retryable <c>NODE_STALE</c>, so the locator resolves again.
    /// An input mutation (<paramref name="forInput"/>) also refuses an incomplete capture and changed security facts, so the field is observed and authorized again.
    /// <paramref name="pick"/> finds the node in the capture's index: the binding itself by default, or a covered retry's locator.
    /// </summary>
    internal Task<NodeBinding> RelocatedAsync(
        NodeBinding entry,
        InputBudget input,
        CancellationToken cancellationToken,
        bool forInput = false,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick = null
    ) => TimedAsync("relocate", () => RefreshBindingAsync(entry, input, cancellationToken, forInput, pick));

    /// <summary>Resolves the binding against a fresh device snapshot, including the checks before mutation. Upstream's <c>refreshBinding</c>.</summary>
    private async Task<NodeBinding> RefreshBindingAsync(
        NodeBinding entry,
        InputBudget input,
        CancellationToken cancellationToken,
        bool forInput,
        Func<IReadOnlyList<ProjectedNode>, ProjectedNode?>? pick
    )
    {
        var raw = await SnapshotOrEmptyAsync(false, input, cancellationToken).ConfigureAwait(false);
        var projected = Project(raw);
        if (entry.Read.KeyboardSettling && !projected.Read.KeyboardSettling)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"keyboard settled after locating node {entry.Id}; re-resolve",
                retryable: true
            );
        }

        var found = pick is null ? Refind(entry, projected.Index) : pick(projected.Index);
        if (forInput && (raw.Truncated || raw.Sparse || found is null || SecurityFactsChanged(entry.Node, found.Node)))
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"input node {entry.Id} changed before mutation; observe and authorize it again",
                retryable: true
            );
        }

        return found is not null
            ? Bind(found, projected)
            : throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"node {entry.Id} changed during transition; re-resolve",
                retryable: true
            );
    }

    private static bool SecurityFactsChanged(SemanticNode was, SemanticNode now) =>
        was.InputPurpose != now.InputPurpose
        || was.States?.Disabled != now.States?.Disabled
        || was.States?.Secure != now.States?.Secure
        || was.States?.Hidden != now.States?.Hidden;

    /// <summary>
    /// Runs one action's device command, abandoned when the caller's token fires. A ref agent-device refuses as stale
    /// becomes a retryable <c>NODE_STALE</c>.
    /// </summary>
    internal async Task ActAsync(
        string label,
        Func<IDeviceClient, CancellationToken, Task> run,
        CancellationToken cancellationToken
    )
    {
        var client = Client;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Track(run(client, cancellationToken)).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw DeviceErrors.StaleOr(cause, label, _where);
        }
    }

    // --- scrollTo ---

    /// <summary>
    /// <see cref="LocatorAction.ScrollTo"/> on a device: drags toward <paramref name="edge"/> inside a region (the node's box, else the screen,
    /// clipped to the screen and cut off above the soft keyboard) until a drag leaves what the region shows unchanged
    /// (<see cref="ScrollTo.DragToEdgeAsync"/>). The region is measured once, before the first drag: a list's own label can change as it scrolls,
    /// and the node is never looked up again once input went out. Each drag keeps agent-device's post-gesture stabilization, which holds the
    /// next read until the content rests, so a list still coasting is never read as at its edge. Upstream's <c>scrollToEdge</c>.
    /// </summary>
    internal async Task ScrollToEdgeAsync(
        IDeviceClient client,
        NodeBinding? entry,
        ScrollEdge edge,
        InputBudget input,
        CancellationToken cancellationToken,
        bool recheck = false
    )
    {
        async Task<(RawSnapshot Raw, ProjectedSnapshot Projected)> CaptureAsync()
        {
            var raw = await SnapshotOrEmptyAsync(false, input, cancellationToken).ConfigureAwait(false);
            return (raw, Project(raw));
        }

        var first = await CaptureAsync().ConfigureAwait(false);
        var viewport = _knownViewport ?? first.Projected.Screen;
        Rect? rect;
        if (entry is null)
        {
            rect = viewport is { } screen ? new Rect(0, 0, screen.Width, screen.Height) : null;
        }
        else
        {
            var found = Refind(entry, first.Projected.Index)
                ?? throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    $"node {entry.Id} is gone from the screen; re-resolve",
                    retryable: true
                );
            var read = first.Projected.Read;
            var unchanged =
                read.Complete
                && read.Layout == entry.Read.Layout
                && read.KeyboardVisible == entry.Read.KeyboardVisible
                && SameRect(found.Node.Rect, entry.Node.Rect);
            if (recheck && !unchanged)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the screen changed after the transition check; re-resolve",
                    retryable: true
                );
            }

            if (first.Projected.OriginUnknown)
            {
                throw DeviceSupport.NotActionable(
                    $"perform scrollTo failed: the {DeviceErrors.OriginUnknownBounds} Nothing was sent. Scroll the screen with screen.scrollTo(edge)."
                );
            }

            rect = found.Node.Rect is { } box ? new Rect(box.X, box.Y, box.Width, box.Height) : null;
        }

        var region = ScrollRegion(
            rect,
            viewport,
            first.Projected.Read,
            entry is null ? "the screen" : $"node {entry.Id}"
        );
        // A capture that leaves nodes out never reads as unchanged, so it never ends the scroll.
        string? Signature((RawSnapshot Raw, ProjectedSnapshot Projected) capture) =>
            IsTruncated(capture.Raw) ? null : ScrollTo.RegionSignature(capture.Projected.Index, region);
        var drag = DeviceSupport.DragWithin(region, ScrollTo.EdgeDirection(edge), 0.5);
        var (from, to) = (new Point(drag.X, drag.Y), new Point(drag.X + drag.Dx, drag.Y + drag.Dy));
        await ScrollTo
            .DragToEdgeAsync(
                new EdgeDevice(
                    async count =>
                    {
                        // A cancel that lands as a read finishes sends no further drag.
                        if (cancellationToken.IsCancellationRequested)
                        {
                            throw DeviceSupport.Cancelled("scrollTo cancelled");
                        }

                        await SendInputAsync(
                                input,
                                () =>
                                    client.CallAsync(
                                        DeviceMethods.InteractionsSwipe,
                                        DeviceArgs.Of(
                                            ("from", PointNode(from)),
                                            ("to", PointNode(to)),
                                            ("count", JsonValue.Create(count)),
                                            ("pauseMs", JsonValue.Create(0))
                                        ),
                                        cancellationToken
                                    ),
                                cancellationToken,
                                swipe: true
                            )
                            .ConfigureAwait(false);
                    },
                    async () => Signature(await CaptureAsync().ConfigureAwait(false)),
                    input
                ),
                Signature(first),
                _runtime.Clock
            )
            .ConfigureAwait(false);
    }

    private sealed class EdgeDevice(Func<int, Task> drag, Func<Task<string?>> read, InputBudget input) : IEdgeDevice
    {
        public Task DragAsync(int count) => drag(count);

        public Task<string?> ReadAsync() => read();

        public TimeSpan Remaining => input.Remaining;
    }

    /// <summary>
    /// Returns the cached capture if it is within <see cref="CaptureReuse"/>, otherwise takes a fresh full snapshot. Interactive-only snapshots
    /// can omit scroll containers, so this always captures the full tree in that mode. Upstream's <c>fullCapture</c>.
    /// </summary>
    internal async Task<(RawSnapshot Raw, ProjectedSnapshot Projected)> FullCaptureAsync(
        InputBudget? input,
        CancellationToken cancellationToken
    )
    {
        var latest = Options.Snapshot == SnapshotMode.Interactive ? null : _unchangedCapture;
        if (latest is { } cached && _runtime.Clock.GetUtcNow() - cached.At <= CaptureReuse)
        {
            return (cached.Raw, cached.Projected);
        }

        var raw = await SnapshotOrEmptyAsync(false, input, cancellationToken).ConfigureAwait(false);
        return (raw, Project(raw));
    }

    /// <summary>
    /// <see cref="LocatorAction.ScrollIntoView"/> on a device: drags a node clipped at the top or bottom edge of its nearest scroll container
    /// toward the middle of the part of the container on screen and above the soft keyboard. A node already inside its container stays put,
    /// and one with no scroll container on screen or under an unknown-origin capture is left alone. Returns whether it sent any drag, so the
    /// caller records an action only when it moved. Upstream's <c>scrollIntoView</c> case of <c>perform</c>.
    /// </summary>
    internal async Task<bool> ScrollIntoViewAsync(
        IDeviceClient client,
        NodeBinding target,
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        // A device only lists on-screen nodes, so the target is already at least partly visible. Drag it toward the middle when clipped at a
        // container edge, and leave it alone if it has no scroll container on screen or sits under a keyboard with unknown bounds.
        if (target.OriginUnknown)
        {
            return false;
        }

        var (raw, projected) = await FullCaptureAsync(input, cancellationToken).ConfigureAwait(false);
        var found = Refind(target, projected.Index)
            ?? throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"node {target.Id} is gone from the screen; re-resolve",
                retryable: true
            );
        var container = SnapshotProjection.ScrollBoxOf(found.Parent);
        var rect = found.Node.Rect;
        if (
            Options.Platform == MobilePlatform.Ios
            && container is null
            && found.KeyboardCovered
            && found.Node.States?.Hidden == true
        )
        {
            throw DeviceSupport.NotActionable(KeyboardCover);
        }

        if (container is not { } box || rect is not { } node || projected.OriginUnknown)
        {
            return false;
        }

        // Keep drags on screen and above the soft keyboard, matching scrollRegion. Any edge clipped by the screen or keyboard has hidden
        // content past it.
        var viewport = _knownViewport ?? projected.Viewport;
        var region = AboveKeyboard(viewport is { } known ? ScrollTo.ClipTo(box.Rect, known) : box.Rect, raw, viewport);
        if (region is not { Width: >= 1, Height: >= 1 } visibleRegion)
        {
            return false;
        }

        var visible = visibleRegion.WithHidden(
            box.HiddenAbove || visibleRegion.Y > box.Y + 1,
            box.HiddenBelow || visibleRegion.Y + visibleRegion.Height < box.Y + box.Height - 1
        );
        var unit = Options.Platform == MobilePlatform.Ios ? BoxUnit.Points : BoxUnit.Dp;
        var drags = DeviceSupport.CentringDrags(new Rect(node.X, node.Y, node.Width, node.Height), visible, unit);
        if (drags.Count == 0)
        {
            return false;
        }

        // Settle even in deterministic tests because a follow-up positioned tap reads the node's box once and taps a bare coordinate,
        // skipping the moving-list check that node actions perform.
        await PanAsync(client, drags, ScrollStep.Duration, SettleArgs(), input, cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Dispatches <paramref name="drags"/> sequentially for <paramref name="duration"/> each, applying <paramref name="settle"/> only on the
    /// last drag. Throws <c>OPERATION_TIMEOUT</c> up front when the remaining budget can't fit all drags, or
    /// <c>ACTION_MAY_HAVE_COMMITTED</c> if a later drag runs out of time. Both carry an <c>OPERATION_TIMEOUT</c> cause so
    /// <c>scrollUntilVisible</c> treats them as a timeout. Stops before the next drag if <paramref name="signal"/> aborts. Upstream's
    /// <c>pan</c>.
    /// </summary>
    internal async Task PanAsync(
        IDeviceClient client,
        IReadOnlyList<Drag> drags,
        TimeSpan duration,
        JsonObject settle,
        InputBudget input,
        CancellationToken signal
    )
    {
        var needed = duration * drags.Count;
        var remaining = input.Remaining;
        if (needed >= remaining)
        {
            var shortSpan = new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"the swipe's drags take {(long)needed.TotalMilliseconds} ms, but only {Math.Max(0, Math.Floor(remaining.TotalMilliseconds))} ms of its timeout remain",
                retryable: false
            );
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{shortSpan.Message}. Nothing was sent.",
                retryable: false,
                shortSpan
            );
        }

        for (var index = 0; index < drags.Count; index++)
        {
            if (signal.IsCancellationRequested)
            {
                throw new EngineException(EngineErrorCodes.Cancelled, "swipe cancelled", retryable: false);
            }

            var drag = drags[index];
            var last = index == drags.Count - 1;
            var args = DeviceArgs.Of(
                ("x", JsonValue.Create(drag.X)),
                ("y", JsonValue.Create(drag.Y)),
                ("dx", JsonValue.Create(drag.Dx)),
                ("dy", JsonValue.Create(drag.Dy)),
                ("durationMs", JsonValue.Create(duration.TotalMilliseconds))
            );
            if (last)
            {
                foreach (var (key, value) in settle)
                {
                    args[key] = value?.DeepClone();
                }
            }

            await input
                .SwipeAsync(
                    token => client.CallAsync(DeviceMethods.InteractionsPan, args, token),
                    CancellationToken.None,
                    duration
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Returns the drag region for <c>scrollTo</c> and <c>swipe</c>: <paramref name="bounds"/> clipped to the screen and cut off above
    /// the soft keyboard of <paramref name="read"/>. Refuses, with nothing sent, a region with no area, and a keyboard that is up with
    /// bounds the capture does not give. Upstream's <c>scrollRegion</c>.
    /// </summary>
    internal static Rect ScrollRegion(Rect? bounds, ViewportSize? viewport, ScreenRead read, string target)
    {
        var rect = bounds is { } measured && viewport is { } size ? ScrollTo.ClipTo(measured, size) : bounds;
        if (rect is not { Width: >= 1, Height: >= 1 } area)
        {
            throw DeviceSupport.NotActionable($"{target} has no bounds on screen to scroll within");
        }

        if (read.KeyboardTop is null && read.KeyboardVisible == true)
        {
            throw DeviceSupport.NotActionable(
                "the soft keyboard is up and its bounds are unknown, so a drag could land on it; dismiss it first"
            );
        }

        var region = ScrollTo.Above(area, read.KeyboardTop);
        return region.Height < 1
            ? throw DeviceSupport.NotActionable($"the soft keyboard covers {target}; dismiss it first")
            : region;
    }

    /// <summary>
    /// Clips <paramref name="rect"/> to the area above the soft keyboard so drags never start on a key. Returns null when the keyboard is up
    /// without known bounds. Upstream's <c>aboveKeyboard</c>.
    /// </summary>
    private static Rect? AboveKeyboard(Rect rect, RawSnapshot raw, ViewportSize? viewport)
    {
        var keyboard = viewport is { } known ? KeyboardTop(raw, known) : null;
        if (keyboard is null && KeyboardShowing(raw))
        {
            return null;
        }

        return ScrollTo.Above(rect, keyboard);
    }

    // --- the keyboard ---

    /// <summary>
    /// Whether a capture shows the soft keyboard, by <see cref="Keyboard.KeyboardShownIn"/>: a capture that cannot answer
    /// counts as no keyboard here, since a drag on a guess costs more than a keyboard a later tap refuses against by name.
    /// </summary>
    private static bool KeyboardShowing(RawSnapshot raw) =>
        Keyboard.KeyboardShownIn(raw, IsTruncated(raw)).Shown == true;

    /// <summary>
    /// The top edge of the soft keyboard: the higher of the band the capture's producer measured and the highest keyboard
    /// element drawn on screen (a key, the keyboard, or the suggestion strip above it, which a frame derived from the keys
    /// leaves out). Null when the capture says the keyboard is up but bounds it nowhere, as a visibility probe alone does: the
    /// keyboard could reach anywhere, so no point is known to be above it.
    /// </summary>
    private static double? KeyboardTop(RawSnapshot raw, ViewportSize viewport)
    {
        var elements = SnapshotProjection.KeyboardElementsTop(raw.Nodes, raw.Viewport ?? viewport);
        double? frame = raw.KeyboardKind is "visible" or "derived" && raw.KeyboardFrame is { } band ? band.Y : null;
        var tops = new[] { frame, elements }.OfType<double>().ToList();
        return tops.Count == 0 ? null : Math.Min(viewport.Height, tops.Min());
    }

    /// <summary>Whether the capture is a partial screen (cut, or a sparse tree the app is still publishing). Upstream's <c>isTruncated</c>.</summary>
    private static bool IsTruncated(RawSnapshot raw) => raw.Truncated || raw.Sparse;

    /// <summary>
    /// Whether the soft keyboard is on screen, from a capture taken again while the tree is sparse or the keyboard is still
    /// moving (see <see cref="KeyboardReadingAsync"/>): see <see cref="Keyboard.KeyboardShownIn"/>. A capture that cannot
    /// answer fails, with the reason, instead of guessing. Changes nothing on the device. Upstream's <c>keyboardShown</c>.
    /// </summary>
    public Task<bool> KeyboardShownAsync(CancellationToken cancellationToken) =>
        KeyboardShownAsync(cancellationToken, InputBudget("screen.keyboard.isShown", cancellationToken));

    internal async Task<bool> KeyboardShownAsync(CancellationToken cancellationToken, InputBudget input)
    {
        RequireApp();
        var (_, answer) = await KeyboardReadingAsync(input, cancellationToken).ConfigureAwait(false);
        return answer.Shown
            ?? throw new EngineException(answer.Unknown!.Code, answer.Unknown.Message, retryable: false);
    }

    /// <summary>
    /// A capture and what <see cref="Keyboard.KeyboardShownIn"/> reads in it, captured again while the keyboard reads as
    /// moving, as long as the budget allows. The last reading is answered, settled or not.
    /// </summary>
    private async Task<(RawSnapshot Raw, KeyboardAnswer Answer)> KeyboardReadingAsync(
        InputBudget input,
        CancellationToken cancellationToken,
        CaptureMode mode = CaptureMode.Settle
    )
    {
        (RawSnapshot Raw, KeyboardAnswer Answer)? reading = null;
        var captured = TimeSpan.Zero;
        foreach (var backoff in KeyboardSettleBackoffMilliseconds)
        {
            var wait = TimeSpan.FromMilliseconds(backoff);
            if (reading is not null)
            {
                // Another look must fit its wait and a capture as long as the last one, or it would time the call out.
                if (input.Remaining <= wait + captured)
                {
                    return reading.Value;
                }

                await _runtime.Delay(wait, cancellationToken).ConfigureAwait(false);
            }

            var startedAt = _runtime.Clock.GetTimestamp();
            var raw = await SnapshotAsync(false, input, cancellationToken, mode).ConfigureAwait(false);
            Project(raw, keyboardCheck: true);
            // Drop the cached capture: a keyboard check is not a read a screen swipe places itself on.
            _unchangedCapture = null;
            captured = _runtime.Clock.GetElapsedTime(startedAt);
            reading = (raw, Keyboard.KeyboardShownIn(raw, IsTruncated(raw)));
            if (mode == CaptureMode.Point || reading.Value.Answer.Unknown is not { Settling: true })
            {
                return reading.Value;
            }
        }

        return reading!.Value;
    }

    /// <summary>
    /// Hides the soft keyboard, so a control it covered can be reached. agent-device presses the keyboard's own
    /// dismiss key and refuses when the keyboard has none (an iPhone), because a touch outside the keyboard is a guess
    /// about the screen it never makes on a caller's behalf. The engine makes that guess, the way a user does and
    /// Maestro's <c>hideKeyboard</c> does, in <see cref="DismissKeyboardByGestureAsync"/>.
    /// </summary>
    public Task DismissKeyboardAsync(CancellationToken cancellationToken) =>
        DismissKeyboardAsync(cancellationToken, InputBudget("keyboard dismiss", cancellationToken));

    /// <summary>
    /// <see cref="DismissKeyboardAsync(CancellationToken)"/> under an input's budget: the
    /// <c>keyboard dismiss</c> budget gets one of its own. Upstream's <c>dismissKeyboard(signal, input?)</c>.
    /// </summary>
    internal async Task DismissKeyboardAsync(CancellationToken cancellationToken, InputBudget input)
    {
        RequireApp();
        var before = _latestScreen;

        // Each step that may send something keeps the input unsent when its failure proves nothing reached the device.
        Task Dispatch(Func<IDeviceClient, CancellationToken, Task> run) =>
            input.AttemptAsync(
                () =>
                    CommandAsync(
                        "keyboard.dismiss",
                        async (client, token) =>
                        {
                            await run(client, token).ConfigureAwait(false);
                            return true;
                        },
                        cancellationToken,
                        input.TimeoutSignal,
                        () => input.Sent
                    ),
                error => DeviceErrors.DismissalRefused(error, cancellationToken)
            );

        try
        {
            try
            {
                await Dispatch(
                        (client, token) =>
                            SendInputAsync(
                                input,
                                () =>
                                    client.CallAsync(
                                        DeviceMethods.CommandKeyboard,
                                        DeviceArgs.Of(("action", JsonValue.Create("dismiss"))),
                                        token
                                    ),
                                token
                            )
                    )
                    .ConfigureAwait(false);
            }
            catch (EngineException cause) when (cause.Code == EngineErrorCodes.UnsupportedCapability)
            {
                if (input.Sent && Options.Platform != MobilePlatform.Android)
                {
                    throw;
                }

                await DismissKeyboardByGestureAsync(input, Dispatch, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception caught)
        {
            if (input.Sent)
            {
                MarkAction(before);
            }

            // A capture between two gestures reports a cancel as .NET's own exception; upstream's reads report the engine's.
            var error =
                caught is OperationCanceledException && cancellationToken.IsCancellationRequested
                    ? Timing.CallAborted(cancellationToken, input.TimeoutSignal, "keyboard dismiss")
                    : caught;

            if (
                !input.Sent
                || error is not EngineException failure
                || failure.Code == EngineErrorCodes.ActionMayHaveCommitted
            )
            {
                // Nothing went out: the failure, a cancel included, is the caller's as it was thrown.
                ExceptionDispatchInfo.Throw(caught);
                throw;
            }

            // Something reached the device, so the screen may have moved: the failure keeps its code and says so in its cause.
            var committed = new EngineException(
                EngineErrorCodes.ActionMayHaveCommitted,
                "Check the screen before repeating the dismissal gesture.",
                retryable: false,
                failure
            );
            throw new EngineException(failure.Code, failure.Message, retryable: false, committed);
        }

        MarkAction(before);
    }

    /// <summary>A keyboard reading for a dismissal, which on iOS refuses to drag on a screen it cannot read or place. Upstream's <c>dismissalCapture</c>.</summary>
    private async Task<(RawSnapshot Raw, KeyboardAnswer Answer)> DismissalCaptureAsync(
        InputBudget input,
        CancellationToken cancellationToken
    )
    {
        var reading = await KeyboardReadingAsync(input, cancellationToken).ConfigureAwait(false);
        if (Options.Platform == MobilePlatform.Ios)
        {
            if (reading.Answer.Unknown is { Code: EngineErrorCodes.EngineFailure } unknown)
            {
                throw new EngineException(unknown.Code, unknown.Message, retryable: false);
            }

            if (reading.Answer.Shown == true && reading.Raw.Warnings?.Contains(DeviceErrors.OriginWarning) == true)
            {
                throw DeviceSupport.Unsupported(
                    $"Cannot drag to dismiss the keyboard. The {DeviceErrors.OriginUnknownBounds}"
                );
            }
        }

        return reading;
    }

    /// <summary>
    /// React Native scroll views dismiss on a touch outside the keyboard by default, so try a short horizontal drag first to keep the
    /// content still. SwiftUI's interactive dismissal needs a downward scroll past the top of the keyboard. Only that gesture can start
    /// on a list row. Recheck the keyboard and the available space after each gesture. A drag that starts on a control presses it, so
    /// each gesture starts where the latest capture shows none, see <see cref="Keyboard.KeyboardDragStart"/>, and a screen with no such
    /// point is refused rather than touched. The simulator's "Speed up your typing" tip goes through its Continue button first. Each look
    /// is the observation's own capture, sparse-tree retries included: a one-node tree has no keys and would pass for a dismissed keyboard.
    /// Upstream's <c>dismissKeyboardByGesture</c>.
    /// </summary>
    private async Task DismissKeyboardByGestureAsync(
        InputBudget input,
        Func<Func<IDeviceClient, CancellationToken, Task>, Task> dispatch,
        CancellationToken cancellationToken
    )
    {
        var reading = await DismissalCaptureAsync(input, cancellationToken).ConfigureAwait(false);
        if (
            reading.Answer.Shown != false
            && await DismissKeyboardTipAsync(reading, input, dispatch).ConfigureAwait(false)
        )
        {
            reading = await DismissalCaptureAsync(input, cancellationToken).ConfigureAwait(false);
        }

        foreach (var gesture in new[] { "horizontal", "vertical", "interactive" })
        {
            if (reading.Answer.Shown != true)
            {
                return;
            }

            var panned = await DragKeyboardAsync(reading.Raw, gesture, input, dispatch, cancellationToken)
                .ConfigureAwait(false);
            if (panned is not { } pan)
            {
                break;
            }

            if (pan)
            {
                if (await KeyboardShownAsync(cancellationToken, input).ConfigureAwait(false))
                {
                    break;
                }

                return;
            }

            reading = await DismissalCaptureAsync(input, cancellationToken).ConfigureAwait(false);
        }

        throw DeviceSupport.Unsupported(
            $"keyboard dismissal failed: the keyboard stayed up after dragging. {KeyboardAlternatives}"
        );
    }

    /// <summary>
    /// Sends one dismissing gesture: <c>false</c> after a swipe, <c>true</c> after a pan (upstream's <c>'swipe' | 'pan'</c>), and
    /// null when this gesture has no place to start on this screen. Upstream's <c>dragKeyboard</c>.
    /// </summary>
    private async Task<bool?> DragKeyboardAsync(
        RawSnapshot raw,
        string gesture,
        InputBudget input,
        Func<Func<IDeviceClient, CancellationToken, Task>, Task> dispatch,
        CancellationToken cancellationToken
    )
    {
        var projected = SnapshotProjection.ProjectSnapshot(raw.Nodes, () => "keyboard", raw.Viewport);
        var viewport = await ViewportForAsync(
                LearnScreen(projected.Viewport, raw.Viewport is not null).Screen,
                input,
                cancellationToken
            )
            .ConfigureAwait(false);
        var top = KeyboardTop(raw, viewport)
            ?? throw DeviceSupport.Unsupported(
                $"keyboard dismissal failed: the top of the keyboard is unknown, so a drag could start on a key. {KeyboardAlternatives}"
            );
        var from = Keyboard.KeyboardDragStart(projected, viewport, top, Options.Platform)
            ?? throw DeviceSupport.Unsupported(
                $"keyboard dismissal failed: every point above the keyboard (in a scroll view, when the screen has one) is on a control, so a drag would press one. {KeyboardAlternatives}"
            );
        var point = from.Point;
        if (gesture == "interactive" || from.OnRow)
        {
            if (Options.Platform != MobilePlatform.Ios || !from.InScrollView)
            {
                return null;
            }

            // agent-device clips swipes at the keyboard. A timed pan can follow it halfway down.
            var dy = ((top + viewport.Height) / 2) - point.Y;
            await dispatch(
                    (client, token) =>
                        SendInputAsync(
                            input,
                            () =>
                                client.CallAsync(
                                    DeviceMethods.InteractionsPan,
                                    DeviceArgs.Of(
                                        ("x", JsonValue.Create(point.X)),
                                        ("y", JsonValue.Create(point.Y)),
                                        ("dx", JsonValue.Create(0)),
                                        ("dy", JsonValue.Create(dy)),
                                        ("durationMs", JsonValue.Create(KeyboardPan.TotalMilliseconds))
                                    ),
                                    token
                                ),
                            token,
                            KeyboardPan,
                            swipe: true
                        )
                )
                .ConfigureAwait(false);
            return true;
        }

        var to =
            gesture == "horizontal"
                ? new Point(point.X - (viewport.Width * KeyboardDragRatio), point.Y)
                : new Point(point.X, point.Y - (viewport.Height * KeyboardDragRatio));
        await dispatch(
                (client, token) =>
                    SendInputAsync(
                        input,
                        () =>
                            client.CallAsync(
                                DeviceMethods.InteractionsSwipe,
                                DeviceArgs.Of(("from", PointNode(point)), ("to", PointNode(to))),
                                token
                            ),
                        token,
                        swipe: true
                    )
            )
            .ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// The iOS simulator shows a "Speed up your typing" tip over the keyboard the first time it appears. Its Continue
    /// button is the only way past it, and Maestro's <c>hideKeyboard</c> presses it too. Answers whether it pressed.
    /// Upstream's <c>dismissKeyboardTip</c>.
    /// </summary>
    private async Task<bool> DismissKeyboardTipAsync(
        (RawSnapshot Raw, KeyboardAnswer Answer) reading,
        InputBudget input,
        Func<Func<IDeviceClient, CancellationToken, Task>, Task> dispatch
    )
    {
        if (Options.Platform != MobilePlatform.Ios)
        {
            return false;
        }

        var (raw, answer) = reading;

        // Without a reading that the keyboard is up, only the whole sentence of the tip says it is the tip.
        var prompt =
            answer.Shown == true
                ? "Speed up your typing"
                : "Speed up your typing by sliding your finger across the letters to compose a word";
        var tip = raw.Nodes.FirstOrDefault(node =>
            (node.Label ?? node.Value ?? "").StartsWith(prompt, StringComparison.Ordinal)
        );
        if (tip?.Rect is not { } tipRect)
        {
            return false;
        }

        var buttons = raw
            .Nodes.Where(node => node.Label == "Continue" && node.Rect is { } rect && rect.Y > tipRect.Y)
            .ToList();
        if (buttons.Count > 1)
        {
            throw DeviceSupport.Unsupported(
                "Cannot identify the typing tip button. More than one Continue control appears below the tip."
            );
        }

        if (buttons.Count == 0 || buttons[0].Rect is not { } buttonRect)
        {
            return false;
        }

        if (raw.Warnings?.Contains(DeviceErrors.OriginWarning) == true)
        {
            throw DeviceSupport.Unsupported(
                $"Cannot press Continue on the typing tip. The {DeviceErrors.OriginUnknownBounds}"
            );
        }

        var centre = new Point(buttonRect.X + (buttonRect.Width / 2), buttonRect.Y + (buttonRect.Height / 2));
        await dispatch(
                (client, _) =>
                    input.PressAsync(
                        client,
                        DeviceArgs.Of(("x", JsonValue.Create(centre.X)), ("y", JsonValue.Create(centre.Y)))
                    )
            )
            .ConfigureAwait(false);
        return true;
    }

    // --- taps and the keyboard ---

    /// <summary>Why this capture does not let a tap go out; null when it does. Upstream's <c>tapCaptureBlock</c>.</summary>
    private static CaptureBlock? TapCaptureBlock(RawSnapshot raw, KeyboardAnswer shown)
    {
        if (shown.Shown == false)
        {
            return null;
        }

        if (raw.Sparse)
        {
            return new CaptureBlock(
                "The iOS screen capture was incomplete. Wait for the screen to settle and check the tap point again."
            );
        }

        if (raw.Truncated && raw.KeyboardKind != "visible")
        {
            return new CaptureBlock(
                "iOS could not determine whether the soft keyboard covers this point. Call screen.keyboard.dismiss() or wait for a complete capture and check the point again.",
                AllowPress: shown.Shown != true
            );
        }

        return
            shown.Shown == true
            && raw.KeyboardKind is not ("visible" or "derived")
            && !SnapshotProjection.KeyboardOnScreen(raw.Nodes, raw.Viewport, bodyOnly: true)
            ? new CaptureBlock(
                "The soft keyboard is up but its bounds are unknown. Wait for a complete capture or call screen.keyboard.dismiss() before tapping."
            )
            : null;
    }

    /// <summary>The message <paramref name="block"/> refuses a tap with; a null <paramref name="method"/> is a tap at a point. Upstream's <c>captureRefusal</c>.</summary>
    private static string? CaptureRefusal(CaptureBlock? block, TapMethod? method) =>
        method == TapMethod.Press && block?.AllowPress == true ? null : block?.Message;

    /// <summary>The refusal of a tap on a covered node, which a test's own action waits out. Upstream's <c>KeyboardCoverError</c>.</summary>
    private static EngineException KeyboardCoverError()
    {
        var error = DeviceSupport.NotActionable(KeyboardCover);
        error.Data[KeyboardCoverMarker] = true;
        return error;
    }

    /// <summary>
    /// The ref a tap on an iOS node goes to, once the read it was bound from shows the keyboard clear of it. A read that could
    /// not tell is taken again, and the action re-resolves. Upstream's <c>tapTarget</c>.
    /// </summary>
    internal async Task<(string Key, JsonNode? Value)> TapTargetAsync(
        NodeBinding target,
        OperationContext operation,
        InputBudget input,
        TapMethod method,
        CancellationToken cancellationToken,
        bool control = false
    )
    {
        if (Options.Platform != MobilePlatform.Ios)
        {
            return ActionTarget(target, control);
        }

        if (
            operation.Origin == OperationOrigin.Agent
            && target.Read.Action != _actions
            && (target.Read.KeyboardVisible is not null || _latestScreen?.Read.KeyboardVisible == true)
        )
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"an action followed the keyboard check for node {target.Id}; re-resolve",
                retryable: true
            );
        }

        var blocked = control ? target.ControlTapBlock : target.TapBlock;
        var covered = blocked == TapBlock.Covered;
        if (target.Read.KeyboardSettling || (!covered && CaptureRefusal(blocked?.Capture, method) is not null))
        {
            await TapSnapshotAsync(input, method, null, cancellationToken).ConfigureAwait(false);
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                $"keyboard refreshed after locating node {target.Id}; re-resolve",
                retryable: true
            );
        }

        return covered ? throw KeyboardCoverError() : ActionTarget(target, control);
    }

    /// <summary>Reads the screen again before a tap at a point, and refuses a point the keyboard covers or may cover. Upstream's <c>tapSnapshot</c>.</summary>
    internal Task TapSnapshotAsync(InputBudget input, Point point, CancellationToken cancellationToken) =>
        TapSnapshotAsync(input, null, point, cancellationToken);

    /// <summary>Upstream's <c>tapSnapshot</c>, for a <paramref name="method"/> on a node or else a <paramref name="point"/>.</summary>
    private async Task TapSnapshotAsync(
        InputBudget input,
        TapMethod? method,
        Point? point,
        CancellationToken cancellationToken
    )
    {
        var mode = point is null ? CaptureMode.Settle : CaptureMode.Point;
        var (raw, shown) = await KeyboardReadingAsync(input, cancellationToken, mode).ConfigureAwait(false);
        if (shown.Unknown is { Settling: true })
        {
            throw DeviceSupport.NotActionable(
                "The soft keyboard is moving. Wait for it to settle or call screen.keyboard.dismiss(), then read the target again before tapping."
            );
        }

        var keyboard = point is null ? null : SnapshotProjection.KeyboardBand(raw.Nodes, raw.Keyboard, raw.Viewport);
        if (keyboard is not null && raw.Warnings?.Contains(DeviceErrors.OriginWarning) == true)
        {
            throw DeviceSupport.NotActionable(
                $"Cannot place the keyboard on screen. The {DeviceErrors.OriginUnknownBounds} Wait for a new capture and check the point again."
            );
        }

        if (CaptureRefusal(TapCaptureBlock(raw, shown), method) is { } blocked)
        {
            throw DeviceSupport.NotActionable(blocked);
        }

        if (point is not { } at || keyboard is null)
        {
            return;
        }

        if (
            (keyboard.Body is { } body && DeviceSupport.Contains(body, at))
            || keyboard.Accessories.Any(region => DeviceSupport.Contains(region, at))
        )
        {
            throw DeviceSupport.NotActionable(KeyboardCover);
        }
    }

    internal static JsonObject PointNode(Point point) => new() { ["x"] = point.X, ["y"] = point.Y };

    // --- screenshots ---

    /// <summary>
    /// One screenshot into a temp directory that is removed once <paramref name="read"/> has taken what it needs from
    /// the response or the file, even when the caller abandons the capture.
    /// </summary>
    private Task<T> CaptureScreenshotAsync<T>(
        Func<RawScreenshotResult, string, Task<T>> read,
        bool normalizeStatusBar,
        InputBudget budget,
        CancellationToken cancellationToken
    ) =>
        budget.ReadAsync(
            () =>
                CommandAsync(
                    "screenshot",
                    async (client, token) =>
                    {
                        var directory = Directory.CreateTempSubdirectory("e2e-agent-device-");
                        try
                        {
                            var file = Path.Combine(directory.FullName, "screenshot.png");
                            var shot = await client
                                .CallAsync(
                                    DeviceMethods.CaptureScreenshot,
                                    DeviceArgs.Of(
                                        ("path", JsonValue.Create(file)),
                                        ("normalizeStatusBar", normalizeStatusBar ? JsonValue.Create(true) : null)
                                    ),
                                    token
                                )
                                .ConfigureAwait(false);
                            if (InDp() && Text(shot?["coordinates"]?["unit"]) == "px")
                            {
                                throw DeviceErrors.DensityUnknown("screenshot");
                            }

                            return await read(
                                    new RawScreenshotResult
                                    {
                                        Path = Text(shot?["path"]),
                                        Width = Number(shot?["width"]),
                                        Height = Number(shot?["height"]),
                                        LogicalWidth = Number(shot?["logicalWidth"]),
                                        LogicalHeight = Number(shot?["logicalHeight"]),
                                        PixelDensity = Number(shot?["pixelDensity"]),
                                        Coordinates = Text(shot?["coordinates"]?["unit"]) is { } unit
                                            ? new CoordinateLabel(unit, Number(shot?["coordinates"]?["pixelDensity"]))
                                            : null,
                                    },
                                    file
                                )
                                .ConfigureAwait(false);
                        }
                        finally
                        {
                            try
                            {
                                directory.Delete(recursive: true);
                            }
                            catch (IOException cause)
                            {
                                // The capture is best effort and so is its cleanup.
                                System.Diagnostics.Debug.WriteLine(cause.Message);
                            }
                        }
                    },
                    cancellationToken
                ),
            cancellationToken
        );

    /// <summary>
    /// The viewport as a screenshot for comparison: the status bar in a fixed state, and every secure node on the screen
    /// painted over. Observes first so the regions describe the screen the pixels show. Throws when a secure field
    /// cannot be covered, because an image that may hold a credential must not leave the engine.
    /// </summary>
    internal Task<EngineScreenshot> MaskedScreenshotAsync(InputBudget budget, CancellationToken cancellationToken) =>
        MaskedScreenshotAsync(normalizeStatusBar: true, budget, cancellationToken);

    /// <summary>
    /// <see cref="MaskedScreenshotAsync(InputBudget, CancellationToken)"/> with the status bar left as the device shows it when
    /// <paramref name="normalizeStatusBar"/> is false, as an evidence screenshot is kept (upstream's <c>maskedScreenshot</c>).
    /// </summary>
    internal async Task<EngineScreenshot> MaskedScreenshotAsync(
        bool normalizeStatusBar,
        InputBudget budget,
        CancellationToken cancellationToken
    )
    {
        var projected = Project(await SnapshotOrEmptyAsync(false, budget, cancellationToken).ConfigureAwait(false));
        var secure = SecureBounds(projected)
            ?? throw new ConfigurationException(
                "POLICY_DENIED",
                "a secure field on screen has no bounds to mask, so the screenshot is withheld"
            );
        var (data, density) = await RawScreenshotAsync(normalizeStatusBar, budget, cancellationToken)
            .ConfigureAwait(false);
        if (secure.Count > 0 && DensityChanged(projected, density))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the display density changed between the screen capture and the screenshot, so the secure fields on it can't be placed to mask them; screenshot withheld",
                retryable: false
            );
        }

        var viewport = _knownViewport;
        var redacted = RedactSecure(data, secure, MaskScale(projected, viewport))
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the screenshot could not be read to mask the secure fields on screen; screenshot withheld",
                retryable: false
            );
        if (redacted.SizeMismatch)
        {
            var remedy = InDp()
                ? $". If the app window sits beside a side navigation bar, {DeviceErrors.PixelsOption} masks it"
                : "";
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"the screenshot's size doesn't match the screen, so the secure fields on it can't be placed to mask them; screenshot withheld{remedy}",
                retryable: false
            );
        }

        var masked = redacted.Data!;
        var scale = PixelScale(projected)
            ?? (
                viewport is { Width: > 0 } known && DeviceSupport.ReadPngSize(masked) is { } size
                    ? size.Width / known.Width
                    : 1
            );
        return new EngineScreenshot(masked, scale, redacted.Masked);
    }

    /// <summary>
    /// Raw device pixels, and the display density agent-device labelled them with under dp. Upstream's <c>rawScreenshot</c>. A screenshot
    /// agent-device labels <c>px</c> under dp read no display density, which no retry changes.
    /// </summary>
    private Task<(byte[] Data, double? Density)> RawScreenshotAsync(
        bool normalizeStatusBar,
        InputBudget budget,
        CancellationToken cancellationToken
    ) =>
        CaptureScreenshotAsync(
            async (shot, file) =>
            {
                return (
                    await File.ReadAllBytesAsync(shot.Path ?? file, cancellationToken).ConfigureAwait(false),
                    shot.Coordinates is { Unit: "dp" } label ? label.PixelDensity : null
                );
            },
            normalizeStatusBar,
            budget,
            cancellationToken
        );

    /// <summary>
    /// The image pixels per viewport unit an Android capture is at: 1 under <see cref="MobileCoordinates.Px"/>, whatever the viewport measures,
    /// and the density agent-device divided by under dp, since a window beside a side navigation bar is narrower than the whole-display image.
    /// Null elsewhere, where the scale is the image's width over the viewport's.
    /// </summary>
    private double? PixelScale(ProjectedSnapshot projected) =>
        Options.Coordinates == MobileCoordinates.Px ? 1 : projected.Density;

    /// <summary>
    /// The viewport's pixels for an observation (upstream's <c>capturePixels</c>). Best effort: a screenshot that cannot be taken, or whose
    /// secure fields cannot be proven covered, costs the observation its image, not the step, unless the operation's budget ran out or an
    /// Android screenshot under dp has no display density, which no retry changes. A screen with a secure field that has no bounds to mask
    /// takes none and reports no regions masked, so the harness knows the pixels were withheld, and so does one whose image is not the size of
    /// the screen its labelled bounds describe or whose display density changed since the capture.
    /// </summary>
    private async Task<(EngineScreenshot? Pixels, int? MaskedRegionCount)> CapturePixelsAsync(
        ProjectedSnapshot projected,
        ViewportSize viewport,
        bool comparable,
        InputBudget budget,
        CancellationToken cancellationToken
    )
    {
        if (SecureBounds(projected) is not { } secure)
        {
            // A secure field with no bounds cannot be masked: no image, and no region counts as masked (upstream's `{ masked: 0 }`).
            return (null, 0);
        }

        byte[] data;
        double? density;
        try
        {
            (data, density) = await RawScreenshotAsync(comparable, budget, cancellationToken).ConfigureAwait(false);
        }
        catch (EngineException cause)
            when (cause.Code == EngineErrorCodes.OperationTimeout || DeviceErrors.IsDensityUnknown(cause))
        {
            throw;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null);
        }

        if (secure.Count > 0 && DensityChanged(projected, density))
        {
            return (null, 0);
        }

        if (RedactSecure(data, secure, MaskScale(projected, viewport)) is not { } redacted)
        {
            return (null, null);
        }

        if (redacted.SizeMismatch)
        {
            return (null, 0);
        }

        if (DeviceSupport.ReadPngSize(redacted.Data!) is not { } size)
        {
            return (null, null);
        }

        return (
            new EngineScreenshot(
                redacted.Data!,
                PixelScale(projected) ?? (viewport.Width > 0 ? size.Width / viewport.Width : 1),
                redacted.Masked
            ),
            null
        );
    }

    /// <summary>
    /// How <see cref="RedactSecure"/> places secure bounds on a screenshot: as they are on Android under <see cref="MobileCoordinates.Px"/>, at
    /// the capture's density under dp, and by the image's width over <paramref name="viewport"/>'s otherwise, where an image turned 90 degrees
    /// from <paramref name="viewport"/> is masked at both turns. Under
    /// <see cref="MobileCoordinates.Px"/> the image is checked against the capture's screen, reported or read off its nodes. Under dp it is
    /// checked against the screen only when agent-device reported it, and withheld otherwise (see <see cref="LearnScreen"/>). Upstream's <c>maskScale</c>.
    /// </summary>
    private PointScale MaskScale(ProjectedSnapshot projected, ViewportSize? viewport)
    {
        if (Options.Coordinates == MobileCoordinates.Px)
        {
            return new PointScale.Physical(projected.Screen);
        }

        var screen = projected.ScreenReported ? projected.Screen : null;
        return projected.Density is { } density
            ? new PointScale.ByDensity(density, screen)
            : new PointScale.ByWidth(viewport?.Width, viewport?.Height);
    }

    /// <summary>
    /// Whether a dp screenshot is labelled with a display density other than the capture's: the density changed between the two, so the
    /// capture's bounds no longer place its secure fields on the image. Upstream's <c>densityChanged</c>.
    /// </summary>
    private static bool DensityChanged(ProjectedSnapshot projected, double? density) =>
        density is not null && density != projected.Density;

    /// <summary>
    /// The bounds of every secure node on the screen, in logical points, or null when one has none: no screenshot of that screen can be
    /// masked (upstream's <c>secureBounds</c>).
    /// </summary>
    private static List<BoundingBox>? SecureBounds(ProjectedSnapshot projected)
    {
        var bounds = new List<BoundingBox>();
        foreach (var entry in projected.Index)
        {
            if (entry.Node.States?.Secure is not true)
            {
                continue;
            }

            if (entry.Node.Rect is not { } rect)
            {
                return null;
            }

            bounds.Add(rect);
        }

        return bounds;
    }

    /// <summary>What <see cref="RedactSecure"/> made of an image: the masked bytes, or a size mismatch with the screen <see cref="PointScale"/> names.</summary>
    private readonly record struct Redaction(byte[]? Data, int Masked, bool SizeMismatch);

    /// <summary>
    /// Paints the secure bounds black on a screenshot of the same screen, placed by <paramref name="scale"/>. Returns the masked bytes and how many
    /// regions it painted, or null when the image cannot be read or edited: the caller then withholds the image rather than ship one it could not
    /// prove redacted. An image that is not the screen <paramref name="scale"/> names is a size mismatch (see <see cref="ScreenshotMasking.MaskPng"/>).
    /// Upstream's <c>redactSecure</c>.
    /// </summary>
    private static Redaction? RedactSecure(byte[] data, IReadOnlyList<BoundingBox> secure, PointScale scale)
    {
        if (secure.Count == 0)
        {
            return new Redaction(data, 0, false);
        }

        var rects = secure.Select(rect => new Rect(rect.X, rect.Y, rect.Width, rect.Height)).ToList();
        try
        {
            return ScreenshotMasking.MaskPng(data, rects, scale) is { } masked
                ? new Redaction(masked, rects.Count, false)
                : new Redaction(null, 0, true);
        }
        catch (Exception cause) when (cause is InvalidDataException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static string Invariant(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
