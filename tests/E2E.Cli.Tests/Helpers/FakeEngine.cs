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
    private Engine<object>? _engine;
    private bool _launched;
    private bool _recording;
    private string _route = "/";
    private Action<string>? _workerLog;
    private readonly List<EngineStartOptions<object>> _starts = [];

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

    /// <summary>With <see cref="Device"/>, a line <c>restart</c> logs through the worker's notice, as an engine says how it opened the app. Upstream's <c>restartLog</c>.</summary>
    public string? RestartLog { get; init; }

    /// <summary>What each worker's <c>Start</c> was given, oldest first. Upstream's <c>starts</c>.</summary>
    public IReadOnlyList<EngineStartOptions<object>> Starts
    {
        get
        {
            lock (_starts)
            {
                return [.. _starts];
            }
        }
    }

    /// <summary>Runs when the engine starts an attempt; a throw fails the start.</summary>
    public Action? OnStart { get; init; }

    /// <summary>Runs on every look at the screen; a throw fails it.</summary>
    public Action? OnObserve { get; init; }

    /// <summary>Captures a screenshot when the engine declares the screenshot capability; null keeps the unsupported refusal.</summary>
    public Func<EngineScreenshotOptions?, EngineCall, Task<Blob>>? OnScreenshot { get; init; }

    /// <summary>Runs on every navigation; the navigation waits for the task it returns.</summary>
    public Func<Task>? OnNavigate { get; init; }

    /// <summary>Runs when a device launches its app; the launch waits for the task it returns.</summary>
    public Func<CancellationToken, Task>? OnRestart { get; init; }

    /// <summary>Runs when an attempt's handle is disposed; the dispose waits for the task it returns.</summary>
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
    public Engine<object> Engine =>
        _engine ??= new Engine<object>
        {
            AppIdentity = (app, _) => app.BundleId ?? "test-app",
            Name = PlatformName,
            Version = "1.0.0",
            Platform = PlatformName,
            Start = options =>
            {
                lock (_starts)
                {
                    _starts.Add(options);
                }

                _workerLog = line => options.OnEvent(new EngineEvent.Notice(line));
                return Task.FromResult(new EngineWorker { Open = OpenAsync, Dispose = _ => Task.CompletedTask });
            },
        };

    private async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions open)
    {
        open.Signal.ThrowIfCancellationRequested();
        OnStart?.Invoke();
        Interlocked.Increment(ref _started);
        _launched = false;
        _recording = false;
        Volatile.Write(ref _disposedLatch, 0);
        _route = "/";
        return await Task.FromResult(Handle());
    }

    private EngineSessionHandle Handle() =>
        new()
        {
            Observe = (options, _) =>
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
            Locate = (expression, call) =>
            {
                OnLocate?.Invoke(call.Origin);
                if (Locate is { } locate)
                {
                    return Task.FromResult<IReadOnlyList<SemanticNode>>([.. locate(expression, call.Timeout)]);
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
                    : (_, _, _) =>
                    {
                        Interlocked.Increment(ref _performed);
                        return Task.CompletedTask;
                    },
            Actions = DeclaredKinds().Length == 0 ? null : new EngineActions { Kinds = DeclaredKinds() },
            PerformAt = Pointer.Count == 0 ? null : (_, _, _) => Task.CompletedTask,
            PointerActions = Pointer.Count == 0 ? null : new EnginePointerActions { Kinds = [.. Pointer] },
            Keyboard = new EngineKeyboard
            {
                Type = (_, _) =>
                    Task.FromException(
                        new EngineException("UNSUPPORTED_CAPABILITY", "keyboard input is not supported by this engine.")
                    ),
                Press = (_, _) => Task.CompletedTask,
            },
            Screens = Windowless
                ? new EngineScreens
                {
                    List = _ => Task.FromResult<IReadOnlyList<EngineScreen>>([]),
                    Focus = (_, _) => Task.CompletedTask,
                    Close = (_, _) => Task.CompletedTask,
                }
                : null,
            Navigate = Capabilities.HasFlag(EngineCapabilities.PinnedApp)
                ? null
                : async (options, call) =>
                {
                    if (OnNavigate is { } navigate)
                    {
                        await navigate().WaitAsync(call.Signal).ConfigureAwait(false);
                    }

                    _route = Routes(options.Url);
                },
            OpenApp = Capabilities.HasFlag(EngineCapabilities.PinnedApp)
                ? (_, call) => LaunchAppAsync(call.Signal)
                : null,
            Back = Capabilities.HasFlag(EngineCapabilities.History)
                ? _ =>
                    Task.FromException(
                        new EngineException("UNSUPPORTED_CAPABILITY", "screen.back is not supported by this engine.")
                    )
                : null,
            Restart =
                (Capabilities & (EngineCapabilities.History | EngineCapabilities.PinnedApp)) != 0
                    ? call => LaunchAppAsync(call.Signal)
                    : null,
            Reset =
                (Capabilities & (EngineCapabilities.History | EngineCapabilities.PinnedApp)) != 0
                    ? _ =>
                        Task.FromException(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "app.clearState is not supported by this engine."
                            )
                        )
                    : null,
            Storage = Capabilities.HasFlag(EngineCapabilities.State)
                ? new EngineStorage
                {
                    Get = _ =>
                        Task.FromException<EngineStorageData>(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "capturing a state is not supported by this engine."
                            )
                        ),
                    Set = (_, _) =>
                        Task.FromException(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "restoring a state is not supported by this engine."
                            )
                        ),
                }
                : null,
            Artifacts = Capabilities.HasFlag(EngineCapabilities.Screenshot)
                ? new EngineArtifacts
                {
                    Screenshot = (options, call) =>
                        OnScreenshot is { } screenshot
                            ? screenshot(options, call)
                            : Task.FromException<Blob>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "screenshots is not supported by this engine."
                                )
                            ),
                    StartVideo = Capabilities.HasFlag(EngineCapabilities.Video)
                        ? _ =>
                        {
                            Record("startVideo");
                            _recording = true;
                            return Task.CompletedTask;
                        }
                        : null,
                    StopVideo = Capabilities.HasFlag(EngineCapabilities.Video)
                        ? _ =>
                        {
                            Record("stopVideo");
                            if (!_recording)
                            {
                                return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
                            }

                            _recording = false;
                            var directory = Directory.CreateTempSubdirectory("e2e-fake-video-").FullName;
                            var file = Path.Combine(directory, "fake.webm");
                            File.WriteAllText(file, "video");
                            return Task.FromResult<IReadOnlyList<VideoSegment>>([
                                new VideoFile
                                {
                                    Data = Blob.OpenAsBlob(file, "video/webm"),
                                    StartedAt = DateTimeOffset.UtcNow.ToString("O"),
                                },
                            ]);
                        }
                        : null,
                }
                : null,
            Dispose = async _ =>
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
        };

    private async Task LaunchAppAsync(CancellationToken signal)
    {
        if (!Device)
        {
            throw new EngineException("UNSUPPORTED_CAPABILITY", "this engine does not relaunch an app");
        }

        Record("restart");
        if (OnRestart is { } restart)
        {
            await restart(signal).ConfigureAwait(false);
        }

        _launched = true;
        if (RestartLog is { } line)
        {
            _workerLog?.Invoke(line);
        }
    }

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
