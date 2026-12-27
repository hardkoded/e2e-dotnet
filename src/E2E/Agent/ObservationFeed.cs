// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;
using RelocateRules = E2E.Relocate;

namespace E2E;

/// <summary>
/// One step's looks at the screen. It remembers the newest observation, which an action is resolved against, and the
/// change wait the newest committed action armed, kept until the next settled look has waited for the screen to leave
/// the shape the action was resolved against. Without it, the look after a tap on a link reads the old page, stable and
/// wrong, and a replay acts on a form mid-update.
/// </summary>
internal sealed class ObservationFeed(ITargetSession target, TimeProvider time)
{
    // The newest look prepared (upstream's feed keeps each capture prepared; the port keeps the raw look the engine reads and prepares it
    // here), which the same look reuses while the redactor it was prepared under is the attempt's current one.
    private Prepared? _prepared;

    private sealed record Prepared(
        SessionObservation Observation,
        bool Pixels,
        Redactor Redactor,
        PreparedObservation Value
    );

    // Upstream's MAX_RECENT_OBSERVATIONS: how many of the step's newest semantic observations an id is resolved against.
    private const int MaxRecentObservations = 8;

    // Upstream's `recent`: the step's newest prepared observations, oldest first; what an id the newest screen no longer carries is looked up in.
    private readonly List<PastScreen> _recent = [];

    // What the engine's look the feed read was prepared as (upstream keeps each capture prepared; the port's engine hands back the raw look, so the feed pairs them).
    private readonly ConditionalWeakTable<SessionObservation, Prepared> _preparedByLook = new();

    // The newest raw look, whose shape the next change wait is armed against (upstream's changeShapeOf reads the prepared capture).
    private SessionObservation? _latestLook;

    /// <summary>
    /// The newest raw look, which the change wait's shape is read from (upstream's <c>ObservationFeed.latest</c> is the prepared
    /// capture; the port settles raw looks, so this is its raw counterpart).
    /// </summary>
    internal SessionObservation? LatestLook => _latestLook;
    private PendingChange<SessionObservation>? _pending;

    /// <summary>How far each look of the step settled, in order.</summary>
    public List<SettleMode> Looks { get; } = [];

    /// <summary>Whether any semantic observation in this step stopped at a capture or byte limit.</summary>
    private bool _observationTruncated;

    // True once pixels this feed cleared were handed to the executor as model input, and why requested pixels were not, when they were not.
    private bool _pixelsSent;
    private VisionDegradation? _visionDegraded;

    // A trace may only describe a step observed with semantic evidence throughout (upstream's `semanticHistory`).
    private bool _semanticHistory = true;

    /// <summary>The size in bytes of the largest screenshot handed to the executor in this step (upstream's <c>metrics.pixelBytes</c>); null when none was.</summary>
    public int? PixelBytes { get; private set; }

    /// <summary>A trace may only describe a step observed with semantic evidence throughout (upstream's <c>traceEligible</c>).</summary>
    public bool TraceEligible => _semanticHistory;

    /// <summary>True once a screenshot went to the model in this step; text drawn in it is not in the listing (upstream's <c>pixelsShown</c>).</summary>
    public bool PixelsShown => _pixelsSent;

    // Strings the screens of a step showed, kept for telling a typed value read off the screen from one the model composed
    // (Derived): one per node, the oldest dropped first past this many (upstream's MAX_SHOWN_TEXTS).
    private const int MaxShownTexts = 4_096;

    // A container label that encodes list position ("1", "#2", "1st", "Rank 2", "Row 1") rather than record identity (upstream's POSITIONAL_CONTAINER_KEY).
    private static readonly Regex PositionalContainerKey = new(
        @"\A(?:(?:rank|row|line|pos(?:ition)?|no\.?)\s+)?#?[0-9]+(?:st|nd|rd|th)?[.)]?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2)
    );

    // Whether any screen in this step listed a field marked as taking a one-time code (upstream's `oneTimeCodeSeen`).
    private bool _oneTimeCodeSeen;

    /// <summary>
    /// True once a screen in this step listed a field marked as taking a one-time code (<c>autocomplete="one-time-code"</c>). Focused typing
    /// names no field, so a value it types in such a step may be that code (upstream's <c>oneTimeCodeShown</c>).
    /// </summary>
    public bool OneTimeCodeShown => _oneTimeCodeSeen;

    // What the step's screens have shown, one string per node, oldest first (upstream's `shown`).
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);
    private readonly Queue<string> _shownOrder = new();

    /// <summary>What the step's screens have shown so far, one string per node; what a typed value is checked against (upstream's <c>shownText</c>).</summary>
    public IReadOnlyCollection<string> ShownText()
    {
        lock (_shown)
        {
            return [.. _shown];
        }
    }

    /// <summary>What a typed value is judged against (upstream's <c>evidence</c>, <c>derived.ts</c>): the step's screens, and whether pixels were shown.</summary>
    public StepEvidence Evidence()
    {
        lock (_shown)
        {
            return new([.. _shown], _pixelsSent);
        }
    }

    // Upstream's noteShown on a look read as the feed prepares it.
    internal void NoteShown(SessionObservation observation, bool pixels = false)
    {
        if (!observation.IsPixelsOnly())
        {
            NoteShown(Prepare(observation, pixels));
        }
    }

    // Upstream's noteShown: remembers what a screen displayed, the name and text of every node but those that echo input (an editable
    // field, whose name is its value or its placeholder example; any node carrying a value) and the wrappers that restate a field,
    // which some platforms name after the field they hold.
    // The text is the prepared (redacted) capture's, as upstream keeps it.
    private void NoteShown(PreparedObservation observation)
    {
        // A read-only tool call reads the set beside an action that publishes a screen, so the set changes under one lock.
        lock (_shown)
        {
            NoteShownLocked(observation);
        }
    }

    private void NoteShownLocked(PreparedObservation observation)
    {
        foreach (var node in observation.Nodes.Values)
        {
            // Checked before the skip below: the field that takes the code is itself an input.
            if (node.InputPurpose == "one-time-code")
            {
                _oneTimeCodeSeen = true;
            }

            if (EchoesInput(node) || (node.Children ?? []).Any(EchoesInput))
            {
                continue;
            }

            foreach (var text in new[] { node.Name, node.Text })
            {
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                if (_shown.Add(text))
                {
                    _shownOrder.Enqueue(text);
                }
            }
        }

        while (_shown.Count > MaxShownTexts)
        {
            _shown.Remove(_shownOrder.Dequeue());
        }
    }

    // Upstream's echoesInput: a node whose name or text is what was put into it, not what the screen says.
    private static bool EchoesInput(SemanticNode node) => Roles.TakesText(node) || node.Value is not null;

    /// <summary>The step's observation and pixel record for the report (upstream's <c>reportDetails</c>).</summary>
    public StepAgentDetails ReportDetails() =>
        new()
        {
            ObservationTruncated = _observationTruncated ? true : null,
            VisionInput = _pixelsSent ? true : null,
            VisionDegraded = _visionDegraded,
        };

    /// <summary>
    /// The limits the step's observations are cut under, upstream's <c>ObservationFeedOptions</c>. Null for a feed that cuts nothing,
    /// such as a judgment's.
    /// </summary>
    public ObservationFeedOptions? Options { get; init; }

    /// <summary>The newest observation of the step as the agent reads it, redacted and indexed, if any was captured (upstream's <c>latest</c>).</summary>
    public PreparedObservation? Latest { get; private set; }

    /// <summary>
    /// The screen the step's first committed action was resolved against. A screen still loading when the step began
    /// can hold still long enough to pass a held-still look, so the step's delta is read from here: the page load
    /// before it is not the step's effect.
    /// </summary>
    public PreparedObservation? FirstActedOn { get; private set; }

    /// <summary>
    /// One look, settled as far as <paramref name="mode"/> asks. A raw look reads the screen as it is. A settled look
    /// consumes the pending change: it waits for the screen to leave the pre-action shape once, so later looks read the
    /// screen as it is; held still, it then proves the new shape holds for a beat.
    /// </summary>
    public Task<SessionObservation> ObserveAsync(SettleMode mode, CancellationToken token) =>
        ObserveAsync(mode, null, token);

    // Upstream's `opening`: the cache probe's look before any action, which the executor's first observe reuses while it is still the newest.
    private SessionObservation? _opening;

    /// <summary>
    /// Upstream's <c>probe</c>: <see cref="ObserveAsync(SettleMode, CancellationToken)"/> for the cache's look at the screen. Before the step's
    /// first action it becomes the opening look, which the executor's first <see cref="ObserveAsync(ExecutorObserveOptions?, CancellationToken)"/>
    /// reuses when it asks for no pixels the look did not take, so the engine is not asked again.
    /// </summary>
    public async Task<SessionObservation> ProbeAsync(
        SettleMode mode,
        CancellationToken token,
        ISettleClock? clock = null
    )
    {
        // Cache probes swallow non-hard-stop errors as cache misses, so a pending session error is kept for the step itself (diagnostic).
        var observation = await ObserveAsync(mode, null, false, null, token, diagnostic: true, clock)
            .ConfigureAwait(false);
        if (Accounting?.ActionsUsed() is null or 0)
        {
            _opening = observation;
        }

        return observation;
    }

    /// <summary>
    /// <see cref="ObserveAsync(SettleMode, CancellationToken)"/> as one recorded <c>observation</c> event of the running step, which
    /// <paramref name="name"/> tells apart when the look is not the step's own (<c>relocate</c>, <c>page</c>), and which books the
    /// observation's size.
    /// </summary>
    public Task<SessionObservation> ObserveAsync(SettleMode mode, string? name, CancellationToken token) =>
        ObserveAsync(mode, name, false, null, token);

    /// <summary>
    /// Upstream's <c>look(mode, settledWhen)</c>: <see cref="ObserveAsync(SettleMode, string?, CancellationToken)"/> where a
    /// held-still look the caller can already vouch for (<paramref name="settledWhen"/>) returns that capture without the
    /// proof that it holds still.
    /// </summary>
    public Task<SessionObservation> ObserveAsync(
        SettleMode mode,
        string? name,
        Func<SessionObservation, bool>? settledWhen,
        CancellationToken token
    ) => ObserveAsync(mode, name, false, settledWhen, token);

    // Whether the look asks for pixels is this look's own, so a concurrent look books its size by its own ask. Pixels reserve part
    // of the token ceiling the tree is cut under.
    private Task<SessionObservation> ObserveAsync(
        SettleMode mode,
        string? name,
        bool pixels,
        Func<SessionObservation, bool>? settledWhen,
        CancellationToken token,
        bool diagnostic = false,
        ISettleClock? clock = null
    ) =>
        Phases.InstrumentPhaseAsync(
            new PhaseHost(Scope?.Steps, Scope?.Debug ?? DebugTrace.Off, Scope is null ? null : Scope.Redactor.Redact),
            new PhaseSpec(StepEventKind.Observation, Phases.Observe, name),
            () => LookAsync(mode, pixels, settledWhen, token, diagnostic, clock),
            observation => Book(observation, pixels)
        );

    /// <summary>The size in bytes of the largest observation the step read, as a model reads it (upstream's <c>metrics.observationBytes</c>).</summary>
    public int MaxObservationBytes { get; private set; }

    // What an observation event tells (upstream's observationDetail): the nodes read, and the bytes of the text a model reads.
    private PhaseDetail Book(SessionObservation observation, bool pixels)
    {
        var count = LocatorResolver.Walk(observation.Roots()).Count();
        if (Scope is not { } scope)
        {
            return new PhaseDetail(count);
        }

        var bytes = observation.IsPixelsOnly()
            ? System.Text.Encoding.UTF8.GetByteCount(UnavailableTreeMarker)
            : Prepare(observation, pixels).Bytes;
        MaxObservationBytes = Math.Max(MaxObservationBytes, bytes);
        return new PhaseDetail(count, bytes);
    }

    // The engine's look, shown to the attempt's trace when the feed belongs to an attempt.
    // A settled look takes several; a truncated one among them marks the step even when the last one is whole.
    private async Task<SessionObservation> SeeAsync(
        bool pixels,
        CancellationToken token,
        bool diagnostic = false,
        ISettleClock? clock = null
    )
    {
        // Retried at the engine while it reports a race, the step's clock checked each time it fails (upstream's retryingObserve).
        SessionObservation observation;
        using var linked = clock is null ? null : CancellationTokenSource.CreateLinkedTokenSource(token, clock.Signal);
        var signal = linked?.Token ?? token;
        var timeout = clock is null ? (TimeSpan?)null : TimeSpan.FromMilliseconds(clock.RemainingMs());
        if (timeout <= TimeSpan.Zero)
        {
            throw new EngineException(EngineErrorCodes.OperationTimeout, "replay capture timed out", retryable: false);
        }

        try
        {
            observation = await Phases
                .RetryingObserveAsync(
                    () =>
                        Scope is { } scope
                            ? scope.Target.ObserveAsync(
                                scope.AgentOperation(signal) with
                                {
                                    Diagnostic = diagnostic,
                                    Timeout =
                                        timeout is { } limited && limited < scope.ActionTimeout
                                            ? limited
                                            : scope.ActionTimeout,
                                },
                                pixels ? new ObserveOptions { PixelFallback = PixelsAllowed, Pixels = true }
                                    : PixelsAllowed ? PixelFallbackLook
                                    : SemanticOnlyLook
                            )
                            : target.ObserveAsync(
                                OperationContext.Agent with
                                {
                                    Signal = signal,
                                    Diagnostic = diagnostic,
                                    Timeout =
                                        timeout is { } own && own < E2EDefaults.ActionTimeout
                                            ? own
                                            : E2EDefaults.ActionTimeout,
                                }
                            ),
                    cause => Accounting?.Checkpoint(cause),
                    signal
                )
                .ConfigureAwait(false);
        }
        catch (TestException ex)
            when (!PixelsAllowed
                && ex.Code == "UNSUPPORTED_CAPABILITY"
                && ex.Message.StartsWith(
                    "unavailable semantics require permitted fallback pixels",
                    StringComparison.Ordinal
                )
            )
        {
            // A step that asked for the tree alone has no use for pixels the engine answers a screen without a tree with.
            throw SemanticOnlyDenied(ex);
        }

        Urls.CheckObservedLocation(observation.Location, Scope?.BaseUrl);
        if (!PixelsAllowed && observation.IsPixelsOnly())
        {
            throw SemanticOnlyDenied();
        }
        if (observation.Truncated)
        {
            _observationTruncated = true;
            // A truncated capture cannot describe or prove a step's end state, so no replay is eligible after it.
            _semanticHistory = false;
        }

        if (observation.IsPixelsOnly())
        {
            // No node of an earlier look names anything now, and a recording cannot describe a step that saw only pixels.
            _semanticHistory = false;
            _recent.Clear();
        }

        return observation;
    }

    // The agent lets the engine answer a screen it cannot read with pixels alone (upstream's `pixelFallback: true`).
    private static readonly ObserveOptions PixelFallbackLook = new() { PixelFallback = true };

    // A screen with no tree cannot be answered with pixels to a step limited to semantic evidence. Upstream's tests name POLICY_DENIED for it.
    private static TestException SemanticOnlyDenied(Exception? cause = null) =>
        cause is null
            ? new(
                "POLICY_DENIED",
                "semantic capture is unavailable and this step is limited to semantic evidence, so no screenshot can replace it"
            )
            : new(
                "POLICY_DENIED",
                "semantic capture is unavailable and this step is limited to semantic evidence, so no screenshot can replace it",
                cause
            );

    // A step limited to semantic evidence asks the engine for the tree alone (upstream's `pixelFallback: this.options.pixelsAllowed`).
    private static readonly ObserveOptions SemanticOnlyLook = new() { PixelFallback = false };

    // False when the step asked for semantic evidence only (upstream's options.pixelsAllowed). A feed with no limits allows pixels.
    private bool PixelsAllowed => Options?.PixelsAllowed ?? true;

    private async Task<SessionObservation> LookAsync(
        SettleMode mode,
        bool pixels,
        Func<SessionObservation, bool>? settledWhen,
        CancellationToken token,
        bool diagnostic = false,
        ISettleClock? clock = null
    )
    {
        Looks.Add(mode);
        SessionObservation observation;
        if (mode == SettleMode.Raw)
        {
            observation = await SeeAsync(pixels, token, diagnostic, clock).ConfigureAwait(false);
        }
        else
        {
            var changedFrom = _pending;
            _pending = null;
            observation = await AgentObservation
                .SettleAsync(
                    capture => SeeAsync(pixels, capture, diagnostic, clock),
                    AgentObservation.SettleShape,
                    new SettleOptions<SessionObservation>
                    {
                        ChangedFrom = changedFrom,
                        Transitional = AgentObservation.IsTransitional,
                        StableWait = mode == SettleMode.HeldStill ? SettlePolicy.HeldStill : TimeSpan.Zero,
                        SettledWhen = mode == SettleMode.HeldStill ? settledWhen : null,
                    },
                    time,
                    token
                )
                .ConfigureAwait(false);
        }

        Publish(observation, pixels);
        return observation;
    }

    // Upstream's publish: makes an observation the newest, remembers it among the recent ones, and notes what it shows. A screen with no
    // tree empties the recent ones, since no node of an earlier look names anything now.
    private void Publish(SessionObservation observation, bool pixels)
    {
        _latestLook = observation;
        if (observation.IsPixelsOnly())
        {
            _recent.Clear();
            Latest = PixelsOnly(observation);
            return;
        }

        var prepared = Prepare(observation, pixels);
        _preparedByLook.AddOrUpdate(observation, _prepared!);
        _recent.Add(new PastScreen(prepared));
        if (_recent.Count > MaxRecentObservations)
        {
            _recent.RemoveAt(0);
        }

        Latest = prepared;
        NoteShown(prepared);
    }

    // A screen with no tree, as the feed keeps it: the marker the model reads and where it was; its pixels are the executor's business.
    private PreparedObservation PixelsOnly(SessionObservation observation)
    {
        var redactor = Scope?.Redactor ?? Redactor.None;
        return new PreparedObservation
        {
            Kind = PreparedKind.Pixels,
            Location = observation.Location is null ? null : redactor.Redact(observation.Location),
            Route = redactor.Redact(AgentObservation.RouteOf(observation)),
            Path = AgentObservation.PathOf(observation, redactor),
            Tabs = AgentObservation.TabsOf(observation),
            Revision = observation.Revision,
            Text = UnavailableTreeMarker,
            Bytes = System.Text.Encoding.UTF8.GetByteCount(UnavailableTreeMarker),
            KeyboardVisible = observation.KeyboardVisible,
            Viewport = observation.TraceViewport(),
            Pixels = observation.Screenshot(),
        };
    }

    /// <summary>
    /// The prepared capture of a look this feed read: the one its <see cref="Latest"/> and recent observations hold, so the same node
    /// objects are read through both. A look the feed did not read is prepared now. No upstream counterpart: upstream's capture is prepared already.
    /// </summary>
    public PreparedObservation PreparedOf(SessionObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        if (observation.IsPixelsOnly())
        {
            return PixelsOnly(observation);
        }

        // A secret registered since the look was prepared replaces the attempt's redactor, and what the model reads is never the old preparation.
        _ = _preparedByLook.TryGetValue(observation, out var held);
        if (held is not null && ReferenceEquals(held.Redactor, Scope?.Redactor ?? Redactor.None))
        {
            return held.Value;
        }

        var value = Prepare(observation, held?.Pixels ?? false);
        _preparedByLook.AddOrUpdate(observation, _prepared!);
        return value;
    }

    /// <summary>
    /// The attempt the looks belong to, for what an executor's look is redacted and cleared with: the secrets, the app origin,
    /// the engine's capture. Null for a feed that serves no executor.
    /// </summary>
    public AttemptScope? Scope { get; init; }

    /// <summary>The step's clock and budgets (upstream's <c>accounting</c>), which a failed capture is checked against. Null for a feed of no step.</summary>
    public StepAccounting? Accounting { get; set; }

    /// <summary>
    /// Upstream's executor-facing <c>observe</c>: the options checked before anything is captured, then one settled look,
    /// redacted and viewed. The text is always there, and the tree and the pixels when asked for. Pixels go out only when the
    /// engine captures them and its masking is proven; otherwise the look says why not.
    /// </summary>
    public async Task<ExecutorObservation> ObserveAsync(ExecutorObserveOptions? options, CancellationToken token)
    {
        var scope = Scope ?? throw new InvalidOperationException("This feed serves no executor.");
        var wantsPixels = options?.Pixels == true && PixelsAllowed;
        var opening = _opening;
        _opening = null;
        var reusable =
            opening is not null
            && ReferenceEquals(opening, _latestLook)
            && Accounting?.ActionsUsed() is null or 0
            && (!wantsPixels || opening.Pixels is not null);
        if (reusable)
        {
            scope.Target.ThrowPending();
        }

        var observation = reusable
            ? opening!
            : await ObserveAsync(SettleMode.HeldStill, null, wantsPixels, null, token).ConfigureAwait(false);

        var prepared = PreparedOf(observation);
        var view = View(prepared, scope, options);
        if (!wantsPixels && !observation.IsPixelsOnly())
        {
            return view;
        }

        // Upstream's pixelsFor: the session decided the look's pixels, so the feed only sizes them for the model, or says why not.
        var outcome = AgentObservation.PixelsForModel(prepared);
        if (outcome.Pixels is not { } pixels)
        {
            if (observation.IsPixelsOnly())
            {
                throw new TestException(
                    "UNSUPPORTED_CAPABILITY",
                    "semantic capture is unavailable and no permitted screenshot can replace it"
                );
            }

            scope.VisionDegraded = true;
            _visionDegraded = outcome.Withheld;
            return view with { PixelsWithheld = outcome.Withheld };
        }

        scope.VisionInput = true;
        _pixelsSent = true;
        PixelBytes = Math.Max(PixelBytes ?? 0, pixels.Png.Length);
        var size = Pixels.ReadPngSize(pixels.Png);
        return view with
        {
            Pixels = new ExecutorPixels(
                pixels.Png,
                "image/png",
                size?.Width ?? 0,
                size?.Height ?? 0,
                pixels.Scale,
                pixels.MaskedRegionCount ?? 0
            ),
        };
    }

    /// <summary>
    /// Upstream's <c>view</c>: one capture as the executor sees it, redacted, with the text, the truncation, the keyboard state
    /// and the route, and the tree when asked for. The step's start observation and <see cref="ObserveAsync(ExecutorObserveOptions?, CancellationToken)"/> both read it.
    /// </summary>
    internal ExecutorObservation View(
        PreparedObservation observation,
        AttemptScope scope,
        ExecutorObserveOptions? options = null
    )
    {
        // A screen with no tree is the marker and its pixels; any other is the prepared capture.
        var semantic = observation.Kind == PreparedKind.Semantic;
        return new ExecutorObservation(observation.Text)
        {
            TreeUnavailable = !semantic,
            Truncated = observation.Truncated || !semantic,
            KeyboardVisible = observation.KeyboardVisible,
            Path = observation.Path,
            Tabs = observation.Tabs,
            Revision = observation.Revision.Length > 0 ? observation.Revision : null,
            Tree =
                options?.Tree == true
                    ? AgentObservation.ProjectTree(observation.Tree, scope.Redactor, scope.AppOrigin)
                    : null,
            Viewport = observation.Viewport,
        };
    }

    /// <summary>
    /// The screen as the model reads it, cut at <see cref="ByteBudget"/> (upstream's <c>prepareObservation</c> under <c>capture</c>'s
    /// <c>maxBytes</c>). A step with a cut screen reports its observation as truncated.
    /// </summary>
    /// <param name="observation">The look to render.</param>
    /// <param name="pixels">Whether a screenshot travels with the text.</param>
    public string Text(SessionObservation observation, bool pixels = false)
    {
        _ = Scope ?? throw new InvalidOperationException("This feed serves no executor.");
        return observation.IsPixelsOnly() ? UnavailableTreeMarker : Prepare(observation, pixels).Text;
    }

    // Upstream's capture prepares each look once (prepareObservation): the text, the node index and the tree come from the one
    // redaction pass. A secret registered since replaces the attempt's redactor, and a look prepared under the old one is never reused.
    private PreparedObservation Prepare(SessionObservation observation, bool pixels)
    {
        var redactor = Scope?.Redactor ?? Redactor.None;
        if (
            _prepared is { } last
            && ReferenceEquals(last.Observation, observation)
            && last.Pixels == pixels
            && ReferenceEquals(last.Redactor, redactor)
        )
        {
            return last.Value;
        }

        var value = AgentObservation.PrepareObservation(
            observation,
            new PrepareObservationOptions
            {
                Redactor = redactor,
                MaxBytes = ByteBudget(pixels),
                PixelsAllowed = PixelsAllowed,
                AppOrigin = Scope?.AppOrigin,
            }
        );
        if (value.Truncated)
        {
            _observationTruncated = true;
        }

        _prepared = new Prepared(observation, pixels, redactor, value);
        return value;
    }

    /// <summary>
    /// Bytes one act observation may contribute to a model turn, clamped like a judgment's. The loop's history grows past what any one
    /// observation costs, so the fixed part counted here is what every turn resends: the project context, the prior-step ledger, and the
    /// step's instruction and params.
    /// </summary>
    private int ByteBudget(bool pixels) =>
        Options is not { } options
            ? E2EDefaults.MaxObservationBytes
            : ObservationBudget.ObservationByteBudget(
                new ObservationBudgetLimits(options.MaxObservationBytes, options.MaxInputTokens),
                new ObservationBudgetRequest(
                    options.ContextBytes + options.LedgerBytes,
                    options.InstructionBytes,
                    pixels
                )
            );

    /// <summary>Whether <paramref name="seen"/>, an observation <see cref="LastSeen"/> returned, was published as <paramref name="whole"/> (the observation an action ran from).</summary>
    public bool IsLook(PreparedObservation seen, PreparedObservation? whole) =>
        _recent.Any(past => ReferenceEquals(past.Screen, seen) && past.IsOriginOf(whole));

    /// <summary>
    /// What <paramref name="reference"/> named in the newest observation of the step that carried it, with that observation (upstream's
    /// <c>lastSeen</c>). Refinding an old id needs the nodes and viewport, never the screenshot or formatted listing, so an observation that is
    /// no longer the newest comes back without them (<see cref="PastScreen"/>).
    /// </summary>
    public Resolved? LastSeen(string reference)
    {
        for (var index = _recent.Count - 1; index >= 0; index--)
        {
            if (_recent[index].Screen.Nodes.TryGetValue(reference, out var node))
            {
                return new Resolved(node, _recent[index].Screen);
            }
        }

        return null;
    }

    /// <summary>
    /// What a target names on the newest screen, if the screen still lists it or its descriptor re-finds it (upstream's <c>lookup</c>).
    /// The id is the target's without the <c>#</c> the listing prefixes, which a model copies now and then. A caller with its own way of
    /// re-finding a lost node (<see cref="ScrollTarget"/>) starts here.
    /// </summary>
    public Lookup Lookup(ExecutorTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var id = target.Id.TrimStart('#');
        var latest = Latest ?? throw NodeGone(id);
        if (latest.Kind == PreparedKind.Pixels)
        {
            throw new TestException(
                "LOCATOR_NOT_FOUND",
                "semantic capture is unavailable; previous node ids are no longer valid, so use the current screenshot"
            );
        }

        var node = latest.Nodes.GetValueOrDefault(id) ?? Refound(id, latest);
        if (node is not null && target.Replay is { } replay && !replay.Matches(node, latest))
        {
            node = null;
        }

        return new Lookup(id, node, latest);
    }

    /// <summary>Upstream's <c>resolve</c>: <see cref="Lookup(ExecutorTarget)"/>, failing as <see cref="NodeGone"/> when the screen has no such node.</summary>
    public Resolved Resolve(ExecutorTarget target)
    {
        var (id, node, observation) = Lookup(target);
        return node is null ? throw NodeGone(id) : new Resolved(node, observation);
    }

    /// <summary>What a screen with no semantic tree lists in place of one (upstream's <c>UNAVAILABLE_TREE_MARKER</c>).</summary>
    internal const string UnavailableTreeMarker =
        "[semantic capture unavailable: no nodes were read; previous node ids are no longer valid. Use the screenshot, never infer absence from this listing]";

    /// <summary>Upstream's <c>nodeGone</c>: the error for a target id the newest screen no longer lists.</summary>
    public static TestException NodeGone(string id) =>
        new("LOCATOR_NOT_FOUND", "node " + id + " is not on the current screen; it was removed or never existed");

    // The newest node matching the descriptor of what the id named in a recent observation, if exactly one (upstream's refound).
    private SemanticNode? Refound(string id, PreparedObservation latest)
    {
        if (Scope is not { } scope || LastSeen(id) is not { } earlier)
        {
            return null;
        }

        return RefindOne(latest, earlier.Node, scope.Redactor);
    }

    /// <summary>
    /// Marks the newest observation as the one the step's next action is taken on, when no action came before. An
    /// action that looks at the screen while it acts, paging a list to a text, marks it before its first page.
    /// </summary>
    public void MarkActing()
    {
        FirstActedOn ??= Latest;
    }

    /// <summary>
    /// Upstream's <c>armChange</c>: arms the change wait against the newest look's shape, with evidence outside the shape
    /// that two stable captures confirm the pending action. A pending change already armed keeps its own confirmation: a
    /// prior action such as a tap that opened a popup may still be updating the page we return to.
    /// </summary>
    public void ArmChange(TimeSpan wait, ConfirmsChange<SessionObservation>? confirmsChange = null)
    {
        if (_latestLook is null)
        {
            return;
        }

        if (AgentObservation.SettleShape(_latestLook) is not { } shape)
        {
            _pending = null;
            return;
        }

        _pending = new PendingChange<SessionObservation>(
            shape,
            time.GetUtcNow() + wait,
            _pending is null ? confirmsChange : null
        );
    }

    /// <summary>
    /// Upstream's <c>relocate</c>: finds a node that went stale in one fresh look, exactly one match or null. The look is
    /// taken directly, as upstream's is, because this runs inside an action. The stale node is matched with the trace recorder's
    /// own descriptor rules (<c>cache/relocate.ts</c>): role, name, text, test id, placeholder, and input purpose, with a changed test id
    /// forgiven when the rest still identifies it. It only relocates a target that was unique on the previous screen, globally or in its
    /// container, and keeps twin evidence seen on the previous screen or the fresh one. A replayed target takes only a node its recording
    /// still matches (<see cref="ReplayTarget.Matches"/>).
    /// </summary>
    public async Task<Resolved?> Relocate(
        SemanticNode stale,
        ExecutorTarget? target,
        PreparedObservation previous,
        Redactor redactor,
        CancellationToken token,
        Placement placement = default,
        bool allowGlobalStrict = true
    )
    {
        var found = await RelocateStale(stale, previous, redactor, token, placement, allowGlobalStrict, target?.Replay)
            .ConfigureAwait(false);
        if (found is null || target?.Replay is not { } replay)
        {
            return found;
        }

        return replay.Matches(found.Node, found.Observation) ? found : null;
    }

    private async Task<Resolved?> RelocateStale(
        SemanticNode stale,
        PreparedObservation previous,
        Redactor redactor,
        CancellationToken token,
        Placement placement,
        bool allowGlobalStrict,
        ReplayTarget? original
    )
    {
        var baseDescriptor = TraceRecorder.DescribeTarget(stale, redactor);
        if (!RelocateRules.NamesAnything(baseDescriptor))
        {
            return null;
        }

        var wasUniqueGlobal =
            RelocateRules.RelocateDescriptor(baseDescriptor, previous, redactor) is RelocationResult.Found
            && RelocateRules.MatchedTierRank(baseDescriptor, previous, redactor) == 0;
        var rawWithin = placement.Within;
        // Reject bare positional row labels ("1", "2") as a container discriminator: they stay put when rows reorder.
        var within =
            rawWithin is not null
            && !ContainerLabel.WithinParts(rawWithin).Any(part => PositionalContainerKey.IsMatch(part))
                ? rawWithin
                : null;
        var scopedBase = baseDescriptor;
        if (within is not null)
        {
            scopedBase = baseDescriptor.Copy();
            scopedBase.Within = within;
        }

        // Check scoped uniqueness directly on the previous observation rather than via describePosition (which caps at 1,000
        // twins and counts shape-tier twins even when an exact testId is unique).
        var wasUniqueScoped =
            within is not null
            && RelocateRules.RelocateDescriptor(scopedBase, previous, redactor) is RelocationResult.Found
            && RelocateRules.MatchedTierRank(scopedBase, previous, redactor) == 0;
        if (!wasUniqueGlobal && !wasUniqueScoped)
        {
            return null;
        }

        var observation = await ObserveAsync(SettleMode.Raw, "relocate", token).ConfigureAwait(false);
        if (observation.IsPixelsOnly())
        {
            return null;
        }

        var fresh = PreparedOf(observation);
        // A replayed action stays on its screen and is found again only as strictly as the recording stores it.
        if (Accounting?.ReplayingTrace == true)
        {
            var scope = placement.IdScope;
            if (!TraceEligible || fresh.Path != previous.Path || scope?.IsAmbiguous == true)
            {
                return null;
            }

            var recorded = AgentActions.RecordingTarget(scopedBase, scope, redactor);
            if (scope?.Within is not null && recorded.Within is null)
            {
                return null;
            }

            var retry = recorded;
            if (original?.ActionLabelPattern is not null)
            {
                retry = recorded.Copy();
                retry.ActionLabel = null;
            }

            return
                RelocateRules.RelocateDescriptor(retry, fresh, redactor) is RelocationResult.Found again
                && RelocateRules.MatchedTierRank(retry, fresh, redactor) == 0
                && RelocateRules.NodeOf(fresh, again.Id) is { } match
                ? new Resolved(match, fresh)
                : null;
        }

        // A globally unique testId checks strict matches across the screen first: a unique match follows the control across
        // container labels, and an ambiguous strict match stops instead of falling back to a semantic neighbor in the old container.
        if (baseDescriptor.TestId is not null && wasUniqueGlobal)
        {
            var globalRank = RelocateRules.MatchedTierRank(baseDescriptor, fresh, redactor);
            if (globalRank == 0)
            {
                if (
                    RelocateRules.RelocateDescriptor(baseDescriptor, fresh, redactor)
                    is not RelocationResult.Found strictGlobal
                )
                {
                    return null;
                }

                if (allowGlobalStrict)
                {
                    var node = RelocateRules.NodeOf(fresh, strictGlobal.Id);
                    return node is null ? null : new Resolved(node, fresh);
                }
            }
        }

        var twinsWithoutTestId =
            placement.TwinsWithoutTestId
            || RelocateRules.HasTwinsWithoutTestId(stale, null, previous, redactor)
            || RelocateRules.HasTwinsWithoutTestId(stale, null, fresh, redactor);
        var descriptor = scopedBase.Copy();
        if (twinsWithoutTestId)
        {
            descriptor.TwinsWithoutTestId = true;
        }

        var relocated = RelocateRules.RelocateDescriptor(descriptor, fresh, redactor);
        if (relocated is RelocationResult.Found found)
        {
            var node = RelocateRules.NodeOf(fresh, found.Id);
            return node is null ? null : new Resolved(node, fresh);
        }

        // A control without a testId that has been globally unique on every look so far keeps relocating
        // if its container label changes during the same re-render (e.g. "Loading..." -> "Results").
        if (
            relocated is RelocationResult.Failed { Failure: RelocationFailure.TargetNotFound }
            && baseDescriptor.TestId is null
            && within is not null
            && wasUniqueGlobal
            && allowGlobalStrict
        )
        {
            var globalStrict = RelocateRules.RelocateDescriptor(baseDescriptor, fresh, redactor);
            if (
                globalStrict is RelocationResult.Found globalFound
                && RelocateRules.MatchedTierRank(baseDescriptor, fresh, redactor) == 0
            )
            {
                var node = RelocateRules.NodeOf(fresh, globalFound.Id);
                return node is null ? null : new Resolved(node, fresh);
            }
        }

        return null;
    }

    // The one node of the observation that reads as the stale node did, by the recorder's descriptor rules, or null (upstream's relocateDescriptor on describeTarget).
    private static SemanticNode? RefindOne(PreparedObservation observation, SemanticNode stale, Redactor redactor)
    {
        var matches = FindLike(observation, stale, redactor);
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>
    /// The nodes that read as <paramref name="node"/> did, by the descriptor rules of <c>cache/relocate.ts</c>: the one it relocates to, or
    /// the several it cannot tell apart. A node with nothing to tell it from its twins is never found again: a wrong match would act on the
    /// wrong control. No upstream counterpart: upstream's callers read the <c>RelocationResult</c>; the port's <c>ResolveIn</c> also names the
    /// candidates of an ambiguity (.NET-only act tools).
    /// </summary>
    public static List<SemanticNode> FindLike(PreparedObservation observation, SemanticNode node, Redactor redactor)
    {
        var descriptor = TraceRecorder.DescribeTarget(node, redactor);
        if (!RelocateRules.NamesAnything(descriptor))
        {
            return [];
        }

        return RelocateRules.RelocateDescriptor(descriptor, observation, redactor) switch
        {
            RelocationResult.Found found => RelocateRules.NodeOf(observation, found.Id) is { } relocated
                ? [relocated]
                : [],
            RelocationResult.Failed { Candidates: { } candidates } =>
            [
                .. candidates.Select(id => RelocateRules.NodeOf(observation, id)).OfType<SemanticNode>(),
            ],
            _ => [],
        };
    }
}

/// <summary>
/// Upstream's <c>PastScreen</c>: an observation of the step's history. Refinding an old id needs the nodes and viewport, never the screenshot or
/// formatted listing, so <see cref="Screen"/> keeps the observation without them. The port's placement compares a screen by identity with the one an
/// action ran from (<see cref="PreparedObservation"/> is a record), so <see cref="IsOriginOf"/> lets a caller still recognize it.
/// </summary>
internal sealed class PastScreen(PreparedObservation observation)
{
    /// <summary>The observation without its screenshot and formatted listing.</summary>
    public PreparedObservation Screen { get; } = observation with { Pixels = null, Text = string.Empty, Bytes = 0 };

    /// <summary>The observation as published, held weakly so the screenshot is not kept alive for it.</summary>
    private readonly WeakReference<PreparedObservation> _origin = new(observation);

    /// <summary>Whether <paramref name="whole"/> is the observation this screen was published from.</summary>
    public bool IsOriginOf(PreparedObservation? whole) =>
        whole is not null && _origin.TryGetTarget(out var origin) && ReferenceEquals(origin, whole);
}

/// <summary>A target resolved to a node of the observation it was found in (upstream's <c>Resolved</c>).</summary>
internal sealed record Resolved(SemanticNode Node, PreparedObservation Observation);

/// <summary>What a target names on the newest screen: the id as the screen lists it, the node or nothing, and the screen looked at (upstream's <c>Lookup</c>).</summary>
internal sealed record Lookup(string Id, SemanticNode? Node, PreparedObservation Observation);

/// <summary>What the step's observations are cut under (upstream's <c>ObservationFeedOptions</c>).</summary>
/// <param name="MaxObservationBytes">The agent's observation byte ceiling, clamped per capture by the token limit.</param>
/// <param name="MaxInputTokens">The agent's per-request input token ceiling.</param>
/// <param name="InstructionBytes">Bytes of the step's instruction and params, which open the history every turn resends.</param>
/// <param name="ContextBytes">Bytes of the project context every turn resends (upstream reads them from the step's metrics).</param>
/// <param name="LedgerBytes">Bytes of the prior-step ledger every turn resends (upstream reads them from the step's metrics).</param>
/// <param name="PixelsAllowed">False when the step asked for semantic evidence only (upstream's <c>pixelsAllowed</c>).</param>
internal sealed record ObservationFeedOptions(
    int MaxObservationBytes,
    int MaxInputTokens,
    int InstructionBytes,
    int ContextBytes,
    int LedgerBytes,
    bool PixelsAllowed = true
);
