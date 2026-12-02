// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Reports;

namespace E2E.Engine;

/// <summary>
/// .NET-only (#2410): expresses an in-tree <see cref="IEngine"/> as an <see cref="EngineHandle"/>, so
/// <see cref="EngineSessions.CreateEngineSession(EngineSessionOptions)"/> has an input before #2341 defines the engines as handles. Upstream's engines
/// are handles; this adapter is removed with <see cref="IEngine"/>. The handle serves one attempt at a time, as one worker does. The pointer actions and the keyboard dismissal an <see cref="IEngineSession"/> declares per session are declared on the <see cref="IEngine"/> up front (<see cref="IEngine.PointerActionKinds"/>, <see cref="IEngine.CanDismissKeyboard"/>), as a handle declares them. Each node an
/// observation or a locate returns is minted a <see cref="NodeRef"/> whose id is the engine's own <see cref="SemanticNode.Ref"/>, and the
/// adapter keeps the nodes by id so a <c>Perform</c> or <c>ReadStyle</c> on a ref reaches the engine with the node it minted. A locator an
/// engine does not resolve itself is resolved over its observation, so every handle has <c>Locate</c>, as upstream's engines do.
/// </summary>
public static class EngineHandleAdapter
{
    /// <summary>The tree root's id: an observation lists roots, and a snapshot has one root.</summary>
    internal const string RootId = "root";

    /// <summary>Builds the handle of <paramref name="engine"/>. <paramref name="app"/> is what <c>StartAsync</c> is given as the app under test.</summary>
    public static EngineHandle ToHandle(IEngine engine, EngineAppInfo? app = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var holder = new AttemptHolder(engine, app);
        var capabilities = engine.Capabilities;
        var pointerActions = engine.PointerActionKinds.ToArray();
        var spec = new EngineSpec
        {
            Name = engine.Name,
            Version = engine.Version,
            SpiVersion = EngineManifest.SpiVersion,
            Platform = engine.Platform,
            FileApps = engine.FileApps ? true : null,
            LaunchArgumentValues = engine.LaunchArgumentValues ? true : null,
            GrantsAllPermissions = engine.GrantsAllPermissions ? true : null,
            Secrets = engine.Secrets.Count == 0 ? null : engine.Secrets,
            ValidateApp = engine.ValidateApp,
            StartAttempt = holder.StartAttemptAsync,
            SettleAttempt = holder.SettleAsync,
            EndAttempt = holder.EndAsync,
            Observe = holder.ObserveAsync,
            Locate = holder.LocateAsync,
            Perform = holder.PerformAsync,
            Actions = [.. engine.ActionKinds],
            TapModifiers = capabilities.HasFlag(EngineCapabilities.TapModifiers) ? true : null,
            ReadStyle = capabilities.HasFlag(EngineCapabilities.ComputedStyle) ? holder.ReadStyleAsync : null,
            ViewportIntersection = capabilities.HasFlag(EngineCapabilities.ViewportIntersection)
                ? holder.ViewportIntersectionAsync
                : null,
            PerformAt = pointerActions.Length == 0 ? null : holder.PerformAtAsync,
            PointerActions = pointerActions.Length == 0 ? null : pointerActions,
            Keyboard = capabilities.HasFlag(EngineCapabilities.Keyboard)
                ? new EngineKeyboardSpec
                {
                    Dismiss = engine.CanDismissKeyboard
                        ? op => holder.Require().DismissKeyboardAsync(op, op.Signal)
                        : null,
                    Type = (text, replace, op) => holder.Require().TypeTextAsync(text, replace, op, op.Signal),
                    Press = (key, op) => holder.Require().PressAsync(key, op, op.Signal),
                }
                : null,
            Session = new EngineSessionSpec
            {
                Open = (url, op) => holder.Require().OpenAsync(url, op, op.Signal),
                OpenLink = capabilities.HasFlag(EngineCapabilities.OpenLink)
                    ? (url, op) => holder.Require().OpenLinkAsync(url, op, op.Signal)
                    : null,
                Back = capabilities.HasFlag(EngineCapabilities.History)
                    ? op => holder.Require().BackAsync(op, op.Signal)
                    : null,
                Resize = capabilities.HasFlag(EngineCapabilities.Resize)
                    ? (size, op) =>
                        holder.Require().ResizeAsync(new TraceViewport(size.Width, size.Height), op, op.Signal)
                    : null,
                SwitchTab = capabilities.HasFlag(EngineCapabilities.SwitchTab)
                    ? (index, op) => holder.Require().SwitchTabAsync(index, op, op.Signal)
                    : null,
                CloseTab = capabilities.HasFlag(EngineCapabilities.CloseTab)
                    ? (index, op) => holder.Require().CloseTabAsync(index, op, op.Signal)
                    : null,
                Restart = capabilities.HasFlag(EngineCapabilities.History)
                    ? op => holder.Require().RestartAsync(op, op.Signal)
                    : null,
                Reset = capabilities.HasFlag(EngineCapabilities.History)
                    ? op => holder.Require().ClearStateAsync(op, op.Signal)
                    : null,
            },
            State = capabilities.HasFlag(EngineCapabilities.State)
                ? new EngineStateSpec
                {
                    Capture = op => holder.Require().CaptureStateAsync(op, op.Signal),
                    Restore = (state, op) => holder.Require().RestoreStateAsync(state, op, op.Signal),
                }
                : null,
            Artifacts = capabilities.HasFlag(EngineCapabilities.Screenshot)
                ? new EngineArtifactsSpec
                {
                    Screenshot = (label, op) =>
                        holder
                            .Require()
                            .ScreenshotArtifactAsync(label, op.Timeout ?? E2E.Internal.Time.Unbounded, op, op.Signal),
                    StartVideo = capabilities.HasFlag(EngineCapabilities.Video)
                        ? op => holder.Require().StartVideoAsync(op, op.Signal)
                        : null,
                    StopVideo = capabilities.HasFlag(EngineCapabilities.Video)
                        ? op => holder.Require().StopVideoAsync(op, op.Signal)
                        : null,
                }
                : null,
        };
        return EngineManifest.DefineEngine(spec);
    }

    /// <summary>Maps an observation to the snapshot an engine hands the session: the roots under one root node, every ref minted from the engine's.</summary>
    internal static EngineSnapshot ToSnapshot(Observation observation, Func<SemanticNode, string> keep)
    {
        var children = observation.Roots.Select(root => Rekey(root, keep).Node).ToArray();

        var rootNode = observation.TreeUnavailable
            ? new EngineNode(new NodeRef(RootId, ""), Children: children)
            : new EngineNode(new NodeRef(RootId, ""), Role: "root", Children: children);
        return new EngineSnapshot(
            rootNode,
            new ViewportSize { Width = observation.Viewport?.Width ?? 0, Height = observation.Viewport?.Height ?? 0 }
        )
        {
            Location = observation.Location,
            KeyboardVisible = observation.KeyboardVisible,
            Tabs = observation.Tabs,
            Truncated = observation.Truncated,
            TreeUnavailable = observation.TreeUnavailable,
            MaskedRegionCount = observation.MaskedRegionCount,
            Pixels = observation.Pixels is { } pixels
                ? new ObservationPixels(
                    pixels.Png,
                    "image/png",
                    (int)Math.Round((observation.Viewport?.Width ?? 0) * pixels.Scale),
                    (int)Math.Round((observation.Viewport?.Height ?? 0) * pixels.Scale),
                    pixels.Scale
                )
                : null,
        };
    }

    // Mints every ref of a tree from the engine's: the ref a caller holds is the one the adapter kept. Each node converts to its
    // SemanticNode once, over its children's, which are what the session is handed back for that ref.
    private static (EngineNode Node, SemanticNode Semantic) Rekey(EngineNode node, Func<SemanticNode, string> keep)
    {
        var children = (node.Children ?? []).Select(child => Rekey(child, keep)).ToArray();
        var semantic = SemanticNode.Of(node, [.. children.Select(child => child.Semantic)]);
        var id = keep(semantic);
        return (
            node with
            {
                Ref = new NodeRef(id, ""),
                Children = node.Children is null ? null : [.. children.Select(child => child.Node)],
            },
            semantic
        );
    }

    /// <summary>Maps a tree an engine built as <see cref="SemanticNode"/>s, every ref kept as the engine minted it.</summary>
    internal static EngineNode ToNode(SemanticNode node) => SemanticNode.Pair(ToNode(node, found => found.Ref), node);

    /// <summary>Maps one node: states become nullable flags, the ref is minted from the engine's.</summary>
    internal static EngineNode ToNode(SemanticNode node, Func<SemanticNode, string> keep)
    {
        var id = keep(node);
        var states = node.States;
        return new EngineNode(
            new NodeRef(id, ""),
            node.Role,
            node.Name,
            node.Children.Select(child => ToNode(child, keep)).ToArray(),
            new EngineNodeStates(
                Secure: states.Secure ? true : null,
                Hidden: states.Hidden || states.EmptyBox ? true : null,
                Checked: states.CheckedAbsent || !states.CheckedReported ? null : states.Checked,
                Disabled: states.Disabled ? true : null,
                Selected: states.Selected ? true : null,
                Expanded: states.ExpandedAbsent ? null : states.Expanded,
                Pressed: states.PressedAbsent ? null : states.Pressed,
                Focused: states.Focused ? true : null,
                Readonly: states.Readonly
            ),
            node.Text,
            node.Value,
            node.Selection,
            node.TestId,
            node.InputPurpose,
            node.Level,
            WithPlaceholder(node),
            node.Rect,
            node.Origin,
            node.Selector,
            node.FramePath
        );
    }

    // The placeholder is an attribute on the engine contract (the placeholder query reads it from there).
    private static IReadOnlyDictionary<string, string>? WithPlaceholder(SemanticNode node)
    {
        if (node.Placeholder is null || node.Attributes.ContainsKey("placeholder"))
        {
            return node.Attributes.Count == 0 ? null : node.Attributes;
        }

        return new Dictionary<string, string>(node.Attributes, StringComparer.Ordinal)
        {
            ["placeholder"] = node.Placeholder,
        };
    }

    /// <summary>The one attempt a handle serves: its session and the nodes it has minted refs for.</summary>
    private sealed class AttemptHolder(IEngine engine, EngineAppInfo? app)
    {
        private readonly ConcurrentDictionary<string, SemanticNode> _nodes = new(StringComparer.Ordinal);
        private readonly Queue<string> _locatedOrder = new();
        private Task? _disposal;
        private int _generation;
        private int _observationGeneration;

        internal IEngineSession? Session { get; private set; }

        internal async Task StartAttemptAsync(EngineAttemptContext context)
        {
            if (Session is not null || _disposal is not null)
            {
                throw new EngineException(
                    "ENGINE_FAILURE",
                    "the previous attempt of this engine has not ended; it cannot start another."
                );
            }

            _nodes.Clear();
            _locatedOrder.Clear();
            _observationGeneration = 0;
            Session = await engine
                .StartAsync(
                    new EngineStartOptions
                    {
                        BaseUrl = app?.Origin,
                        AttemptId = context.AttemptId,
                        ArtifactsDir = context.ArtifactsDir,
                        BundleId = app?.BundleId,
                        AppPath = app?.AppPath,
                        LaunchArguments = app?.LaunchArguments,
                        LaunchArgumentValues = app?.LaunchArgumentValues,
                        Permissions = app?.Permissions,
                        AllPermissions = app?.AllPermissions ?? false,
                        ResolveSecret = context.ResolveSecret,
                        AppLog = context.AppLog,
                        Navigation = context.Navigation,
                        Environment = context.Environment,
                        // A screen the engine reports for the trace is display-only: its refs are never kept, so none can be acted on.
                        Screen = context.Screen is { } screen
                            ? observation => screen(ToSnapshot(observation, Qualify(NextGeneration())))
                            : null,
                    },
                    context.Signal
                )
                .ConfigureAwait(false);
        }

        internal Task SettleAsync(EngineCleanupContext context) =>
            Session is null ? Task.CompletedTask : Session.SettleAttemptAsync(context.Timeout, context.Signal);

        internal async Task EndAsync(EngineCleanupContext context)
        {
            var session = Session;
            if (session is null)
            {
                return;
            }

            // The disposal is bounded by the cleanup budget the host hands over. When it runs past it the session stays owned until it
            // finishes, so a restart cannot reuse the engine under a disposal still running.
            _disposal ??= session.DisposeAsync().AsTask();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(context.Signal);
            var finished = await Task.WhenAny(_disposal, Task.Delay(context.Timeout, budget.Token))
                .ConfigureAwait(false);
            budget.Cancel();
            if (finished != _disposal)
            {
                throw new EngineException(
                    "CLEANUP_TIMEOUT",
                    $"the engine session did not end within {context.Timeout.TotalMilliseconds:0} ms."
                );
            }

            var disposal = _disposal;
            _disposal = null;
            Session = null;
            _nodes.Clear();
            await disposal.ConfigureAwait(false);
        }

        internal async Task<EngineSnapshot> ObserveAsync(OperationContext operation, ObserveOptions? options)
        {
            var session = Require();
            var observation = await session
                .ObserveAsync(options, operation.Timeout ?? E2E.Internal.Time.Unbounded, operation, operation.Signal)
                .ConfigureAwait(false);
            var generation = NextGeneration();
            RetireObservation(generation);
            return ToSnapshot(observation, node => Keep(generation, node));
        }

        internal async Task<IReadOnlyList<EngineNode>> LocateAsync(
            LocatorExpression expression,
            OperationContext operation
        )
        {
            var session = Require();
            var timeout = operation.Timeout ?? E2E.Internal.Time.Unbounded;
            var matches = await session
                .LocateAsync(expression, timeout, operation, operation.Signal)
                .ConfigureAwait(false);

            var generation = NextGeneration();
            return [.. matches.Select(node => ToNode(SemanticNode.Of(node), found => KeepLocated(generation, found)))];
        }

        internal Task PerformAsync(NodeRef reference, LocatorAction action, OperationContext operation)
        {
            var session = Require();
            if (reference.Id == RootId)
            {
                return action switch
                {
                    LocatorAction.ScrollTo scrollTo => session.ScrollToAsync(
                        scrollTo.Edge,
                        operation,
                        operation.Signal
                    ),
                    LocatorAction.Swipe swipe => session.SwipeAsync(
                        swipe.Direction,
                        swipe.Momentum,
                        operation,
                        operation.Signal
                    ),
                    _ => throw new EngineException("NODE_STALE", "the screen root takes only a swipe or a scrollTo."),
                };
            }

            return session.PerformAsync(Node(reference), action, operation, operation.Signal);
        }

        internal Task PerformAtAsync(Point point, PointerAction action, OperationContext operation) =>
            Require().PerformAtAsync(point, action, operation, operation.Signal);

        internal Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(
            NodeRef reference,
            IReadOnlyList<string> properties,
            OperationContext operation
        ) => Require().ReadStyleAsync(Node(reference), properties, operation, operation.Signal);

        internal Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef reference, OperationContext operation) =>
            Require().ViewportIntersectionAsync(Node(reference), operation, operation.Signal);

        private SemanticNode Node(NodeRef reference) =>
            _nodes.TryGetValue(reference.Id, out var node)
                ? node
                : throw new EngineException("NODE_STALE", $"node {reference.Id} is not in the current observation.");

        // An engine numbers the nodes of each observation from the start, so a ref names a node only within the observation or resolution that
        // minted it. The adapter qualifies each id with that generation, and an observation retires the nodes of the one before, so a saved ref
        // fails as stale instead of selecting a node that took its number.
        private int NextGeneration() => Interlocked.Increment(ref _generation);

        private static Func<SemanticNode, string> Qualify(int generation) => node => generation + "." + node.Ref;

        private string Keep(int generation, SemanticNode node)
        {
            var id = generation + "." + node.Ref;
            _nodes[id] = node;
            return id;
        }

        // Located refs outlive an observation, as upstream's do, but only the newest MaxLocatedRefs stay, so a polling wait cannot grow the map.
        private string KeepLocated(int generation, SemanticNode node)
        {
            var id = Keep(generation, node);
            lock (_locatedOrder)
            {
                _locatedOrder.Enqueue(id);
                while (_locatedOrder.Count > EngineSessions.MaxLocatedRefs)
                {
                    _nodes.TryRemove(_locatedOrder.Dequeue(), out _);
                }
            }

            return id;
        }

        private void RetireObservation(int generation)
        {
            var previous = Interlocked.Exchange(ref _observationGeneration, generation);
            if (previous == 0)
            {
                return;
            }

            var prefix = previous + ".";
            foreach (var id in _nodes.Keys.Where(id => id.StartsWith(prefix, StringComparison.Ordinal)))
            {
                _nodes.TryRemove(id, out _);
            }
        }

        internal IEngineSession Require() =>
            Session ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
    }
}
