// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.ScreenPinning;

/// <summary>One engine call with what the call carried (upstream's <c>RecordedOperation</c>).</summary>
internal sealed record FakeOperation(
    string Method,
    OperationOrigin Origin,
    TimeSpan? Timeout,
    string? Screen,
    string? AttemptId
);

/// <summary>What a fake engine declares (upstream's <c>FakeEngineBehavior</c>, <c>tests/helpers/fake-engine.ts</c>), of the members the screen tests drive.</summary>
internal sealed record FakeEngineBehavior
{
    /// <summary>Declares <c>screens</c>: one tab titled <c>Main</c> to start with. With <see cref="OpensScreens"/>, <c>screens.open</c> too.</summary>
    public bool Screens { get; init; }

    /// <summary>Declares <c>logs</c>, so <c>app.Logs</c> and <c>screen.Logs</c> read the <c>console</c> events the test emits (upstream's <c>logs</c>).</summary>
    public bool Logs { get; init; }

    /// <summary>Declares <c>errors</c>, so <c>app.Errors</c> and <c>screen.Errors</c> read the <c>pageError</c> events the test emits (upstream's <c>errors</c>).</summary>
    public bool Errors { get; init; }

    public bool OpensScreens { get; init; }

    /// <summary>Declares a keyboard; every call is a <c>keyboard</c> record. With <see cref="DismissibleKeyboard"/>, <c>keyboard.dismiss</c> too.</summary>
    public bool Keyboard { get; init; }

    public bool DismissibleKeyboard { get; init; }

    /// <summary>Declares <c>session.open</c> and <c>session.back</c>.</summary>
    public bool Navigation { get; init; }

    /// <summary>Declares <c>session.close</c> (upstream's <c>closeApp</c>) and nothing else of the session: every call is a <c>session.close</c> record.</summary>
    public bool CloseApp { get; init; }

    /// <summary>Declares <c>performAt</c> for the <c>tap</c> pointer kind.</summary>
    public bool PointerActions { get; init; }

    /// <summary>Declares the artifacts capability (screenshot only).</summary>
    public bool Artifacts { get; init; }

    /// <summary>Adds <c>Ping</c> to the context and <c>WhoAmI</c> to each screen (upstream's <c>members</c> of <c>context-fixture.test.ts</c>).</summary>
    public bool Members { get; init; }

    /// <summary>Declares <c>domClasses</c>: located nodes are DOM elements and carry their attributes, which <c>toHaveClass</c> reads (upstream's <c>domClasses</c>).</summary>
    public bool DomClasses { get; init; }

    /// <summary>Runs before a locate answers, so a test can report an engine event that interrupts the read (upstream's <c>locate</c> callback emitting).</summary>
    public Action<LocatorExpression>? BeforeLocate { get; init; }

    /// <summary>The engine's <c>extend</c> builds each screen's keyboard from core's, adding a recorded <c>screen.keyboard.down</c> (upstream's <c>extend</c> with <c>keyboard</c> in context-fixture.test.ts).</summary>
    public bool KeyboardExtension { get; init; }

    /// <summary>Supplies the engine's extension (upstream's <c>extend</c> of <see cref="FakeEngineBehavior"/>); replaces the preset <see cref="Members"/> and <see cref="KeyboardExtension"/>.</summary>
    public Func<EngineStepFactory, EngineExtension>? Extend { get; init; }

    /// <summary>Contributes a <c>gadget</c> fixture, whose locators name no screen.</summary>
    public bool Fixtures { get; init; }

    /// <summary>The action kinds <c>perform</c> honors; default every kind but <c>swipe</c>, so the scroll verb and <c>screen.swipe()</c> stay absent unless declared.</summary>
    public IReadOnlyList<string>? Actions { get; init; }

    /// <summary>Overrides locate; default resolves one stable node. Answering null leaves the expression to the default.</summary>
    public Func<LocatorExpression, IReadOnlyList<SemanticNode>?>? Locate { get; init; }

    /// <summary>The platform the engine drives (upstream's <c>platform</c>).</summary>
    public string Platform { get; init; } = "fake";

    /// <summary>The engine's version (upstream's <c>version</c>).</summary>
    public string Version { get; init; } = "1.0.0";

    /// <summary>Declares <c>replayProfile</c> (upstream's <c>replayProfile</c>); left out, the engine declares none.</summary>
    public Func<object?, System.Text.Json.Nodes.JsonObject?>? ReplayProfile { get; init; }

    /// <summary>Declares video: <c>StopVideo</c> hands back a file of its own, and a link beside it for each of <see cref="VideoLinks"/> (upstream's <c>video</c> and <c>videoLinks</c>).</summary>
    public bool Video { get; init; }

    /// <summary>Declares the engine's app restart.</summary>
    public bool Restarts { get; init; }

    /// <summary>Runs while a recording stops, before it answers (upstream's <c>onStopVideo</c>).</summary>
    public Func<Task>? OnStopVideo { get; init; }

    /// <summary>Runs inside a storage restore; a throw fails it (upstream's <c>onRestore</c>).</summary>
    public Action? OnRestore { get; init; }

    /// <summary>Runs inside a session reset, which <see cref="Navigation"/> declares; a throw fails it (upstream's <c>onReset</c>).</summary>
    public Action? OnReset { get; init; }

    /// <summary>The hosted segments a stopped recording links, before its file (upstream's <c>videoLinks</c>).</summary>
    public IReadOnlyList<string>? VideoLinks { get; init; }

    /// <summary>Observe hands back a white 1280 by 720 image when pixels are asked for (upstream's <c>pixels</c>), and the artifacts capability is declared.</summary>
    public bool Pixels { get; init; }

    /// <summary>
    /// The scene of upstream's context-create tests: a <c>status</c> named Count and a <c>button</c> named Increment, with a counter that a tap on the button
    /// raises (upstream's <c>scene</c> of <c>context-create.test.ts</c>). A locate finds the nodes the expression names, and an observe lists both. The counter
    /// is each handle's own (a call names the attempt it runs on), and opening a page on the handle starts it over.
    /// </summary>
    public bool Counter { get; init; }

    /// <summary>
    /// The shop scene of upstream's <c>core-shop</c> helper: an <c>Add to cart</c> button, a <c>sale-price</c> of <c>39,000</c>, and a <c>Cart</c> region that a
    /// tap on the button shows on the screen it was tapped on only (upstream's <c>shop</c> over screens).
    /// </summary>
    public bool Shop { get; init; }

    /// <summary>Declares the storage capability: a capture reads <c>{"ok":true}</c>, and a restore is recorded in <see cref="FakeScreensEngine.RestoredStates"/> (upstream's <c>storage</c>).</summary>
    public bool Storage { get; init; }

    /// <summary>The most handles the engine holds at once; one more fails to open with the engine's own error (upstream's <c>maxHandles</c>).</summary>
    public int? MaxHandles { get; init; }

    /// <summary>Runs when a handle opens, with its zero-based position among the handles the engine opened; a throw or a hang fails or holds that opening (upstream's <c>onOpen</c>).</summary>
    public Func<int, Task>? OnOpen { get; init; }

    /// <summary>Runs when an attempt starts, before it is handed out (upstream's <c>onStartAttempt</c>).</summary>
    public Func<Task>? OnStartAttempt { get; init; }

    /// <summary>Runs when a handle's session opens a URL, with the handle's position (upstream's <c>onNavigate(url, index)</c>).</summary>
    public Func<int, Task>? OnNavigate { get; init; }

    /// <summary>Runs when a handle closes, with its position (upstream's <c>onClose(index)</c>).</summary>
    public Action<int>? OnClose { get; init; }
}

/// <summary>What the test's actions asked the engine to do, with their payloads (upstream's <c>RecordedCall</c>).</summary>
internal sealed record FakeCall(string Kind, string Method, string? Text = null, bool? Replace = null);

/// <summary>
/// The fake engine of the screen tests (upstream's <c>createFakeEngine</c>, <c>tests/helpers/fake-engine.ts</c>), over an <see cref="Engine{TWorkerData}"/>: one
/// Submit button whose text is the title of the screen a call reads, and the calls an engine records with the operation each arrived with.
/// </summary>
internal sealed class FakeScreensEngine
{
    private static readonly SemanticNode Node = new(
        new NodeRef("node-1", ""),
        Role: "button",
        Name: "Submit",
        States: new SemanticNodeStates(Hidden: false)
    );

    private sealed record StartedHandle(int Index, string AttemptId, Action<EngineEvent> OnEvent, object? Overrides);

    private readonly Dictionary<string, int> _counts = [];
    private readonly HashSet<string> _ended = [];
    private int _closes;
    private readonly List<string> _events = [];
    private readonly List<EngineStorageData> _restoredStates = [];
    private readonly List<int> _restoredOn = [];
    private int _openHandles;
    private int _starts;
    private int _disposes;
    private readonly List<FakeOperation> _operations = [];
    private readonly List<FakeCall> _calls = [];
    private readonly FakeEngineBehavior _behavior;

    public FakeScreensEngine(FakeEngineBehavior? behavior = null)
    {
        _behavior = behavior ?? new FakeEngineBehavior();
        Windows = _behavior.Screens ? new FakeScreens(_behavior.OpensScreens, Record) : null;
        Engine = BuildEngine();
    }

    /// <summary>This engine.</summary>
    public Engine<object> Engine { get; }

    /// <summary>The engine's tabs or windows, to open one as the app would; only with <see cref="FakeEngineBehavior.Screens"/>.</summary>
    public FakeScreens? Windows { get; }

    /// <summary>What <see cref="FakeContextMembers"/> and <see cref="FakeScreenMembers"/> recorded (upstream's <c>extensionCalls</c>).</summary>
    public List<string> ExtensionCalls { get; } = [];

    /// <summary>The attempt's context the contributed fixture was given.</summary>
    public EngineFixtureContext? FixtureContext { get; private set; }

    /// <summary>Every engine call in order, with what the call carried.</summary>
    public IReadOnlyList<FakeOperation> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    /// <summary>The calls whose method starts with <paramref name="method"/>, as <see cref="Operations"/> lists them.</summary>
    public IReadOnlyList<FakeOperation> OperationsOf(string method) =>
        [.. Operations.Where(operation => operation.Method.StartsWith(method, StringComparison.Ordinal))];

    /// <summary>The launch overrides each handle opened with, in order (the <c>overrides</c> of upstream's <c>opens</c>).</summary>
    public IReadOnlyList<object?> OpenOverrides
    {
        get
        {
            lock (_started)
            {
                return [.. _started.Select(started => started.Overrides)];
            }
        }
    }

    /// <summary>Forgets what was recorded so far.</summary>
    public void Forget()
    {
        lock (_operations)
        {
            _operations.Clear();
        }

        lock (_calls)
        {
            _calls.Clear();
        }
    }

    /// <summary>Every recorded call of the test's actions, or only those of one kind.</summary>
    public IReadOnlyList<FakeCall> CallsOf(string kind)
    {
        lock (_calls)
        {
            return [.. _calls.Where(call => call.Kind == kind)];
        }
    }

    internal void Record(string method, EngineCall call, string? attemptId)
    {
        lock (_operations)
        {
            _operations.Add(new FakeOperation(method, call.Origin, call.Timeout, call.ScreenId, attemptId));
        }
    }

    private void Call(FakeCall call)
    {
        lock (_calls)
        {
            _calls.Add(call);
        }
    }

    /// <summary><see cref="Node"/> as the screen an operation goes to shows it: its text is that screen's title, so a read says which screen it came from.</summary>
    private IReadOnlyList<SemanticNode> CounterNodes(string attemptId)
    {
        int count;
        lock (_attemptIds)
        {
            _counts.TryGetValue(attemptId, out count);
        }

        return
        [
            new SemanticNode(
                new NodeRef("counter", ""),
                Role: "status",
                Name: "Count",
                Text: count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                States: new SemanticNodeStates(Hidden: false)
            ),
            new SemanticNode(
                new NodeRef("increment", ""),
                Role: "button",
                Name: "Increment",
                States: new SemanticNodeStates(Hidden: false)
            ),
        ];
    }

    private readonly HashSet<string?> _carts = [];

    /// <summary>The shop scene as the screen an operation goes to shows it: the cart is there once its button was tapped on that screen.</summary>
    private IReadOnlyList<SemanticNode> ShopNodes(string? screenId)
    {
        var screen = Windows?.Resolve(screenId).Id;
        bool carted;
        lock (_attemptIds)
        {
            carted = _carts.Contains(screen);
        }

        List<SemanticNode> nodes =
        [
            new SemanticNode(
                new NodeRef("add", ""),
                Role: "button",
                Name: "Add to cart",
                States: new SemanticNodeStates(Hidden: false)
            ),
            new SemanticNode(
                new NodeRef("price", ""),
                Role: "paragraph",
                Text: "39,000",
                TestId: "sale-price",
                States: new SemanticNodeStates(Hidden: false)
            ),
        ];
        if (carted)
        {
            nodes.Add(
                new SemanticNode(
                    new NodeRef("cart", ""),
                    Role: "region",
                    Name: "Cart",
                    States: new SemanticNodeStates(Hidden: false)
                )
            );
        }

        return nodes;
    }

    private static bool Names(LocatorExpression expression, SemanticNode node) =>
        (expression.Role is null || expression.Role == node.Role)
        && (expression.Value?.Text is not { } name || name == node.Name);

    private SemanticNode ShownOn(string? screenId) =>
        Windows is null ? Node : Node with { Text = Windows.Resolve(screenId).Title };

    /// <summary>Ordered event names: <c>start</c>, <c>open:0</c>, <c>close:0</c>, <c>dispose</c> (upstream's <c>events</c>).</summary>
    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_attemptIds)
            {
                return [.. _events];
            }
        }
    }

    /// <summary>What each storage restore received, in order (upstream's <c>restoredStates</c>).</summary>
    public IReadOnlyList<EngineStorageData> RestoredStates
    {
        get
        {
            lock (_attemptIds)
            {
                return [.. _restoredStates];
            }
        }
    }

    /// <summary>The handle (0 is the test's own) each storage restore ran on, in order.</summary>
    public IReadOnlyList<int> RestoredHandles
    {
        get
        {
            lock (_attemptIds)
            {
                return [.. _restoredOn];
            }
        }
    }

    /// <summary>How many workers started, handles opened and closed, and workers disposed (upstream's <c>stats()</c>).</summary>
    public (int Starts, int Opens, int Closes, int Disposes) Stats()
    {
        lock (_attemptIds)
        {
            return (_starts, _attemptIds.Count, _closes, _disposes);
        }
    }

    private void CloseHandle(string attemptId)
    {
        int closed;
        lock (_attemptIds)
        {
            // Every end counts, as upstream's fake counts each dispose: a handle ended twice makes closes exceed opens.
            if (!_attemptIds.Contains(attemptId))
            {
                return;
            }

            _closes++;
            if (!_ended.Add(attemptId))
            {
                return;
            }

            _openHandles--;
            closed = _attemptIds.IndexOf(attemptId);
            _events.Add($"close:{closed}");
            _counts.Remove(attemptId);
        }

        _behavior.OnClose?.Invoke(closed);
    }

    /// <summary>The ids of the attempts (handles) the engine started, in order: one per context a test made, and one for the test's own (upstream's <c>opens</c>).</summary>
    public IReadOnlyList<string> AttemptIds
    {
        get
        {
            lock (_attemptIds)
            {
                return [.. _attemptIds];
            }
        }
    }

    private readonly List<string> _attemptIds = [];
    private readonly List<StartedHandle> _started = [];
    private int _videos;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _videoStartedAt = new();

    /// <summary>Opens one handle for a test that drives <see cref="EngineSessionFactory"/> directly.</summary>
    public async Task<EngineSessionHandle> StartHandleAsync()
    {
        var worker = await EngineManifest.StartAsync(Engine, new EngineStartOptions<object> { OnEvent = _ => { } });
        return await worker.Open(new EngineOpenOptions { AttemptId = "attempt", OnEvent = _ => { } });
    }

    /// <summary>Reports one event to the attempt started <paramref name="index"/>th, through the <c>OnEvent</c> it opened with. Upstream's <c>fake.emit(index, event)</c>.</summary>
    public void Emit(int index, EngineEvent engineEvent)
    {
        StartedHandle started;
        lock (_started)
        {
            started = _started[index];
        }

        started.OnEvent(engineEvent);
    }

    /// <summary>
    /// Has the engine tell the attempt of its <paramref name="handle"/>th handle (0 is the test's own, 1 the first context it made) of a download the app
    /// finished (upstream's <c>emit(handle, { type: 'download', ... })</c>).
    /// </summary>
    public Task EmitDownloadAsync(int handle, string text, string suggestedFilename)
    {
        StartedHandle started;
        lock (_started)
        {
            started = _started[handle];
        }

        // A file-backed blob lets the route keep it before the call returns, as the awaited download callback did before.
        var file = Path.Combine(Directory.CreateTempSubdirectory("e2e-fake-download-").FullName, "download.txt");
        File.WriteAllText(file, text);
        started.OnEvent(new EngineEvent.Download(Blob.OpenAsBlob(file, "text/plain"), suggestedFilename));
        return Task.CompletedTask;
    }

    private static readonly byte[] WhitePng = ImageOps.EncodePng(
        new RgbaImage(1280, 720, Enumerable.Repeat((byte)255, 1280 * 720 * 4).ToArray())
    );

    private Engine<object> BuildEngine() =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = _behavior.Version,
            Platform = _behavior.Platform,
            ReplayProfile = _behavior.ReplayProfile,
            Start = _ =>
            {
                lock (_attemptIds)
                {
                    _starts++;
                    _events.Add("start");
                }

                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = OpenAsync,
                        Dispose = _ =>
                        {
                            lock (_attemptIds)
                            {
                                _disposes++;
                                _events.Add("dispose");
                            }

                            return Task.CompletedTask;
                        },
                    }
                );
            },
        };

    private async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions open)
    {
        var attemptId = open.AttemptId ?? "";
        int position;
        lock (_attemptIds)
        {
            if (_behavior.MaxHandles is { } max && _openHandles >= max)
            {
                throw new EngineException(
                    "UNSUPPORTED_CAPABILITY",
                    $"the fake engine holds at most {max} handles at once"
                );
            }

            position = _attemptIds.Count;
            _attemptIds.Add(attemptId);
            _events.Add($"open:{position}");
            _openHandles++;
        }

        var started = new StartedHandle(position, attemptId, open.OnEvent!, open.Overrides);
        lock (_started)
        {
            _started.Add(started);
        }

        try
        {
            if (_behavior.OnOpen is { } onOpen)
            {
                await onOpen(position).ConfigureAwait(false);
            }

            if (_behavior.OnStartAttempt is { } onStart)
            {
                await onStart().ConfigureAwait(false);
            }
        }
        catch
        {
            // A handle that fails to open is closed at once, as the upstream fake's `open` disposes it.
            CloseHandle(attemptId);
            throw;
        }

        return HandleFor(attemptId, started);
    }

    private EngineSessionHandle HandleFor(string attemptId, StartedHandle started)
    {
        var actions = _behavior.Actions
            ??
            [
                .. EngineActionKinds.Locator.Where(kind =>
                    kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                ),
            ];

        return new EngineSessionHandle
        {
            Observe = (options, call) =>
            {
                Record("observe", call, attemptId);
                return Task.FromResult(
                    new EngineSnapshot(
                        new SemanticNode(
                            new NodeRef("root", ""),
                            Role: "document",
                            Children: _behavior.Shop ? [.. ShopNodes(call.ScreenId)]
                                : _behavior.Counter ? [.. CounterNodes(attemptId)]
                                : [ShownOn(call.ScreenId)]
                        ),
                        new ViewportSize { Width = 1280, Height = 720 }
                    )
                    {
                        // The counter scene sits on the app's own origin, so a recording keeps its route as a path, as a replay reads it.
                        Location = _behavior.Counter ? "https://counter.test/" : "http://127.0.0.1:4599/",
                        Pixels =
                            _behavior.Pixels && options?.Pixels == true
                                ? new ObservationPixels(WhitePng, "image/png", 1280, 720, 1)
                                : null,
                    }
                );
            },
            Locate = (expression, call) =>
            {
                Record("locate", call, attemptId);
                _behavior.BeforeLocate?.Invoke(expression);
                return Task.FromResult<IReadOnlyList<SemanticNode>>(
                    _behavior.Locate?.Invoke(expression)
                        ?? (
                            _behavior.Shop ? [.. ShopNodes(call.ScreenId).Where(node => Names(expression, node))]
                            : _behavior.Counter ? [.. CounterNodes(attemptId).Where(node => Names(expression, node))]
                            : [ShownOn(call.ScreenId)]
                        )
                );
            },
            Perform = (reference, action, call) =>
            {
                Record($"perform({reference.Id},{EngineActionKinds.Of(action)})", call, attemptId);
                if (_behavior.Shop && reference.Id == "add" && EngineActionKinds.Of(action) == "tap")
                {
                    lock (_attemptIds)
                    {
                        _carts.Add(Windows?.Resolve(call.ScreenId).Id);
                    }
                }

                if (_behavior.Counter && reference.Id == "increment" && EngineActionKinds.Of(action) == "tap")
                {
                    lock (_attemptIds)
                    {
                        _counts[attemptId] = _counts.GetValueOrDefault(attemptId) + 1;
                    }
                }

                return Task.CompletedTask;
            },
            Actions = new EngineActions { Kinds = actions },
            PerformAt = _behavior.PointerActions
                ? (_, _, call) =>
                {
                    Record("performAt", call, attemptId);
                    return Task.CompletedTask;
                }
                : null,
            PointerActions = _behavior.PointerActions ? new EnginePointerActions { Kinds = ["tap"] } : null,
            Keyboard = _behavior.Keyboard
                ? new EngineKeyboard
                {
                    Type = (options, call) =>
                    {
                        Record("keyboard.type", call, attemptId);
                        Call(new FakeCall("keyboard", "type", options.Text, options.Replace));
                        return Task.CompletedTask;
                    },
                    Press = (options, call) =>
                    {
                        Record("keyboard.press", call, attemptId);
                        Call(new FakeCall("keyboard", "press", options.Key));
                        return Task.CompletedTask;
                    },
                    Dismiss = _behavior.DismissibleKeyboard
                        ? call =>
                        {
                            Record("keyboard.dismiss", call, attemptId);
                            return Task.CompletedTask;
                        }
                        : null,
                }
                : null,
            Navigate = _behavior.Navigation
                ? (options, call) =>
                {
                    Record($"session.open({options.Url})", call, attemptId);

                    // A page opened starts its counter over.
                    if (_behavior.Counter)
                    {
                        lock (_attemptIds)
                        {
                            _counts[attemptId] = 0;
                        }
                    }

                    return _behavior.OnNavigate?.Invoke(started.Index) ?? Task.CompletedTask;
                }
                : null,
            Back = _behavior.Navigation
                ? call =>
                {
                    Record("session.back", call, attemptId);
                    return Task.CompletedTask;
                }
                : null,
            Reset = _behavior.Navigation
                ? call =>
                {
                    Record("session.reset", call, attemptId);
                    _behavior.OnReset?.Invoke();
                    return Task.CompletedTask;
                }
                : null,
            Restart = _behavior.Restarts
                ? call =>
                {
                    Record("session.restart", call, attemptId);
                    return Task.CompletedTask;
                }
                : null,
            CloseApp = _behavior.CloseApp
                ? call =>
                {
                    Record("session.close", call, attemptId);
                    return Task.CompletedTask;
                }
                : null,
            Artifacts =
                _behavior.Artifacts || _behavior.Video || _behavior.Pixels
                    ? new EngineArtifacts
                    {
                        Screenshot = (_, call) =>
                        {
                            Record("artifacts.screenshot", call, attemptId);
                            return Task.FromResult(Blob.FromBytes([0x89, 0x50, 0x4E, 0x47], "image/png"));
                        },
                        StartVideo = _behavior.Video
                            ? call =>
                            {
                                Record("artifacts.startVideo", call, attemptId);
                                _videoStartedAt[attemptId] = DateTimeOffset.UtcNow.ToString(
                                    "o",
                                    System.Globalization.CultureInfo.InvariantCulture
                                );
                                return Task.CompletedTask;
                            }
                            : null,
                        StopVideo = _behavior.Video
                            ? async call =>
                            {
                                Record("artifacts.stopVideo", call, attemptId);
                                if (_behavior.OnStopVideo is { } stopping)
                                {
                                    await stopping().ConfigureAwait(false);
                                }

                                var startedAt = _videoStartedAt[attemptId];
                                var file = Path.Combine(
                                    Directory.CreateTempSubdirectory("e2e-fake-video-").FullName,
                                    "recorded-" + Interlocked.Increment(ref _videos) + ".webm"
                                );
                                File.WriteAllText(file, "video");
                                List<VideoSegment> segments =
                                [
                                    .. (_behavior.VideoLinks ?? []).Select(url =>
                                        (VideoSegment)
                                            new VideoLink
                                            {
                                                Url = url,
                                                MediaType = "video/mp4",
                                                StartedAt = startedAt,
                                            }
                                    ),
                                    new VideoFile { Data = Blob.OpenAsBlob(file, "video/webm"), StartedAt = startedAt },
                                ];
                                return segments;
                            }
                            : null,
                    }
                    : null,
            Storage = _behavior.Storage
                ? new EngineStorage
                {
                    Get = call =>
                    {
                        Record("storage.get", call, attemptId);
                        return Task.FromResult(new EngineStorageData(Blob.FromBytes("{\"ok\":true}"u8.ToArray())));
                    },
                    Set = (state, call) =>
                    {
                        Record("storage.set", call, attemptId);
                        lock (_attemptIds)
                        {
                            _restoredStates.Add(state);
                            _restoredOn.Add(_attemptIds.IndexOf(attemptId));
                        }

                        _behavior.OnRestore?.Invoke();

                        return Task.CompletedTask;
                    },
                }
                : null,
            Screens = Windows?.Hooks(attemptId),
            DomClasses = _behavior.DomClasses ? true : null,
            Logs = _behavior.Logs ? true : null,
            Errors = _behavior.Errors ? true : null,
            Extend = BuildExtend(started),
            Dispose = _ =>
            {
                CloseHandle(attemptId);
                return Task.CompletedTask;
            },
        };
    }

    private Func<EngineStepFactory, Screen, EngineExtension>? BuildExtend(StartedHandle started)
    {
        Func<EngineStepFactory, Screen, EngineExtension>? extend = null;
        if (_behavior.Members)
        {
            extend = (step, _) =>
                new EngineExtension
                {
                    Context = new FakeContextMembers(
                        step.Step<string>(new EngineStepOptions { Name = "context.ping" }, _ =>
                        {
                            ExtensionCalls.Add("ping");
                            return Task.FromResult("pong");
                        })
                    ),
                    Screen = (_, _, screenStep) =>
                        new FakeScreenMembers(
                            screenStep.Step<string?>(new EngineStepOptions { Name = "screen.whoami" }, call =>
                            {
                                ExtensionCalls.Add($"whoami:{call.ScreenId}");
                                return Task.FromResult(call.ScreenId);
                            })
                        ),
                };
        }

        if (_behavior.KeyboardExtension)
        {
            extend = (_, _) =>
                new EngineExtension
                {
                    Keyboard = (core, screen, screenStep) =>
                        new FakeDownKeyboard(
                            core,
                            screenStep.Step<string, bool>(
                                new EngineStepOptions { Name = "screen.keyboard.down" },
                                (call, key) =>
                                {
                                    ExtensionCalls.Add($"down:{key}:{call.ScreenId}");
                                    return Task.FromResult(true);
                                }
                            )
                        ),
                };
        }

        if (_behavior.Extend is { } custom)
        {
            extend = (step, _) => custom(step);
        }

        if (_behavior.Fixtures)
        {
            var previous = extend;
            extend = (step, screen) =>
            {
                FixtureContext = new EngineFixtureContext(screen);
                return previous?.Invoke(step, screen) ?? new EngineExtension();
            };
        }

        return extend;
    }
}

/// <summary>The contributed fixture of the fake engine: a locator over the screen the engine fixtures act on, which is the active one (upstream's <c>gadget.frame()</c>).</summary>
internal sealed class FakeGadget(EngineFixtureContext context)
{
    /// <summary>A screen of the attempt that names no screen.</summary>
    public Screen Frame() => context.Root;
}

/// <summary>The members of the fake engine's context: <c>context.ping</c>, a recorded step.</summary>
internal sealed class FakeContextMembers(Func<Task<string>> ping)
{
    public Task<string> PingAsync() => ping();
}

/// <summary>The members of each screen of the fake engine: <c>screen.whoami</c> says which screen its call names.</summary>
internal sealed class FakeScreenMembers(Func<Task<string?>> whoAmI)
{
    public Task<string?> WhoAmIAsync() => whoAmI();
}

/// <summary>The keyboard the fake engine builds from core's: core's keys, and <c>down</c> as a recorded step.</summary>
internal sealed class FakeDownKeyboard(E2E.Keyboard core, Func<string, Task<bool>> down) : E2E.Keyboard(core)
{
    public Task DownAsync(string key) => down(key);
}
