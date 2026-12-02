// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Cli.Tests.Helpers;

/// <summary>
/// An engine for the session host tests, as upstream's <c>createFakeEngine</c>: one button, a screen that can fail
/// or be held, and counts of the attempts it started and ended. It declares no scroll, history, or screenshot.
/// </summary>
internal sealed class FakeEngine : IEngine
{
    private int _started;
    private int _disposed;
    private int _performed;
    private int _observed;
    private readonly List<string> _operations = [];

    public string Platform => PlatformName;

    /// <summary>The platform the engine reports. Upstream's <c>createFakeEngine</c> takes a <c>platform</c> too.</summary>
    public string PlatformName { get; init; } = "web";

    /// <summary>The name of the one button the fake screen shows. Null keeps "Greet" on a device and "Submit" otherwise.</summary>
    public string? ButtonName { get; init; }

    public string Version => "1.0.0";

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | Also
        | (Device ? EngineCapabilities.PinnedApp : 0);

    /// <summary>
    /// A device with a pinned app: it pins an app, opens no URL, and <c>RestartAsync</c> launches the app, which shows one button, "Greet".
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

    /// <summary>The locator action kinds the engine declares. Null declares every kind, as an engine that says nothing does.</summary>
    public IReadOnlyCollection<string>? Kinds { get; init; }

    /// <summary>The pointer kinds the engine takes at a bare point.</summary>
    public IReadOnlyCollection<string> Pointer { get; init; } = [];

    /// <summary>Capabilities the engine declares beyond the base four.</summary>
    public EngineCapabilities Also { get; init; }

    /// <summary>Runs when the engine starts an attempt; a throw fails the start.</summary>
    public Action? OnStart { get; init; }

    /// <summary>Runs on every look at the screen; a throw fails it.</summary>
    public Action? OnObserve { get; init; }

    /// <summary>Runs on every navigation; the navigation waits for the task it returns.</summary>
    public Func<Task>? OnNavigate { get; init; }

    /// <summary>Runs when a device launches its app; the launch waits for the task it returns.</summary>
    public Func<CancellationToken, Task>? OnRestart { get; init; }

    /// <summary>Runs when an attempt's engine session is disposed; the dispose waits for the task it returns.</summary>
    public Func<Task>? OnDispose { get; init; }

    /// <summary>When set, answers a locator, given the budget left; otherwise the engine resolves it over its observation.</summary>
    public Func<LocatorExpression, TimeSpan, IReadOnlyList<SemanticNode>>? Locate { get; init; }

    public int AttemptsStarted => Volatile.Read(ref _started);

    public int Disposes => Volatile.Read(ref _disposed);

    /// <summary>How many actions reached the engine.</summary>
    public int Actions => Volatile.Read(ref _performed);

    /// <summary>How many looks at the screen reached the engine.</summary>
    public int Observations => Volatile.Read(ref _observed);

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OnStart?.Invoke();
        Interlocked.Increment(ref _started);
        return Task.FromResult<IEngineSession>(new Session(this, options.ArtifactsDir));
    }

    private void Record(string operation)
    {
        lock (_operations)
        {
            _operations.Add(operation);
        }
    }

    private sealed class Session(FakeEngine engine, string? artifactsDir) : IEngineSession
    {
        private bool _launched;
        private bool _recording;

        public Task StartVideoAsync(CancellationToken cancellationToken)
        {
            engine.Record("startVideo");
            _recording = true;
            return Task.CompletedTask;
        }

        /// <summary>Writes <c>video/fake.webm</c> in the attempt's directory, as upstream's fake engine does, and hands it back.</summary>
        public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken)
        {
            engine.Record("stopVideo");
            if (!_recording)
            {
                return Task.FromResult<IReadOnlyList<VideoSegment>>([]);
            }

            _recording = false;
            var directory = Path.Combine(artifactsDir!, "video");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "fake.webm"), "video");
            return Task.FromResult<IReadOnlyList<VideoSegment>>([
                new VideoFile { Path = "video/fake.webm", StartedAt = DateTimeOffset.UtcNow.ToString("O") },
            ]);
        }

        public IReadOnlyCollection<string> ActionKinds => engine.Kinds ?? EngineActionKinds.Locator;

        public IReadOnlyCollection<string> PointerActionKinds => engine.Pointer;

        public string Route { get; private set; } = "/";

        public async Task OpenAsync(string url, CancellationToken cancellationToken)
        {
            if (engine.OnNavigate is { } navigate)
            {
                await navigate().WaitAsync(cancellationToken);
            }

            Route = Routes(url);
        }

        public async Task RestartAsync(CancellationToken cancellationToken)
        {
            if (!engine.Device)
            {
                throw new EngineException("UNSUPPORTED_CAPABILITY", "this engine does not relaunch an app");
            }

            engine.Record("restart");
            if (engine.OnRestart is { } restart)
            {
                await restart(cancellationToken);
            }

            _launched = true;
        }

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref engine._observed);
            engine.OnObserve?.Invoke();
            if (engine.Device)
            {
                engine.Record("observe");
                if (!_launched)
                {
                    throw new EngineException("APP_NOT_OPEN", "the app is not open");
                }

                return Task.FromResult(
                    new Observation
                    {
                        Route = Route,
                        Roots =
                        [
                            EngineHandleAdapter.ToNode(
                                new SemanticNode
                                {
                                    Ref = "k-0",
                                    Role = "root",
                                    Children =
                                    [
                                        new SemanticNode
                                        {
                                            Ref = "k-1",
                                            Role = "button",
                                            Name = engine.ButtonName ?? "Greet",
                                        },
                                    ],
                                }
                            ),
                        ],
                    }
                );
            }

            return Task.FromResult(
                new Observation
                {
                    Route = Route,
                    Roots =
                    [
                        EngineHandleAdapter.ToNode(
                            new SemanticNode
                            {
                                Ref = "k-0",
                                Role = "root",
                                Children =
                                [
                                    new SemanticNode
                                    {
                                        Ref = "k-1",
                                        Role = "button",
                                        Name = engine.ButtonName ?? "Submit",
                                    },
                                    new SemanticNode
                                    {
                                        Ref = "k-2",
                                        Role = "textbox",
                                        Name = "Table",
                                    },
                                ],
                            }
                        ),
                    ],
                }
            );
        }

        public Task<IReadOnlyList<EngineNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            engine.Locate is { } locate
                ? Task.FromResult<IReadOnlyList<EngineNode>>([
                    .. locate(expression, timeout).Select(EngineHandleAdapter.ToNode),
                ])
                : LocateOverObservationAsync(expression, cancellationToken);

        private async Task<IReadOnlyList<EngineNode>> LocateOverObservationAsync(
            LocatorExpression expression,
            CancellationToken cancellationToken
        ) =>
            [
                .. ExpressionResolution
                    .ResolveExpression(
                        expression,
                        [.. (await ObserveAsync(cancellationToken).ConfigureAwait(false)).Roots.Select(SemanticNode.Of)]
                    )
                    .Select(EngineHandleAdapter.ToNode),
            ];

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref engine._performed);
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public async ValueTask DisposeAsync()
        {
            if (engine.OnDispose is { } dispose)
            {
                await dispose();
            }

            Interlocked.Increment(ref engine._disposed);
        }

        private static string Routes(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? absolute.PathAndQuery : url;
    }
}
