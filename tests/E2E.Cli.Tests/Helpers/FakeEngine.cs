// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Cli.Tests.Helpers;

/// <summary>
/// An engine for the session host tests, as upstream's <c>createFakeEngine</c>: one button, a screen that can fail
/// or be held, and counts of the attempts it started and ended. It declares no scroll, history, or screenshot.
/// </summary>
internal sealed class FakeEngine
{
    private int _started;
    private int _disposed;
    private int _disposedLatch;
    private int _performed;
    private int _observed;
    private readonly List<string> _operations = [];
    private EngineHandle? _handle;
    private bool _launched;
    private bool _recording;
    private string _route = "/";
    private string? _artifactsDir;
    private Action<string>? _workerLog;
    private readonly List<EngineInitInfo> _inits = [];

    /// <summary>The platform the engine reports. Upstream's <c>createFakeEngine</c> takes a <c>platform</c> too.</summary>
    public string PlatformName { get; init; } = "web";

    /// <summary>The name of the one button the fake screen shows. Null keeps "Greet" on a device and "Submit" otherwise.</summary>
    public string? ButtonName { get; init; }

    /// <summary>
    /// A device with a pinned app: it pins an app, opens no URL, and its <c>restart</c> launches the app, which shows one button, "Greet".
    /// Upstream's <c>device</c> behavior of <c>createFakeEngine</c>.
    /// </summary>
    public bool Device { get; init; }

    /// <summary>The launches and looks at the screen of a device, in the order they reached the engine.</summary>
    public IReadOnlyList<string> Operations
    {
        get
        {
            lock (_operations)
            {
                return [.. _operations];
            }
        }
    }

    /// <summary>Declares screens and lists none, as a windowless desktop app does.</summary>
    public bool Windowless { get; init; }

    /// <summary>The locator action kinds the engine declares. Null declares every kind, as an engine that says nothing does.</summary>
    public IReadOnlyCollection<string>? Kinds { get; init; }

    /// <summary>The pointer kinds the engine takes at a bare point.</summary>
    public IReadOnlyCollection<string> Pointer { get; init; } = [];

    /// <summary>Capabilities the engine declares beyond the base four.</summary>
    public EngineCapabilities Also { get; init; }

    /// <summary>With <see cref="Device"/>, a line <c>restart</c> logs through <c>init</c>'s <c>Log</c>, as an engine says how it opened the app. Upstream's <c>restartLog</c>.</summary>
    public string? RestartLog { get; init; }

    /// <summary>What each worker's <c>init</c> was given, oldest first. Upstream's <c>inits</c>.</summary>
    public IReadOnlyList<EngineInitInfo> Inits
    {
        get
        {
            lock (_inits)
            {
                return [.. _inits];
            }
        }
    }

    /// <summary>Runs when the engine starts an attempt; a throw fails the start.</summary>
    public Action? OnStart { get; init; }

    /// <summary>Runs on every look at the screen; a throw fails it.</summary>
    public Action? OnObserve { get; init; }

    /// <summary>Captures a screenshot when the engine declares the screenshot capability; null keeps the unsupported refusal.</summary>
    public Func<EngineScreenshotOptions?, OperationContext, Task<Blob>>? OnScreenshot { get; init; }

    /// <summary>Runs on every navigation; the navigation waits for the task it returns.</summary>
    public Func<Task>? OnNavigate { get; init; }

    /// <summary>Runs when a device launches its app; the launch waits for the task it returns.</summary>
    public Func<CancellationToken, Task>? OnRestart { get; init; }

    /// <summary>Runs when an attempt's engine session is disposed; the dispose waits for the task it returns.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>When set, answers a locator, given the budget left; otherwise the engine resolves it over its observation.</summary>
    public Func<LocatorExpression, TimeSpan, IReadOnlyList<SemanticNode>>? Locate { get; init; }

    /// <summary>Runs before a locator is answered, given who asks; a throw refuses it. Upstream's <c>locate</c> option reads <c>call.origin</c>.</summary>
    public Action<OperationOrigin>? OnLocate { get; init; }

    public int AttemptsStarted => Volatile.Read(ref _started);

    public int Disposes => Volatile.Read(ref _disposed);

    /// <summary>How many actions reached the engine.</summary>
    public int Actions => Volatile.Read(ref _performed);

    /// <summary>How many looks at the screen reached the engine.</summary>
    public int Observations => Volatile.Read(ref _observed);

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | Also
        | (Device ? EngineCapabilities.PinnedApp : 0);

    // Built on first use: the initializers above run after the constructor.
    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (app, _) => app.BundleId ?? "test-app",
                Name = PlatformName,
                Version = "1.0.0",
                Platform = PlatformName,
                Init = info =>
                {
                    lock (_inits)
                    {
                        _inits.Add(info);
                    }

                    _workerLog = info.Log;
                    return Task.CompletedTask;
                },
                Observe = (context, options) =>
                {
                    Interlocked.Increment(ref _observed);
                    OnObserve?.Invoke();
                    if (Device)
                    {
                        Record("observe");
                        if (!_launched)
                        {
                            throw new EngineException("APP_NOT_OPEN", "the app is not open");
                        }
                    }

                    var snapshot = SnapshotOf(Observed());
                    if (
                        options?.Pixels == true
                        && Capabilities.HasFlag(EngineCapabilities.Screenshot)
                        && OnScreenshot is not null
                    )
                    {
                        snapshot = snapshot with { Pixels = new ObservationPixels(new byte[24], "image/png", 0, 0, 1) };
                    }

                    return Task.FromResult(snapshot);
                },
                Locate = (expression, context) =>
                {
                    OnLocate?.Invoke(context.Origin);
                    if (Locate is { } locate)
                    {
                        return Task.FromResult<IReadOnlyList<SemanticNode>>([
                            .. locate(expression, context.Timeout ?? TimeSpan.FromDays(1)),
                        ]);
                    }

                    Interlocked.Increment(ref _observed);
                    OnObserve?.Invoke();
                    if (Device)
                    {
                        Record("observe");
                        if (!_launched)
                        {
                            throw new EngineException("APP_NOT_OPEN", "the app is not open");
                        }
                    }

                    return Task.FromResult<IReadOnlyList<SemanticNode>>(
                        ExpressionResolution.ResolveExpression(expression, Observed().Roots)
                    );
                },
                Perform =
                    DeclaredKinds().Length == 0
                        ? null
                        : (nodeRef, action, context) =>
                        {
                            Interlocked.Increment(ref _performed);
                            return Task.CompletedTask;
                        },
                Actions = DeclaredKinds().Length == 0 ? null : DeclaredKinds(),
                PerformAt = Pointer.Count == 0 ? null : (point, action, context) => Task.CompletedTask,
                PointerActions = Pointer.Count == 0 ? null : [.. Pointer],
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) =>
                        Task.FromException(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "keyboard input is not supported by this engine."
                            )
                        ),
                    Press = (key, context) => Task.CompletedTask,
                },
                Screens = Windowless
                    ? new EngineScreensSpec
                    {
                        List = context => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
                        Activate = (id, context) => Task.CompletedTask,
                        Close = (id, context) => Task.CompletedTask,
                    }
                    : null,
                Session = new EngineSessionSpec
                {
                    // A pinned app opens no URL: its restart launches the app (upstream's launchesPinnedApp).
                    Open = Capabilities.HasFlag(EngineCapabilities.PinnedApp)
                        ? null
                        : async (url, context) =>
                        {
                            if (OnNavigate is { } navigate)
                            {
                                await navigate().WaitAsync(context.Signal).ConfigureAwait(false);
                            }

                            _route = Routes(url);
                        },
                    Back = Capabilities.HasFlag(EngineCapabilities.History)
                        ? context =>
                            Task.FromException(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "screen.back is not supported by this engine."
                                )
                            )
                        : null,
                    Restart =
                        (Capabilities & (EngineCapabilities.History | EngineCapabilities.PinnedApp)) != 0
                            ? async context =>
                            {
                                if (!Device)
                                {
                                    throw new EngineException(
                                        "UNSUPPORTED_CAPABILITY",
                                        "this engine does not relaunch an app"
                                    );
                                }

                                Record("restart");
                                if (OnRestart is { } restart)
                                {
                                    await restart(context.Signal).ConfigureAwait(false);
                                }

                                _launched = true;
                                if (RestartLog is { } line)
                                {
                                    _workerLog?.Invoke(line);
                                }
                            }
                            : null,
                    Reset =
                        (Capabilities & (EngineCapabilities.History | EngineCapabilities.PinnedApp)) != 0
                            ? context =>
                                Task.FromException(
                                    new EngineException(
                                        "UNSUPPORTED_CAPABILITY",
                                        "app.clearState is not supported by this engine."
                                    )
                                )
                            : null,
                },
                State = Capabilities.HasFlag(EngineCapabilities.State)
                    ? new EngineStateSpec
                    {
                        Capture = context =>
                            Task.FromException<EngineStorageData>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "capturing a state is not supported by this engine."
                                )
                            ),
                        Restore = (state, context) =>
                            Task.FromException(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "restoring a state is not supported by this engine."
                                )
                            ),
                    }
                    : null,
                Artifacts = Capabilities.HasFlag(EngineCapabilities.Screenshot)
                    ? new EngineArtifactsSpec
                    {
                        Screenshot = (options, context) =>
                            OnScreenshot is { } screenshot
                                ? screenshot(options, context)
                                : Task.FromException<Blob>(
                                    new EngineException(
                                        "UNSUPPORTED_CAPABILITY",
                                        "screenshots is not supported by this engine."
                                    )
                                ),
                        StartVideo = Capabilities.HasFlag(EngineCapabilities.Video)
                            ? context =>
                            {
                                Record("startVideo");
                                _recording = true;
                                return Task.CompletedTask;
                            }
                            : null,
                        StopVideo = Capabilities.HasFlag(EngineCapabilities.Video)
                            ? context =>
                            {
                                Record("stopVideo");
                                if (!_recording)
                                {
                                    return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
                                }

                                _recording = false;
                                var directory = Path.Combine(_artifactsDir!, "engine", "video");
                                Directory.CreateDirectory(directory);
                                File.WriteAllText(Path.Combine(directory, "fake.webm"), "video");
                                return Task.FromResult<IReadOnlyList<VideoSegment>>([
                                    new VideoFile
                                    {
                                        Data = Blob.OpenAsBlob(Path.Combine(directory, "fake.webm"), "video/webm"),
                                        StartedAt = DateTimeOffset.UtcNow.ToString("O"),
                                    },
                                ]);
                            }
                            : null,
                    }
                    : null,
                StartAttempt = context =>
                {
                    context.Signal.ThrowIfCancellationRequested();
                    OnStart?.Invoke();
                    Interlocked.Increment(ref _started);
                    _launched = false;
                    _recording = false;
                    Volatile.Write(ref _disposedLatch, 0);
                    _route = "/";
                    _artifactsDir = context.ArtifactsDir;
                    return Task.CompletedTask;
                },
                EndAttempt = async context =>
                {
                    // The session this stands for was disposed once, however the cleanup endings repeat.
                    if (Interlocked.Exchange(ref _disposedLatch, 1) != 0)
                    {
                        return;
                    }

                    if (OnDispose is { } dispose)
                    {
                        await dispose().ConfigureAwait(false);
                    }

                    Interlocked.Increment(ref _disposed);
                },
            }
        );

    private string[] DeclaredKinds()
    {
        var capabilities = Capabilities;
        return
        [
            .. (Kinds ?? EngineActionKinds.Locator).Where(kind =>
                (kind is not ("swipe" or "scrollIntoView") || capabilities.HasFlag(EngineCapabilities.Scroll))
                && (kind is not "setInputFiles" || capabilities.HasFlag(EngineCapabilities.Upload))
            ),
        ];
    }

    private Observation Observed()
    {
        if (Device)
        {
            return new Observation
            {
                Route = _route,
                Roots =
                [
                    new SemanticNode(
                        new NodeRef("k-0", ""),
                        Role: "root",
                        Children:
                        [
                            new SemanticNode(new NodeRef("k-1", ""), Role: "button", Name: ButtonName ?? "Greet"),
                        ]
                    ),
                ],
            };
        }

        return new Observation
        {
            Route = _route,
            Roots =
            [
                new SemanticNode(
                    new NodeRef("k-0", ""),
                    Role: "root",
                    Children:
                    [
                        new SemanticNode(new NodeRef("k-1", ""), Role: "button", Name: ButtonName ?? "Submit"),
                        new SemanticNode(new NodeRef("k-2", ""), Role: "textbox", Name: "Table"),
                    ]
                ),
            ],
        };
    }

    private static EngineSnapshot SnapshotOf(Observation observation)
    {
        var children = observation.Roots;
        var rootNode = new SemanticNode(new NodeRef("root", ""), Role: "root", Children: children);
        return new EngineSnapshot(rootNode, new ViewportSize { Width = 0, Height = 0 })
        {
            Location = observation.Route.Length == 0 ? null : observation.Route,
        };
    }

    private void Record(string operation)
    {
        lock (_operations)
        {
            _operations.Add(operation);
        }
    }

    private static string Routes(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? absolute.PathAndQuery : url;
}
