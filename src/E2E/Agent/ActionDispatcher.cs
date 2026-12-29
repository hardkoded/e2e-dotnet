// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using static E2E.Agent;
using PolicyDecision = E2E.Reports.PolicyDecision;

namespace E2E;

/// <summary>
/// Upstream's action dispatcher (<c>agent/action-dispatcher.ts</c>): the <see cref="IExecutorActions"/> of one act step. Each
/// verb performs the action on the engine, records it in the step's accounting, and arms the change wait its settle policy
/// asks for. Upstream's <c>commitTargeted</c> is <see cref="CommitAsync(RecordedAction)"/>, and its private <c>targeted</c> is
/// <see cref="TargetedAsync(SemanticNode, CancellationToken, Func{SemanticNode, PreparedObservation, int, Task}, ExecutorTarget?)"/>.
/// </summary>
internal sealed partial class ActionDispatcher : IExecutorActions
{
    // A scroll to a text gives up after this many pages, or once the screen stops moving.
    private const int MaxScrollUntilScreens = 800;

    private const int ScrollUntilStillPages = 3;
    private const int ScrollUntilWrongListPages = 2;

    private readonly AttemptScope _scope;
    private readonly ObservationFeed _feed;
    private readonly StepAccounting _accounting;
    private readonly Func<IReadOnlyList<Secret>> _secrets;
    private readonly ActionHook? _onAction;
    private readonly BeforeActionHook? _onBeforeAction;
    private readonly string _instruction;

    // Actions available during assertions, shared by every dispatcher (upstream's ASSERTION_ACTIONS).
    private static readonly HashSet<string> AssertionActions =
    [
        .. ActionNames.ReadOnlyGrammar.Values.SelectMany(names => names),
    ];

    // Whether this step may only inspect the app (upstream's options.readOnly).
    private readonly bool _readOnly;

    // The action the newest commit ran. A typed value recorded as a derived gap is still described as the fill it was
    // (upstream describes the committed action, not what the trace holds).
    private RecordedAction? _committed;

    // Upstream's actedFrom: the look the last action of the step ran from. A count a later action takes on it may be stale (CountedOnEarlierLook).
    private PreparedObservation? _actedFrom;

    // Upstream's SMALL_INPUT_NUMBER: bare integers in a tool's input below this are never this run's data; see DerivedInput.
    private const int SmallInputNumber = 1000;

    // Upstream's actionsRunning: the grammar actions and mutating tool calls running now; see InFlight.
    private int _actionsRunning;

    // Upstream's toolCalls: read-only tool calls not yet recorded, in the order they started; see RecordToolCalls.
    private readonly List<QueuedToolCall> _toolCalls = [];

    // Upstream's MAX_TYPED_RUN: how many typed values in a row are judged joined: room for a code typed one character per box, and few
    // enough that judging every join after each value stays cheap.
    private const int MaxTypedRun = 12;

    // Upstream's typedRun: the step's run of typed values, oldest first and at most MaxTypedRun long: each value typed since the last
    // action that was not a tap or a Tab press, which JoinTyped judges joined. A value recorded as a gap on its own stays in the run,
    // so the code it is a piece of is still judged whole. A mutating project tool ends the run.
    private readonly List<(int Index, string Value)> _typedRun = [];
    private readonly JsonObject? _params;

    // Upstream's options.templates: the step's fresh inputs, which typeParam fills by JSON Pointer.
    private readonly IReadOnlyList<ParamTemplate> _templates;

    // secrets: what TypeSecretAsync may fill, the secrets the step's params declare. onAction and onBeforeAction: the test's hooks for each completed action
    // and before each action.
    // instruction and parameters: the step's literal input (upstream's options.instruction and options.params), which a typed value is
    // checked against before it is recorded.
    public ActionDispatcher(
        AttemptScope scope,
        ObservationFeed feed,
        StepAccounting accounting,
        Func<IReadOnlyList<Secret>> secrets,
        ActionHook? onAction = null,
        string instruction = "",
        JsonObject? parameters = null,
        BeforeActionHook? onBeforeAction = null,
        bool readOnly = false,
        IReadOnlyList<ParamTemplate>? templates = null
    )
    {
        _templates = templates ?? [];
        _readOnly = readOnly;
        _scope = scope;
        _feed = feed;
        _accounting = accounting;
        _secrets = secrets;
        _onAction = onAction;
        _onBeforeAction = onBeforeAction;
        _instruction = instruction;
        _params = parameters;
    }

    public Task TapAsync(ExecutorTarget target, ClickOptions? options, CancellationToken cancellationToken = default) =>
        ClickAsync("tap", target, options, cancellationToken);

    public Task DoubleTapAsync(
        ExecutorTarget target,
        ClickOptions? options,
        CancellationToken cancellationToken = default
    ) => ClickAsync("doubleTap", target, options, cancellationToken);

    public Task SecondaryTapAsync(
        ExecutorTarget target,
        ClickOptions? options,
        CancellationToken cancellationToken = default
    ) => ClickAsync("secondaryTap", target, options, cancellationToken);

    public Task LongPressAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        NodeVerbAsync("longPress", target, new LocatorAction.LongPress(), cancellationToken);

    public Task HoverAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        NodeVerbAsync("hover", target, new LocatorAction.Hover(), cancellationToken);

    // Upstream's nodeVerb for a verb that carries nothing but its target.
    private Task NodeVerbAsync(
        string kind,
        ExecutorTarget target,
        LocatorAction action,
        CancellationToken cancellationToken
    ) =>
        RunAsync(
            kind,
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, action, token).ConfigureAwait(false);
                await CommitAsync(kind, node).ConfigureAwait(false);
            },
            cancellationToken
        );

    /// <summary>
    /// Upstream's <c>drag</c>: drags one node onto another. The destination is resolved beside the source on every attempt of the
    /// relocation loop, so both come from the same look at the screen. Its placement is recorded like the source's, so a replay can
    /// tell one "Done" column from another.
    /// </summary>
    public Task DragAsync(
        ExecutorTarget source,
        ExecutorTarget destination,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(destination);
        return RunAsync("dragTo", token => DragOntoAsync(source, destination, token), cancellationToken);
    }

    // Upstream's dragOnto: the body of a node drag past the source's resolution, shared by the drag verb and the drag of two points that land on listed controls.
    private async Task DragOntoAsync(ExecutorTarget source, ExecutorTarget destination, CancellationToken token)
    {
        var node = Resolve(source);
        SemanticNode? dropped = null;
        node = await TargetedAsync(node, token, async (found, _, attempt) =>
            {
                // The first attempt reads the node the tool loop resolved; one after a relocation reads the fresh look.
                dropped =
                    attempt == 0
                        ? Resolve(destination)
                        : _feed.Lookup(destination).Node
                            ?? throw ObservationFeed.NodeGone(destination.Id.TrimStart('#'));
                await _scope
                    .Target.PerformAsync(
                        found.Ref,
                        new LocatorAction.DragTo(dropped.Ref),
                        _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
        var recorded = Target(node, "drag", PlacementOf(node));
        var dropPlacement = PlacementOf(dropped!);
        _accounting.Recorder.Poison(dropPlacement.Within, dropPlacement.IdScope);
        recorded.DescribedDestination = DescribePlaced(dropped!, dropPlacement);
        recorded.Destination = Recorded(recorded.DescribedDestination, dropPlacement);
        await CommitAsync(recorded).ConfigureAwait(false);
    }

    // Upstream's nodeVerb for the tap family: the modifiers are checked before a slot is taken, and recorded with the action.
    private Task ClickAsync(
        string kind,
        ExecutorTarget target,
        ClickOptions? options,
        CancellationToken cancellationToken
    )
    {
        var modifiers = RequireClickModifiers(options, kind, _scope.EngineCapabilities);
        return RunAsync(
            kind,
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, ClickAction(kind, modifiers), token).ConfigureAwait(false);
                var recorded = Target(node, kind, PlacementOf(node));
                recorded.Modifiers = modifiers?.Select(modifier => modifier.ToString()).ToList();
                await CommitAsync(recorded).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// The <c>modifiers</c> of a tap-family action, validated: distinct key modifiers, on an engine that declares
    /// <see cref="EngineCapabilities.TapModifiers"/>. An empty list holds nothing and is dropped, so the recorded action stays
    /// clean. Upstream's <c>requireClickModifiers</c>; the capability check is its session's <c>perform</c>.
    /// </summary>
    internal static IReadOnlyList<KeyModifier>? RequireClickModifiers(
        ClickOptions? options,
        string verb,
        EngineCapabilities capabilities
    )
    {
        if (options?.Modifiers is not { } given)
        {
            return null;
        }

        var modifiers = new List<KeyModifier>();
        foreach (var modifier in given)
        {
            if (!Enum.IsDefined(modifier))
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    verb + "() modifiers must be an array of " + string.Join(", ", KeyModifiers.Names)
                );
            }

            if (modifiers.Contains(modifier))
            {
                throw new TestException("INVALID_ARGUMENT", verb + "() names a modifier twice");
            }

            modifiers.Add(modifier);
        }

        if (modifiers.Count == 0)
        {
            return null;
        }

        if (!capabilities.HasFlag(EngineCapabilities.TapModifiers))
        {
            var kind = verb switch
            {
                "click" or "tap" => "tap",
                "dblclick" => "doubleTap",
                _ => verb,
            };
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"modifiers on the \"{kind}\" action are not available on this target: its engine does not declare actions.modifiers"
            );
        }

        return modifiers;
    }

    /// <summary>The engine action of a <c>tap</c>, <c>doubleTap</c>, or <c>secondaryTap</c> holding <paramref name="modifiers"/>.</summary>
    internal static LocatorAction ClickAction(string kind, IReadOnlyList<KeyModifier>? modifiers) =>
        kind switch
        {
            "doubleTap" => new LocatorAction.DoubleTap(modifiers),
            "secondaryTap" => new LocatorAction.SecondaryTap(modifiers),
            _ => new LocatorAction.Tap(modifiers),
        };

    public Task TypeAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        return FillAsync(target, value, null, cancellationToken);
    }

    public async Task<TypeParamResult> TypeParamAsync(
        ExecutorTarget target,
        string path,
        CancellationToken cancellationToken = default
    )
    {
        var input = DeclaredInput(path);
        return await Fill.FillWithKeyboardRecoveryAsync(
                () => FillAsync(target, input.Value, input.Pointer, cancellationToken),
                this,
                target,
                input.Value,
                !_accounting.ReplayingTrace && _scope.EngineCapabilities.HasFlag(EngineCapabilities.Keyboard),
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    // Upstream's lookup in typeParam: only a pointer the step lists is filled; live and replay share it.
    internal ParamTemplate DeclaredInput(string path)
    {
        foreach (var template in _templates)
        {
            if (string.Equals(template.Pointer, path, StringComparison.Ordinal))
            {
                return template;
            }
        }

        throw new TestException("INVALID_ARGUMENT", "typeParam requires a JSON Pointer listed in step.inputParams");
    }

    // Upstream's fill: a literal value, or a fresh input recorded by its pointer.
    private Task FillAsync(ExecutorTarget target, string value, string? param, CancellationToken cancellationToken) =>
        RunAsync(
            "type",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, new LocatorAction.Fill(value, false), token).ConfigureAwait(false);
                var action = Target(node, "fill", PlacementOf(node));
                action.Param = param;
                await CommitTypedAsync(action, value, node.InputPurpose, node).ConfigureAwait(false);
            },
            cancellationToken
        );

    // The secrets the step's params declare are the only ones typeSecret may fill (upstream's options.secrets.get(name) in typeSecret);
    // live and replay share this lookup, so both give the same code and message.
    internal Secret DeclaredSecret(string secretName)
    {
        var secrets = _secrets();
        if (
            secrets.FirstOrDefault(item => string.Equals(item.Name, secretName, StringComparison.Ordinal)) is { } secret
        )
        {
            return secret;
        }

        var names = secrets.Select(known => known.Name).Distinct(StringComparer.Ordinal);
        var declared = string.Join(", ", names.Select(name => "\"" + name + "\""));
        throw new AgentException(
            "POLICY_DENIED",
            "secret \""
                + secretName
                + "\" was not declared in this step's params, which declare "
                + (declared.Length == 0 ? "no secrets" : declared)
                + "; type a value the step gives in plain text as ordinary text",
            blocked: true
        );
    }

    public async Task TypeSecretAsync(
        ExecutorTarget target,
        string secretName,
        CancellationToken cancellationToken = default
    )
    {
        // Checked before a slot is taken: the name must come from the step's own params, so an executor can never fill a
        // secret the test did not hand it.
        var secret = DeclaredSecret(secretName);
        await RunAsync(
                "typeSecret",
                async token =>
                {
                    var node = Resolve(target);
                    // The provider, if any, is asked once the policy has passed for the node as it is now (upstream's authorizeSecretFill resolves last).
                    node = await TargetedAsync(node, token, async (found, _, _) =>
                        {
                            var resolved = await SecretFill
                                .AuthorizeSecretFillAsync(PolicyHost, _scope, secret, found, token)
                                .ConfigureAwait(false);
                            await _scope
                                .Target.PerformAsync(
                                    found.Ref,
                                    new LocatorAction.Fill(resolved.Value, true),
                                    _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                                )
                                .ConfigureAwait(false);
                        })
                        .ConfigureAwait(false);
                    // Recorded by stable name only; replay runs the full authorization again.
                    await CommitAsync("fill", node, value: "<secret:" + secret.Name + ">").ConfigureAwait(false);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    public Task ClearAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        RunAsync(
            "clear",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, new LocatorAction.Clear(), token).ConfigureAwait(false);
                await CommitAsync("clear", node).ConfigureAwait(false);
            },
            cancellationToken
        );

    public Task PressAsync(ExecutorTarget? target, string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new TestException("INVALID_ARGUMENT", "press requires a key");
        }

        // Checked before the action is committed, as the locator tier does, so a bad argument is INVALID_ARGUMENT to the executor and never a failed action.
        Keys.RequireKey(key);

        // A key with no node is upstream's pressKey.
        if (target is null)
        {
            return PressKeyAsync(key, cancellationToken);
        }

        return RunAsync(
            "press",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, new LocatorAction.Press(key), token).ConfigureAwait(false);
                if (SingleCodePoint(key))
                {
                    var action = Target(node, "press", PlacementOf(node));
                    action.Key = key;
                    await CommitTypedAsync(action, key, node.InputPurpose, node).ConfigureAwait(false);
                }
                else
                {
                    await CommitAsync("press", node, key: key).ConfigureAwait(false);
                }
            },
            cancellationToken
        );
    }

    // Upstream's typeText: keyboard input to whatever holds focus. No node is resolved, so no descriptor is recorded: the trace keeps the
    // value and replays it as given after the actions that gave the field focus. An engine that finds nothing editable focused refuses
    // (NOT_ACTIONABLE), which reaches the executor as an ordinary failed action to read and work around.
    public Task TypeTextAsync(
        string value,
        TypeTextOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        if (value is null)
        {
            throw new TestException("INVALID_ARGUMENT", "typeText value must be a string");
        }

        var replace = options?.Replace == true;
        return RunAsync(
            "typeText",
            async token =>
            {
                await _scope
                    .Target.Keyboard.TypeAsync(
                        value,
                        replace,
                        _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                // `typeText` names no field: in a step whose screens listed a one-time-code field, its value may be that code.
                await CommitTypedAsync(
                        new RecordedAction { Kind = "typeText", Replace = replace },
                        value,
                        _feed.OneTimeCodeShown ? "one-time-code" : null
                    )
                    .ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    // Upstream's recordTrace: a press of one character is typed input that a step may have read off the screen or a code field.
    private static bool SingleCodePoint(string key) =>
        key.Length == 1 || (key.Length == 2 && char.IsSurrogatePair(key, 0));

    // Upstream's pressKey: one key to whatever holds focus.
    public Task PressKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new TestException("INVALID_ARGUMENT", "pressKey requires a key");
        }

        Keys.RequireKey(key);

        return RunAsync(
            "pressKey",
            async token =>
            {
                await _scope
                    .Target.Keyboard.PressAsync(
                        key,
                        _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                var action = new RecordedAction { Kind = "pressKey", Key = key };
                if (SingleCodePoint(key))
                {
                    await CommitTypedAsync(action, key, _feed.OneTimeCodeShown ? "one-time-code" : null)
                        .ConfigureAwait(false);
                }
                else
                {
                    await CommitAsync(action).ConfigureAwait(false);
                }
            },
            cancellationToken
        );
    }

    // Upstream's dismissKeyboard: hides an on-screen keyboard. No node is resolved, so none is recorded.
    public Task DismissKeyboardAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "dismissKeyboard",
            async token =>
            {
                await _scope
                    .Target.Keyboard.DismissAsync(
                        _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                await CommitAsync(new RecordedAction { Kind = "dismissKeyboard" }).ConfigureAwait(false);
            },
            cancellationToken
        );

    public Task SelectAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        return RunAsync(
            "selectOption",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, new LocatorAction.Select(value), token).ConfigureAwait(false);
                await CommitAsync("select", node, value: value).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    public Task CheckAsync(ExecutorTarget target, bool check, CancellationToken cancellationToken = default) =>
        RunAsync(
            check ? "check" : "uncheck",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, check ? new LocatorAction.Check() : new LocatorAction.Uncheck(), token)
                    .ConfigureAwait(false);
                await CommitAsync(check ? "check" : "uncheck", node).ConfigureAwait(false);
            },
            cancellationToken
        );

    /// <summary>
    /// Upstream's <c>upload</c>: attaches files to a file input. The paths are authorized against the project root before the node is
    /// resolved and before an action slot is taken, each decision recorded on the step; the trace keeps them as given and replay
    /// authorizes them again.
    /// </summary>
    public Task UploadAsync(
        ExecutorTarget target,
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken = default
    )
    {
        var authorized = AuthorizeUpload(paths);
        return RunAsync(
            "setInputFiles",
            async token =>
            {
                var node = Resolve(target);
                await TargetedAsync(node, new LocatorAction.SetInputFiles(authorized.Resolved), token)
                    .ConfigureAwait(false);
                var recorded = Target(node, "upload", PlacementOf(node));
                recorded.Paths = [.. authorized.Given];
                await CommitAsync(recorded).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    /// <summary>Authorizes the paths of one upload against the project root, recording the decision on the step (upstream's <c>authorizeUploadPaths</c> call).</summary>
    internal AuthorizedUpload AuthorizeUpload(IReadOnlyList<string>? paths) => AuthorizeUpload(_scope, paths);

    internal static AuthorizedUpload AuthorizeUpload(AttemptScope scope, IReadOnlyList<string>? paths) =>
        UploadPaths.AuthorizeUploadPaths(
            new StepPolicyHost(scope.Steps),
            paths,
            scope.ProjectRoot ?? Directory.GetCurrentDirectory()
        );

    /// <summary>The seam a policy records its decisions through, onto this step's events (upstream's <c>policyHost</c>).</summary>
    internal StepPolicyHost PolicyHost => new(_scope.Steps);

    internal sealed class StepPolicyHost(StepRecorder steps) : IUploadPolicyHost, ISecretFillHost
    {
        public void RecordPolicy(string name, PolicyDecision decision, string? code = null) =>
            Phases.RecordPolicyEvent(steps, name, decision, code);
    }

    public Task ScrollToAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
        RunAsync(
            "scrollIntoView",
            async token =>
            {
                var node = Resolve(target);
                node = await TargetedAsync(node, new LocatorAction.ScrollIntoView(), token, target)
                    .ConfigureAwait(false);
                await CommitAsync("scrollTo", node).ConfigureAwait(false);
            },
            cancellationToken
        );

    public Task ScrollUntilAsync(
        string text,
        ScrollDirection direction,
        ExecutorTarget? list = null,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > AgentTools.MaxScrollToText)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "scroll to a text requires the text to reach, up to "
                    + AgentTools.MaxScrollToText.ToString(CultureInfo.InvariantCulture)
                    + " characters"
            );
        }

        CheckDirection(direction);
        return RunAsync(
            "scrollUntil",
            async token =>
            {
                var (paged, spans, screens) = await PageUntilAsync(text, direction, list, token).ConfigureAwait(false);
                var target = paged is null ? null : Target(paged, "scrollUntil", PlacementOf(paged));
                var action = target is null
                    ? new RecordedAction { Kind = "scrollUntil" }
                    : TraceRecorder.ActionOf("scrollUntil", TraceRecorder.TargetOf(target));
                action.Described = target?.Described;
                action.TargetText = target?.Text;
                action.Direction = DirectionName(direction);
                action.Text = text;
                action.Spans = spans;
                action.Screens = screens;
                await CommitAsync(action).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    public Task ScrollAsync(
        ExecutorTarget? list,
        ScrollDirection direction,
        int times = 1,
        CancellationToken cancellationToken = default
    )
    {
        CheckDirection(direction);
        if (times is < 1 or > AgentTools.MaxScrollTimes)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "scroll times must be 1 to " + AgentTools.MaxScrollTimes.ToString(CultureInfo.InvariantCulture)
            );
        }

        return RunAsync(
            "scroll",
            async token =>
            {
                var actions = _accounting.Recorder.Actions;
                SemanticNode? node = null;
                for (var repeat = 0; repeat < times; repeat++)
                {
                    if (repeat > 0)
                    {
                        // Each later repeat reads a settled screen first, and pages the list as that screen shows it.
                        ArmAfter(actions[^1], replaying: _accounting.ReplayingTrace);
                        await LookInActionAsync(SettleMode.HeldStill, "page", null, token).ConfigureAwait(false);
                    }

                    // A list that filled the screen and left the tree scrolls as the viewport does (scroll-target.ts).
                    var resolved = list is null ? null : ScrollTarget.ResolveScrollTarget(_feed, list);
                    if (resolved is null)
                    {
                        await _scope
                            .Target.SwipeAsync(
                                new LocatorAction.Swipe(direction, Swipe.DefaultDistance, Swipe.DefaultDuration),
                                _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                            )
                            .ConfigureAwait(false);
                        RecordScroll(direction, null, null);
                        continue;
                    }

                    TraceViewport? viewport = null;
                    node = await TargetedAsync(
                            resolved.Node,
                            token,
                            async (found, observation, _) =>
                            {
                                await _scope
                                    .Target.PerformAsync(
                                        found.Ref,
                                        new LocatorAction.Swipe(
                                            direction,
                                            Swipe.DefaultDistance,
                                            Swipe.DefaultDuration
                                        ),
                                        _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                                    )
                                    .ConfigureAwait(false);
                                viewport = observation.Viewport;
                            },
                            list
                        )
                        .ConfigureAwait(false);
                    RecordScroll(direction, node, viewport);
                }

                if (list is not null && node is not null)
                {
                    list.Node = node;
                }

                await ArmAndNotifyAsync(actions[^1]).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// What <c>navigate</c> reads a URL against to find its credentials, never navigated to: a credential would land in the step log and
    /// the replay cache as typed. Read against an http base, so a scheme-relative <c>//user:pass@host</c> shows its credentials whatever
    /// the app's base is, a file's included. Upstream's <c>CREDENTIAL_PROBE_BASE</c> check in <c>navigate</c>.
    /// </summary>
    internal static void RefuseNavigateCredentials(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (Uri.TryCreate(new Uri("http://navigate.invalid/"), url.Trim(), out var probe) && probe.UserInfo.Length > 0)
        {
            throw new TestException(
                "POLICY_DENIED",
                "navigate refuses a URL with credentials; configure app.basicAuth instead"
            );
        }
    }

    public Task NavigateAsync(string url, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new TestException("INVALID_ARGUMENT", "navigate requires a URL");
        }

        var trimmed = url.Trim();
        RefuseNavigateCredentials(trimmed);

        return RunAsync(
            "navigate",
            async token =>
            {
                var operation = _accounting.Operation(OperationContext.Agent, _scope.ActionTimeout, token);
                if (_scope.OpensLinks)
                {
                    // A device app has no URL: the engine joins a path to the target's `app.linkBase` and checks the scheme.
                    await _scope.Target.App.OpenLinkAsync(trimmed, operation).ConfigureAwait(false);
                }
                else
                {
                    // The engine's navigate resolves the URL and enforces its scheme policy.
                    await _scope.Target.App.OpenAsync(trimmed, operation).ConfigureAwait(false);
                }

                await CommitAsync(
                        new RecordedAction
                        {
                            Kind = "navigate",
                            Url = CacheRoute.AppNavigation(trimmed, _scope.AppOrigin),
                        }
                    )
                    .ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    public Task BackAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "back",
            async token =>
            {
                await _scope
                    .Target.App.BackAsync(_accounting.Operation(OperationContext.Agent, _scope.ActionTimeout, token))
                    .ConfigureAwait(false);
                await CommitAsync(new RecordedAction { Kind = "back" }).ConfigureAwait(false);
            },
            cancellationToken
        );

    // Upstream's resize: sets the viewport to whole CSS pixels within the limits, for a layout at another width.
    public Task ResizeAsync(TraceViewport size, CancellationToken cancellationToken = default)
    {
        var viewport = Geometry.RequireViewportSize(size);
        return RunAsync(
            "resize",
            async token =>
            {
                await _scope
                    .Target.App.ResizeAsync(
                        new ViewportSize { Width = viewport.Width, Height = viewport.Height },
                        _accounting.Operation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                _scope.Steps.AttachViewport(new StepViewport(viewport.Width, viewport.Height, 1));
                await CommitAsync(new RecordedAction { Kind = "resize", Size = viewport }).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    // Upstream's switchTab: shows the open tab numbered `tab` from 1, as the observation counts them.
    public Task SwitchTabAsync(int tab, CancellationToken cancellationToken = default)
    {
        if (tab < 1)
        {
            throw new TestException("INVALID_ARGUMENT", "switchTab requires a tab number from 1");
        }

        return RunAsync(
            "switchTab",
            async token =>
            {
                await _scope
                    .Target.App.SwitchTabAsync(
                        tab - 1,
                        _accounting.Operation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                await CommitAsync(new RecordedAction { Kind = "switchTab", Tab = tab - 1 }).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    // Upstream's closeTab: closes the open tab numbered `tab` from 1, as the observation counts them.
    public Task CloseTabAsync(int tab, CancellationToken cancellationToken = default)
    {
        if (tab < 1)
        {
            throw new TestException("INVALID_ARGUMENT", "closeTab requires a tab number from 1");
        }

        return RunAsync(
            "closeTab",
            async token =>
            {
                await _scope
                    .Target.App.CloseTabAsync(
                        tab - 1,
                        _accounting.Operation(OperationContext.Agent, _scope.ActionTimeout, token)
                    )
                    .ConfigureAwait(false);
                await CommitAsync(new RecordedAction { Kind = "closeTab", Tab = tab - 1 }).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// Runs one grammar action against the action budget: the slot is taken before anything else, since a failed action was
    /// still an attempt. A failure of an action that ran past the step's end is the step's own hard stop, not the action's.
    /// </summary>
    private Task RunAsync(string name, Func<CancellationToken, Task> body, CancellationToken cancellationToken) =>
        _accounting.Queue.RunAsync(() => RunNowAsync(name, body, cancellationToken));

    // Upstream's runActionNow: RunAsync's body, for a caller already inside the queue (a point verb resolves its point there first).
    private async Task RunNowAsync(string name, Func<CancellationToken, Task> body, CancellationToken cancellationToken)
    {
        AssertAllowed(name);
        _accounting.Reserve();
        await BeforeAsync().ConfigureAwait(false);
        AssertAllowed(name);
        _accounting.Trace?.BeforeDispatch();
        // The call runs under the step's own token as well as the caller's, so a step that ends stops an action in flight.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_accounting.Token, cancellationToken);
        var actions = _accounting.Recorder.Actions;
        try
        {
            // One engine event named for the action, saying what it did once the action was recorded.
            await Phases
                .InstrumentPhaseAsync(
                    new PhaseHost(_scope.Steps, _scope.Debug, _scope.Redactor.Redact),
                    new PhaseSpec(StepEventKind.Engine, Phases.Action, name),
                    async () =>
                    {
                        var before = _accounting.Recorder.PushedCount;
                        await InFlightAsync(() => body(linked.Token)).ConfigureAwait(false);
                        return before;
                    },
                    // The action is described whether or not the recording kept it: it ends at its first gap, and what it holds ends there.
                    before =>
                        _accounting.Recorder.PushedCount > before
                        && (_committed ?? actions.LastOrDefault()) is { } committed
                            ? new PhaseDetail(Detail: _scope.Redactor.Redact(SummaryOf(committed)))
                            : new PhaseDetail()
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (MarkIfUnconfirmed(cause))
        {
            throw;
        }
        catch (Exception) when (CheckStep())
        {
            throw;
        }
        catch (Exception cause)
        {
            if (HasUnconfirmedCode(cause))
            {
                _accounting.Trace?.MarkUnconfirmedAction();
            }

            if (cause is EngineException engine)
            {
                // Upstream's instrumentPhase maps an engine failure onto the agent codes before the executor reads it
                // (agent/error.ts's toAgentError through classifyError's translateEngineError): a non-retryable
                // NODE_STALE reaches the executor as LOCATOR_NOT_FOUND with the engine error as its cause. The
                // relocation loop inside the action still read the raw engine error. No suffix, as classifyError adds none.
                throw ErrorSerializer.TranslateEngineError(engine);
            }

            throw;
        }
    }

    private static bool HasUnconfirmedCode(Exception error)
    {
        Exception? current = error;
        for (var depth = 0; depth < 16 && current is not null; depth++, current = current.InnerException)
        {
            if (
                current is E2EException
                {
                    Code: EngineErrorCodes.ActionMayHaveCommitted or EngineErrorCodes.EngineFailure
                }
            )
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Upstream's <c>assertAllowed</c>: assertions may move the viewport but cannot interact with application state.</summary>
    internal void AssertAllowed(string name)
    {
        if (_accounting.Trace?.VerifyOnly == true)
        {
            throw _accounting.Fatalize(
                new AgentException("POLICY_DENIED", "replay verification cannot perform " + name, blocked: true)
            );
        }

        if (_readOnly && !AssertionActions.Contains(name))
        {
            throw _accounting.Fatalize(
                new AgentException("POLICY_DENIED", "agent.assert cannot perform " + name, blocked: true)
            );
        }
    }

    // Upstream's catch in runActionNow: a failure that may have reached the app leaves the step unrecorded. Never catches.
    private bool MarkIfUnconfirmed(Exception? cause)
    {
        for (var depth = 0; depth < 16 && cause is not null; depth++, cause = cause.InnerException)
        {
            if (cause is E2EException { Code: "ACTION_MAY_HAVE_COMMITTED" or "ENGINE_FAILURE" })
            {
                _accounting.ActionUnconfirmed?.Invoke();
                break;
            }
        }

        return false;
    }

    // Throws the step's hard stop when the clock or the cancel ended it. Otherwise the action's own failure goes through.
    private bool CheckStep()
    {
        _accounting.Checkpoint();
        return false;
    }

    private static void CheckDirection(ScrollDirection direction)
    {
        if (!Enum.IsDefined(direction))
        {
            throw new TestException("INVALID_ARGUMENT", "invalid scroll direction \"" + direction + "\"");
        }
    }

    // The node an id names on the screens the step has seen. The tool loop's targets hold theirs already.
    private SemanticNode Resolve(ExecutorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Node
            ?? (target.Node = _feed.LastSeen(target.Id.TrimStart('#'))?.Node)
            ?? throw new TestException(
                "LOCATOR_NOT_FOUND",
                "node " + target.Id + " is not on the current screen; it was removed or never existed"
            );
    }

    /// <summary>
    /// Pages a list, or the viewport, until a node reading <paramref name="text"/> is on the
    /// screen, then brings it into view. A screen that stops moving ends the paging, and a
    /// list that does not move hands the paging to the viewport. The list is re-found before
    /// every page.
    /// </summary>
    internal async Task<(SemanticNode? Node, double? Spans, int Screens)> PageUntilAsync(
        string text,
        ScrollDirection direction,
        ExecutorTarget? list,
        CancellationToken token
    )
    {
        PageReading? previous = null;
        // The list the paging reads and scrolls, dropped once it stops paging; `list` stays what the step asked for (upstream's `within`).
        var within = list;
        (SemanticNode? Node, double? Spans) paged = (null, null);
        var still = 0;
        var stale = 0;
        // After scrollIntoView gives up, such as on a moving row, fall back to checking and paging as on engines without scrollIntoView.
        var intoViewGaveUp = false;
        var screens = 0;
        // Only the list being paged is read while it is on screen; once it is gone the whole screen is, as the paging itself falls back
        // to the viewport. The list is re-found as paging re-finds it, `#` prefix, renumbered tree, and renamed scroll view included, so
        // the two read one node.
        SemanticNode? ReadFound(SessionObservation seen)
        {
            var scope = within is null ? null : ScrollTargetOrLost(within)?.Node;
            return Reading.NodeReading(seen, text, _scope.Redactor, scope);
        }

        // A page at least a third (two lines at least) of whose lines are new, and no sparser, has landed and is read once.
        // Anything else is read until it holds. A screen that still matches the one before the swipe is not done holding
        // after two polls: a list that appends when it reaches the end does so after that, and those polls would call the
        // list ended. It is re-read for the held-still beat.
        var observation = await LookInActionAsync(SettleMode.Raw, "page", null, token).ConfigureAwait(false);
        _feed.MarkActing();
        for (; ; )
        {
            var found = ReadFound(observation);
            if (found is not null)
            {
                // An engine that can bring a node in does, whatever the box says: a windowed list renders a row a little before it is
                // visible. Without `scrollIntoView`, page once more if the row is still past the edge.
                if (!_scope.Target.Verbs.Contains("scrollTo") || intoViewGaveUp)
                {
                    if (IsInViewport(found.Rect, observation.Viewport))
                    {
                        return (paged.Node, paged.Spans, screens);
                    }
                }
                else
                {
                    var operation = _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token);
                    var timeout = operation.Timeout is { } given
                        ? TimeSpan.FromTicks(Math.Min(given.Ticks, Swipe.ScrollIntoViewLimit.Ticks))
                        : Swipe.ScrollIntoViewLimit;
                    try
                    {
                        await _scope
                            .Target.PerformAsync(
                                found.Ref,
                                new LocatorAction.ScrollIntoView(),
                                operation with
                                {
                                    Timeout = timeout,
                                }
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        // A cancelled or expired step ends here, whatever the scroll reports.
                        _accounting.Checkpoint(cause);
                        // Re-read the screen when a windowed list remounted the row, or when scrollIntoView timed out or rejected a
                        // moving row, since the row may have left the screen since the last read.
                        if (
                            cause is EngineException { Code: EngineErrorCodes.NodeStale, Retryable: true }
                            && stale < ErrorSerializer.MaxStaleRelocations
                        )
                        {
                            stale += 1;
                            observation = await LookInActionAsync(SettleMode.Raw, "page", null, token)
                                .ConfigureAwait(false);
                            continue;
                        }

                        if (!Swipe.ScrollIntoViewGaveUp(cause))
                        {
                            throw;
                        }

                        intoViewGaveUp = true;
                        observation = await LookInActionAsync(SettleMode.Raw, "page", null, token)
                            .ConfigureAwait(false);
                        // The step may have ended or been cancelled during the look.
                        _accounting.Checkpoint();
                        continue;
                    }

                    if (IsInViewport(found.Rect, observation.Viewport))
                    {
                        return (paged.Node, paged.Spans, screens);
                    }

                    // Browsers scroll an off-edge row into view, but a device leaves a row alone when it can't find a scroll container
                    // for it. Re-read the row and page once more if it's still past the edge.
                    observation = await LookInActionAsync(SettleMode.Raw, "page", null, token).ConfigureAwait(false);
                    var again = ReadFound(observation);
                    if (again is not null && IsInViewport(again.Rect, observation.Viewport))
                    {
                        return (paged.Node, paged.Spans, screens);
                    }
                }
            }

            if (screens >= MaxScrollUntilScreens)
            {
                throw new TestException(
                    "LOCATOR_NOT_FOUND",
                    "Nothing reading \""
                        + text
                        + "\" came into view within "
                        + MaxScrollUntilScreens.ToString(CultureInfo.InvariantCulture)
                        + " screens."
                );
            }

            var reading = observation.IsPixelsOnly() ? null : Reading.ReadPage(observation);
            still =
                reading is not null && previous is not null && !Reading.PageMoved(previous, reading) ? still + 1 : 0;
            if (still >= ScrollUntilStillPages)
            {
                throw new TestException(
                    "LOCATOR_NOT_FOUND",
                    "Nothing reading \""
                        + text
                        + "\" came into view before the screen stopped moving "
                        + DirectionName(direction)
                        + ", after "
                        + screens.ToString(CultureInfo.InvariantCulture)
                        + " screens."
                );
            }

            if (still >= ScrollUntilWrongListPages && within is not null)
            {
                within = null;
                still = 0;
            }

            // A replayed search for a text the screen has not shown yet marks a viewport swipe after a new page of a complete read.
            var continuation =
                _accounting.ReplayingTrace
                && list is null
                && found is null
                && previous is not null
                && reading is not null
                && !_feed.PreparedOf(observation).Truncated
                && Reading.PageLanded(previous, reading);
            previous = reading;
            var turned = await PageAsync(direction, within, continuation, token).ConfigureAwait(false);
            paged = turned.Paged;
            within = turned.Within;
            // A page at least a third (two lines at least) of whose lines are new, and no sparser, has landed and is read once.
            // Anything else is read until it holds. A screen that still matches the one before the swipe is not done holding
            // after two polls: a list that appends when it reaches the end does so after that, and those polls would call the
            // list ended. It is re-read for the held-still beat.
            observation = await ReadScrolledPageAsync(previous, token).ConfigureAwait(false);
            screens += 1;
        }
    }

    // The screen after one page of a scroll to text (upstream's readScrolledPage). A landed page, or one that changed and then
    // held, is returned as the held-still look reads it. A page that has not moved at all is re-read until it does, or the beat
    // runs out.
    private async Task<SessionObservation> ReadScrolledPageAsync(PageReading? previous, CancellationToken token)
    {
        bool Landed(SessionObservation seen) =>
            previous is not null && !seen.IsPixelsOnly() && Reading.PageLanded(previous, Reading.ReadPage(seen));

        // The screen still reads as the one from before the swipe, so a late append may still be coming.
        bool StillThere(SessionObservation seen) =>
            previous is not null && !seen.IsPixelsOnly() && !Reading.PageMoved(previous, Reading.ReadPage(seen));

        var observation = await LookInActionAsync(SettleMode.HeldStill, "page", Landed, token).ConfigureAwait(false);

        // The beat starts when that look returns. The look can itself spend a second on a shape that never settles, and that
        // second is not the wait for a list that appends after the screen has held.
        var beatEnds = DateTimeOffset.UtcNow + SettlePolicy.HeldStill;
        while (StillThere(observation) && _accounting.RemainingMs() > AgentObservation.SettlePoll.TotalMilliseconds)
        {
            var pause = Min(AgentObservation.SettlePoll, beatEnds - DateTimeOffset.UtcNow);
            if (pause <= TimeSpan.Zero)
            {
                break;
            }

            await Task.Delay(pause, token).ConfigureAwait(false);
            observation = await LookInActionAsync(SettleMode.Raw, "page", null, token).ConfigureAwait(false);
        }

        return observation;
    }

    // Upstream's lookInAction: a look an action takes while it pages or scrolls, recorded as seen in the action for the replay session.
    private async Task<SessionObservation> LookInActionAsync(
        SettleMode mode,
        string? name,
        Func<SessionObservation, bool>? settledWhen,
        CancellationToken token
    )
    {
        var observation = await _feed.ObserveAsync(mode, name, settledWhen, token).ConfigureAwait(false);
        _accounting.Trace?.ObservedInAction();
        return observation;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    // One page of a scroll to a text: on the re-found list, else on the viewport, which also takes over for good once the
    // list cannot be re-found. What was paged goes into the record, and the list to page next (upstream's page).
    private async Task<((SemanticNode? Node, double? Spans) Paged, ExecutorTarget? Within)> PageAsync(
        ScrollDirection direction,
        ExecutorTarget? list,
        bool continuation,
        CancellationToken token
    )
    {
        var resolved = list is null ? null : ScrollTargetOrLost(list);
        var swipe = new LocatorAction.Swipe(direction, ScrollStep.Distance, ScrollStep.Duration);
        if (resolved is null)
        {
            await _scope
                .Target.SwipeAsync(
                    swipe with
                    {
                        Continuation = continuation,
                    },
                    _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                )
                .ConfigureAwait(false);
            return ((null, null), null);
        }

        await _scope
            .Target.PerformAsync(
                resolved.Node.Ref,
                swipe,
                _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
            )
            .ConfigureAwait(false);
        return ((resolved.Node, SpansOf(resolved.Node, resolved.Observation.Viewport)), list);
    }

    // The list a scroll to a text pages, or null once neither the newest screen nor its old place has it.
    private Resolved? ScrollTargetOrLost(ExecutorTarget list)
    {
        try
        {
            return ScrollTarget.ResolveScrollTarget(_feed, list);
        }
        catch (TestException exception) when (exception.Code == "LOCATOR_NOT_FOUND")
        {
            return null;
        }
    }

    // The share of the viewport a list covered, or null when the engine measured no box or no viewport.
    private static double? SpansOf(SemanticNode? list, TraceViewport? viewport) =>
        list?.Rect is { } box && viewport is not null ? Geometry.ViewportShare(box, viewport) : null;

    // Whether a box lies at least partly inside the viewport; a node without a box counts as shown. Upstream's isInViewport.
    private static bool IsInViewport(BoundingBox? rect, ViewportSize? viewport) =>
        rect is not { } box
        || viewport is null
        || (box.X < viewport.Width && box.Y < viewport.Height && box.X + box.Width > 0 && box.Y + box.Height > 0);

    private static SemanticNode? Single(List<SemanticNode> matches)
    {
        return matches.Count == 1 ? matches[0] : null;
    }

    private void RecordScroll(ScrollDirection direction, SemanticNode? list, TraceViewport? viewport)
    {
        var scroll = list is null ? new RecordedAction { Kind = "scroll" } : Target(list, "scroll", PlacementOf(list));
        scroll.Direction = DirectionName(direction);
        // How much of the screen the list covered decides, on replay, whether a list that cannot be re-found scrolls as the viewport.
        scroll.Spans = SpansOf(list, viewport);
        _typedRun.Clear();
        if (_accounting.ReplayingTrace || _accounting.Trace is null)
        {
            _accounting.Recorder.RecordScroll(scroll);
        }
        else
        {
            _accounting.Trace.Record(scroll, list);
        }
    }

    // The node as the target an action names it by, not yet recorded.
    private RecordedAction Target(SemanticNode node, string kind, Placement placement = default)
    {
        // The action reaches the recorder already described, so the check of a target it cannot replay runs here.
        _accounting.Recorder.Poison(placement.Within, placement.IdScope);
        var described = DescribePlaced(node, placement);
        var action = TraceRecorder.ActionOf(kind, Recorded(described, placement));
        action.Described = described;
        return action;
    }

    // Upstream's recordingTarget and bounded: the descriptor the trace keeps of a node described in its placement.
    private RecordedTarget Recorded(RecordedTarget described, Placement placement) =>
        _accounting.Recorder.Bounded(AgentActions.RecordingTarget(described, placement.IdScope, _scope.Redactor));

    private RecordedTarget DescribePlaced(SemanticNode node, Placement placement) =>
        TraceRecorder.DescribeTarget(
            node,
            _scope.Redactor,
            placement.Within,
            placement.Position,
            placement.TwinsWithoutTestId,
            placement.CountedOnEarlierLook
        );

    // Upstream's placementOf: where a node sat when it was acted on, for the trace. The container it sits in is what tells this row's "Delete"
    // from the next row's when the flow replays; when the description still matches several controls, its position among them lets a replay
    // that finds the same number pick the same one.
    private Placement PlacementOf(SemanticNode node, PreparedObservation observation)
    {
        var within = AgentActions.ContainerKey(node, AgentActions.ParentsOf(observation.Tree), _scope.Redactor);
        var idScope = Relocate.RecordingIdScope(node, within, observation, _scope.Redactor);
        var position = Relocate.DescribePosition(node, within, observation, _scope.Redactor);
        var twinned = Relocate.HasTwinsWithoutTestId(node, within, observation, _scope.Redactor);
        // A count taken on a look an earlier action of the step ran from is marked: that action may have changed the twins.
        var earlier = (position is not null || twinned) && _feed.IsLook(observation, _actedFrom);
        return new Placement(within, position, twinned, earlier, idScope);
    }

    // The screen is the newest one that listed the node, and the node is the one that screen lists under its ref: a look taken since the
    // node was resolved holds new node objects.
    private Placement PlacementOf(SemanticNode node) =>
        _feed.LastSeen(node.Ref.Id) is { } seen ? PlacementOf(seen.Node, seen.Observation) : default;

    // Upstream's commitTargeted: the action is the step's own once it ran, so it is recorded and arms the next look.
    private Task CommitAsync(string kind, SemanticNode node, string? value = null, string? key = null)
    {
        var placement = PlacementOf(node);
        var action = _accounting.Recorder.Prepare(
            kind,
            node,
            value,
            key,
            placement.Within,
            placement.Position,
            placement.TwinsWithoutTestId,
            placement.CountedOnEarlierLook,
            placement.IdScope
        );
        return ArmAndNotifyAsync(RecordWithTrace(action, node), node: node);
    }

    private Task CommitAsync(RecordedAction action) => ArmAndNotifyAsync(RecordWithTrace(action));

    private Task CommitAsync(string kind, PlacedPoint point, TraceViewport viewport) =>
        ArmAndNotifyAsync(RecordWithTrace(_accounting.Recorder.PreparePoint(kind, point, viewport)));

    private Task CommitAsync(string kind, PlacedPoint from, PlacedPoint to, TraceViewport viewport) =>
        ArmAndNotifyAsync(RecordWithTrace(_accounting.Recorder.PrepareDrag(from, to, viewport, kind)));

    // Upstream's commit: a live action goes through the step's cache session (which adds its path, alert digest and row taps), or
    // straight to the recorder when the step has no session or is replaying the entry's own actions.
    private RecordedAction RecordWithTrace(RecordedAction action, SemanticNode? node = null) =>
        _accounting.ReplayingTrace || _accounting.Trace is null
            ? _accounting.Recorder.Record(action)
            : _accounting.Trace.Record(action, node);

    // Upstream's recordTrace for a typed value: one the step read off the screen (its tree, or a screenshot it was shown) or reckoned
    // from the date is this run's data, not the flow's. It is recorded as a gap so replay hands over before it rather than typing a
    // value the app may not issue again. A replay commits through the replay host, so a value a replay types is the recording's own
    // data and stays: an app that kept the last run's value shows it on the first screen, and no model chose it.
    private Task CommitTypedAsync(
        RecordedAction action,
        string value,
        string? inputPurpose = null,
        SemanticNode? node = null
    )
    {
        // A fresh input is recorded by its pointer alone. A press key keeps its key; only a fill or typeText stores the value.
        if (action.Kind is "fill" or "typeText")
        {
            action.Value = action.Param is null ? value : null;
        }

        var index = _accounting.Recorder.RecordedCount;
        if (
            Derived.DerivedReason(
                value,
                _instruction,
                _params,
                _feed.Evidence() with
                {
                    InputPurpose = inputPurpose,
                }
            ) is
            { } derived
        )
        {
            _accounting.Recorder.RecordDerivedGap(derived);
            JoinTyped(index, value);
            return ArmAndNotifyAsync(action, typed: true);
        }

        var recorded = RecordWithTrace(action, node);
        JoinTyped(index, value);
        return ArmAndNotifyAsync(recorded, typed: true);
    }

    // Upstream's keepsTypedRun: whether an action leaves the step's typed run going: a tap or a press of Tab only moves focus to the next
    // field, the way a code is typed one box at a time. Every other action ends the run.
    private static bool KeepsTypedRun(RecordedAction action) =>
        action.Kind is "tap" or "tapAt" || (action.Kind is "press" or "pressKey" && action.Key == "Tab");

    // Upstream's joinTyped: adds a typed value to the run and judges it joined with the values typed before it: every run of two or more
    // that ends at it, longest first. A code split three and three, or one digit per box, is no word of the screen in any one piece; once a
    // join is the whole of what a node said, or a data-shaped word a node showed, the recording becomes a gap from that join's first
    // piece. The run goes on, so a longer join, the whole code after its first pieces matched a "30" or a "6-digit" on the page, moves
    // the gap back to its own first piece.
    private void JoinTyped(int index, string value)
    {
        _typedRun.Add((index, value));
        if (_typedRun.Count > MaxTypedRun)
        {
            _typedRun.RemoveAt(0);
        }

        for (var start = 0; start < _typedRun.Count - 1; start++)
        {
            var joined = string.Concat(_typedRun.Skip(start).Select(typed => typed.Value));
            if (Derived.DerivedJoinReason(joined, _instruction, _params, _feed.Evidence()) is not { } reason)
            {
                continue;
            }

            _accounting.Recorder.GapFrom(_typedRun[start].Index, reason);
            return;
        }
    }

    // A recorded action arms the next look, then goes to the test's hook. Upstream's recordTrace ends the typed run on any action that is
    // not a typed value, a tap, or a Tab press.
    private Task ArmAndNotifyAsync(RecordedAction recorded, bool typed = false, SemanticNode? node = null)
    {
        if (!typed && !KeepsTypedRun(recorded))
        {
            _typedRun.Clear();
        }

        _committed = recorded;
        // A scroll to a text that only paged has read the screen it left: nothing is left to change, and no screen was acted from.
        if (recorded.Kind != "scrollUntil" || _scope.Target.Verbs.Contains("scrollTo"))
        {
            _actedFrom = _feed.Latest;
            ArmAfter(recorded, node, _accounting.ReplayingTrace);
        }
        else if (recorded.Screens > 0)
        {
            _actedFrom = null;
        }

        return NotifyAsync(recorded, ActionSource.Model);
    }

    /// <summary>
    /// Upstream's <c>armAfter</c>: arms the change wait the committed action's settle policy asks for, against the newest
    /// observation's shape, so the next settled look reads the screen after the effect rather than before. An action whose
    /// effect the tree cannot show, or shows at once (<see cref="SettlePolicy.ChangeWaitAfter"/>), arms nothing. The newest
    /// observation is the one the action was resolved against. Only an isolated replayed switch between known tabs can be
    /// confirmed by tab metadata alone: a prior action such as a tap that opened a popup may still be updating the page we
    /// return to. A replayed keyboard dismissal that was hidden before and stays hidden across the first two stable
    /// captures ends its wait early too; when a keyboard actually closes, the next tap target can still be moving.
    /// </summary>
    internal void ArmAfter(RecordedAction action, SemanticNode? node = null, bool? replaying = null)
    {
        if (action.Kind == "scrollUntil" && !_scope.Target.Verbs.Contains("scrollTo"))
        {
            return;
        }

        _feed.MarkActing();
        var isReplaying = replaying ?? _accounting.ReplayingTrace;
        if (SettlePolicy.ChangeWaitAfter(action, node, isReplaying) is not { } wait)
        {
            return;
        }

        var before = _feed.LatestLook;
        ConfirmsChange<SessionObservation>? confirmsChange = null;
        if (
            isReplaying
            && action.Kind == "switchTab"
            && before is not null
            && AgentObservation.TabsOf(before) is { } tabs
            && tabs.Active != action.Tab + 1
        )
        {
            var count = tabs.Count;
            bool OnTab(SessionObservation seen) =>
                AgentObservation.TabsOf(seen) is { } seenTabs
                && seenTabs.Active == action.Tab + 1
                && seenTabs.Count == count;
            confirmsChange = (previous, current, _) => OnTab(previous) && OnTab(current);
        }
        else if (isReplaying && action.Kind == "dismissKeyboard" && KeyboardIsHidden(before))
        {
            confirmsChange = (previous, current, firstPair) =>
                firstPair && KeyboardIsHidden(previous) && KeyboardIsHidden(current);
        }

        _feed.ArmChange(wait, confirmsChange);
    }

    // Upstream's keyboardIsHidden: a semantic capture that measured the keyboard hidden, is complete, and is not transitional.
    // Upstream checks the prepared capture, whose truncated flag includes the observation byte-budget cut; the port settles raw
    // looks, so it reads the prepared capture the feed keeps for the look.
    private bool KeyboardIsHidden(SessionObservation? seen) =>
        seen is not null
        && string.Equals(seen.Kind, "semantic", StringComparison.Ordinal)
        && seen.KeyboardVisible == false
        && !_feed.PreparedOf(seen).Truncated
        && !AgentObservation.IsTransitional(seen);

    /// <summary>
    /// Upstream's <c>notify</c>: hands one completed action to the test's <c>OnAction</c> hook once the screen it left settles as
    /// the action's policy asks, so what the hook captures is the action's effect. The action already happened, so a failure
    /// from here on, the settle's or the hook's, hard-stops the step instead of reaching the executor as a failed action to
    /// retry, or the replay as a divergence.
    /// </summary>
    internal Task NotifyAsync(RecordedAction action, ActionSource source) =>
        NotifyAsync(SettlePolicy.For(action).Look, (index, redact) =>
            AgentActions.EventOf(action, index, redact(SummaryOf(action)), source)
        );

    // The recorded summary: upstream's describeAction is the one owner of the prose, so the event, the phase detail, the trace
    // and the hand-off notice never drift. An action not recorded yet (a derived gap) is described the same way.
    private string SummaryOf(RecordedAction action) =>
        action.Summary ?? AgentActions.DescribeAction(action, _scope.Redactor);

    /// <summary>A mutating project tool that ran: the hook reads it as <c>tool:name</c>.</summary>
    internal Task NotifyToolAsync(string name) =>
        NotifyAsync(SettlePolicy.For(new RecordedAction { Kind = "tool" }).Look, (index, redact) =>
            new ActionEvent(index, ActionNames.ProjectToolEventPrefix + name, redact("ran " + name), ActionSource.Model)
        );

    private async Task NotifyAsync(SettleMode look, Func<int, Func<string, string>, ActionEvent> build)
    {
        if (_onAction is not { } hook || _accounting.Closed)
        {
            return;
        }

        await InvokeHookAsync("onAction", async () =>
            {
                await _feed.ObserveAsync(look, _accounting.Token).ConfigureAwait(false);
                _accounting.Trace?.ObservedAfterAction();
                await hook(build(_accounting.Used, _scope.Redactor.Redact))
                    .WaitAsync(_accounting.Token)
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
    }

    // Upstream's runTool: a mutating project tool runs `before`, then ends the step's typed run.
    internal async Task BeforeToolAsync()
    {
        await BeforeAsync().ConfigureAwait(false);
        _typedRun.Clear();
    }

    /// <summary>
    /// Upstream's <c>runTool</c>: records project tools through the same budget and operation queue as grammar actions. A call that names its
    /// <paramref name="replay"/> (a read-only tool a replay may run again) is recorded as a replayable <c>callTool</c> when a replay can find the
    /// step's tools (<see cref="StepAccounting.ReplaysTool"/>), the input as stored passes <see cref="ToolReplay.Replayable"/>, it overlaps no other
    /// action or tool call, and JSON can hold its output with no secret in it, recorded as JSON writes and reads it back. Any other call, and one that
    /// throws, is a replay-ending <c>tool</c> gap, and so is one whose input holds a value that is this run's data (<see cref="DerivedInput"/>), with the
    /// rule that said so. The checks run only while the step records. A trace replay records the calls it runs itself, the one whose output changed and
    /// ended the replay included.
    /// </summary>
    internal Task<T> RunToolAsync<T>(string name, bool mutates, ToolReplay? replay, Func<Task<T>> body)
    {
        async Task<T> Run()
        {
            _accounting.Checkpoint();
            if (_accounting.Closed)
            {
                throw new AgentException("CANCELLED", "the step has ended");
            }

            if (mutates)
            {
                AssertAllowed("tool");
                _accounting.Reserve();
                await BeforeToolAsync().ConfigureAwait(false);
                AssertAllowed("tool");
                _typedRun.Clear();
            }

            var tracing = !_accounting.ReplayingTrace && _accounting.TraceRecording;
            var redact = _scope.Redactor.Redact;
            // Queued before anything awaits, so its place is the order the calls started in.
            var queued = mutates ? null : new QueuedToolCall(name, tracing);
            if (queued is not null)
            {
                lock (_toolCalls)
                {
                    _toolCalls.Add(queued);
                }
            }

            // `_typedRun` stays intact for read-only calls so a split code typed before and after one still moves the gap back to its first piece.
            RecordedAction? gap = null;
            if (mutates)
            {
                CutToolCalls();
                // A mutating call is a gap whether the step records or not: the next look is armed from it.
                gap = _accounting.RecordGap(name);
            }

            var replayable =
                !mutates && tracing && replay is not null && _accounting.ReplaysTool?.Invoke(name) == true
                    ? replay
                    : null;
            CompletedToolCall? completed = null;
            try
            {
                JsonNode? input = null;
                if (replayable is not null)
                {
                    // Taken before the body runs: the tool may change the object it was handed.
                    var snapshot = ToolCall.SanitizeToolInput(replayable.Input, redact);
                    var derived = snapshot is null ? null : DerivedInput(snapshot);
                    if (queued is not null && derived is not null)
                    {
                        queued.Derived = derived;
                    }

                    // The schema checks the input as stored, which the replay feeds it.
                    if (
                        snapshot is not null
                        && derived is null
                        && await replayable.Replayable(snapshot).ConfigureAwait(false)
                    )
                    {
                        input = snapshot;
                    }
                }

                // A read that starts beside an action says nothing of their order: a gap. An action that starts beside a read records the read
                // as a gap when it starts (CutToolCalls).
                var overlapped = Volatile.Read(ref _actionsRunning) > 0;
                T value;
                if (mutates)
                {
                    try
                    {
                        value = await InFlightAsync(body).ConfigureAwait(false);
                    }
                    finally
                    {
                        ArmAfter(gap!, replaying: _accounting.ReplayingTrace);
                    }
                }
                else
                {
                    value = await body().ConfigureAwait(false);
                }

                if (input is not null && !overlapped)
                {
                    if (TryJson(value, out var json))
                    {
                        var output = ToolCall.PlainToolOutput(json, redact, out var stored);
                        if (stored)
                        {
                            completed = new CompletedToolCall(name, input, output);
                        }
                    }
                }

                if (mutates)
                {
                    await NotifyToolAsync(name).ConfigureAwait(false);
                }

                return value;
            }
            finally
            {
                // Recorded once it ends, a throw included. A read-only call is no repair after an end-mismatch, even as a gap.
                if (queued is not null)
                {
                    lock (_toolCalls)
                    {
                        queued.Ended = true;
                        queued.Completed = completed;
                    }

                    RecordToolCalls();
                }
            }
        }

        return mutates ? _accounting.Queue.RunAsync(Run) : Run();
    }

    // A tool result as the JSON a recording stores; false for one JSON cannot write (the call is a gap).
    private static bool TryJson<T>(T value, out JsonNode? json)
    {
        try
        {
            json = value switch
            {
                null => null,
                JsonNode node => node,
                string text => JsonValue.Create(text),
                _ => JsonSerializer.SerializeToNode(value),
            };
            return true;
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException or InvalidOperationException)
        {
            json = null;
            return false;
        }
    }

    /// <summary>Records the queued read-only tool calls that have ended, up to the first still running (upstream's <c>recordToolCalls</c>).</summary>
    private void RecordToolCalls()
    {
        // The dequeue and the commit share the lock, so two calls that end together record in the order they started.
        lock (_toolCalls)
        {
            while (_toolCalls.Count > 0 && _toolCalls[0].Ended)
            {
                var head = _toolCalls[0];
                _toolCalls.RemoveAt(0);
                if (head.Tracing)
                {
                    _accounting.RecordToolCall(head.Name, head.Completed, head.Derived);
                }
            }
        }
    }

    /// <summary>
    /// Upstream's <c>cutToolCalls</c>: settles the queue before an action or a mutating tool starts, and as the step ends. The calls that ended
    /// are recorded, and the first still running is recorded as the gap it will be, since it runs beside this action or past the verdict. The
    /// rest come after that gap and never replay, but each is still noted as a gap, which decides whether the entry is kept after a replayed call of
    /// the same tool threw.
    /// </summary>
    internal void CutToolCalls()
    {
        lock (_toolCalls)
        {
            RecordToolCalls();
            foreach (var call in _toolCalls.Where(call => call.Tracing))
            {
                _accounting.RecordToolCall(call.Name, null, call.Derived);
            }

            _toolCalls.Clear();
        }
    }

    // Upstream's inFlight: runs one grammar action or mutating tool call, which settles the read-only calls running beside it first.
    private async Task<T> InFlightAsync<T>(Func<Task<T>> body)
    {
        CutToolCalls();
        Interlocked.Increment(ref _actionsRunning);
        try
        {
            return await body().ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _actionsRunning);
        }
    }

    private async Task InFlightAsync(Func<Task> body) =>
        await InFlightAsync(async () =>
            {
                await body().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);

    /// <summary>
    /// Upstream's <c>derivedInput</c>: the rule that makes a read-only tool's input this run's data, judged on each string and number in it, not its
    /// keys (the tool's own field names), as a typed value is (<see cref="Derived.DerivedReason"/>): one read off the screen, a screenshot, or the
    /// date would replay last run's. A value the instruction or the params spell out, <c>unique()</c> ones included, replays, and so does a bare
    /// integer under <see cref="SmallInputNumber"/>: a page, a limit, or a count is the model's own choice, and a "1" on screen says nothing of where it came from.
    /// </summary>
    private DerivedReason? DerivedInput(JsonNode input)
    {
        var evidence = _feed.Evidence();
        foreach (var word in ToolCall.JsonWords(input, keys: false))
        {
            if (word.Integer is { } whole && whole > -SmallInputNumber && whole < SmallInputNumber)
            {
                continue;
            }

            if (Derived.DerivedReason(word.Text, _instruction, _params, evidence) is { } reason)
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>A read-only tool call waiting for its place in the recording, which is the order the calls started in, not the order they ended in (upstream's <c>QueuedToolCall</c>).</summary>
    private sealed class QueuedToolCall(string name, bool tracing)
    {
        public string Name { get; } = name;

        public bool Tracing { get; } = tracing;

        public DerivedReason? Derived { get; set; }

        public bool Ended { get; set; }

        public CompletedToolCall? Completed { get; set; }
    }

    /// <summary>
    /// Upstream's <c>before</c>: hands the action about to run to the test's <c>OnBeforeAction</c> hook. The action's slot is already
    /// taken, so its <see cref="BeforeActionEvent.Index"/> is the one its <c>OnAction</c> event carries. It does not wait for the
    /// screen to settle. <paramref name="source"/> is <see cref="ActionSource.Replay"/> for an action the cache replays (upstream reads
    /// <c>accounting.replayingTrace</c>).
    /// </summary>
    internal async Task BeforeAsync(ActionSource source = ActionSource.Model)
    {
        if (_onBeforeAction is not { } hook || _accounting.Closed)
        {
            return;
        }

        await InvokeHookAsync("onBeforeAction", async () =>
            {
                await hook(new BeforeActionEvent(_accounting.Used, source))
                    .WaitAsync(_accounting.Token)
                    .ConfigureAwait(false);
                _accounting.Checkpoint();
            })
            .ConfigureAwait(false);
    }

    // Upstream's invokeHook: an observer's failure stops the step, never becoming an executor retry or a replay hand-off.
    private async Task InvokeHookAsync(string name, Func<Task> body)
    {
        try
        {
            await body().ConfigureAwait(false);
        }
        catch (Exception cause)
            when (!ReferenceEquals(cause, _accounting.HardStop) && !_accounting.Token.IsCancellationRequested)
        {
            // A nested step's own budget or deadline is not this step's: the runtime vouches only for the stops it recorded itself.
            var code =
                cause is E2EException { Code: var named }
                && StepExecutors.AgentCodes.Contains(named)
                && !StepExecutors.RuntimeCodes.Contains(named)
                    ? named
                    : "ACTION_FAILED";
            throw _accounting.Fatalize(
                new AgentException(
                    code,
                    _accounting.Api + " " + name + " failed: " + _scope.Redactor.Redact(cause.Message),
                    cause
                )
                {
                    FromActionHook = true,
                }
            );
        }
    }

    /// <summary>
    /// Upstream's <c>targeted</c> loop: performs one action on a node. A node the engine reports stale is found again
    /// by its description in a fresh look (<see cref="ObservationFeed.Relocate"/>) and the action retried,
    /// <see cref="ErrorSerializer.MaxStaleRelocations"/> times: a list that remounts its rows between the look and the action keeps the
    /// control on screen under a dead ref. A description that matches nothing, or several nodes, fails the action.
    /// Returns the node the action reached, which is what the trace records.
    /// </summary>
    private Task<SemanticNode> TargetedAsync(
        SemanticNode node,
        LocatorAction action,
        CancellationToken token,
        ExecutorTarget? target = null
    ) =>
        TargetedAsync(
            node,
            token,
            (found, _, _) =>
                _scope.Target.PerformAsync(
                    found.Ref,
                    action,
                    _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                ),
            target
        );

    // The loop with the action built per attempt, which gets the node, the screen it was found on and the attempt's number: a drag reads
    // its destination anew after a relocation and a scroll measures the list on the screen it moved.
    internal async Task<SemanticNode> TargetedAsync(
        SemanticNode node,
        CancellationToken token,
        Func<SemanticNode, PreparedObservation, int, Task> perform,
        ExecutorTarget? target = null
    )
    {
        var observation = _feed.LastSeen(node.Ref.Id)?.Observation ?? RequireLatest();
        var sawSemanticTwins = false;
        var sawGlobalAmbiguity = false;
        // Any testId seen on a different node during this action cannot later authorize a cross-container strict match.
        var otherNodeTestIds = new HashSet<string>(StringComparer.Ordinal);
        for (var relocations = 0; ; relocations++)
        {
            var placement = PlacementOf(node, observation);
            sawSemanticTwins =
                sawSemanticTwins
                || placement.TwinsWithoutTestId
                || Relocate.HasTwinsWithoutTestId(node, null, observation, _scope.Redactor);
            foreach (var candidate in observation.Nodes.Values)
            {
                if (candidate.Ref.Id == node.Ref.Id || candidate.TestId is null)
                {
                    continue;
                }

                var testId = TraceRecorder.DescribeTarget(candidate, _scope.Redactor).TestId;
                if (testId is not null)
                {
                    otherNodeTestIds.Add(testId);
                }
            }

            var described = TraceRecorder.DescribeTarget(node, _scope.Redactor);
            if (
                (Relocate.NamesAnything(described) || described.Selector is not null)
                && described.TestId is null
                && !(
                    Relocate.RelocateDescriptor(described, observation, _scope.Redactor) is RelocationResult.Found
                    && Relocate.MatchedTierRank(described, observation, _scope.Redactor) == 0
                )
            )
            {
                sawGlobalAmbiguity = true;
            }

            var targetTestId = described.TestId;
            try
            {
                await perform(node, observation, relocations).ConfigureAwait(false);
                return node;
            }
            catch (EngineException ex) when (ex is { Code: EngineErrorCodes.NodeStale, Retryable: true })
            {
                var retryPlacement = sawSemanticTwins ? placement with { TwinsWithoutTestId = true } : placement;
                var allowGlobalStrict = targetTestId is null
                    ? !sawGlobalAmbiguity
                    : !otherNodeTestIds.Contains(targetTestId);
                var relocated =
                    relocations < ErrorSerializer.MaxStaleRelocations
                        ? await _feed
                            .Relocate(
                                node,
                                target,
                                observation,
                                _scope.Redactor,
                                token,
                                retryPlacement,
                                allowGlobalStrict
                            )
                            .ConfigureAwait(false)
                        : null;
                if (relocated is null)
                {
                    throw new TestException(
                        "LOCATOR_NOT_FOUND",
                        "The target node left the screen before the action reached it.",
                        ex
                    );
                }

                node = relocated.Node;
                observation = relocated.Observation;
                _accounting.Trace?.BeforeDispatch();
            }
        }
    }
}
