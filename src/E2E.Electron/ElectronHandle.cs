// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// One handle the Electron worker opened: an <see cref="ElectronSurface"/> over an app process of its own, on a user-data directory of its own, as the
/// <see cref="EngineSessionHandle"/> contract v2 reads it. Port of upstream's <c>electronHandle(surface)</c> (<c>engine.ts</c>) with the surface's
/// <c>released</c> callback and <c>onEvent</c> options; .NET-only holder: C# has no free functions, and the attempt's sinks need a home that outlives
/// <c>Open</c>.
/// </summary>
internal sealed class ElectronHandle
{
    /// <summary>What <c>perform</c> honors: every locator action and the input-only kinds, taps with modifiers. Upstream's <c>ACTIONS</c>.</summary>
    private static readonly EngineActions s_actions = new()
    {
        Kinds = [.. EngineActionKinds.Locator, "blur", "multiTap", "setInputFilePayloads"],
        Modifiers = true,
    };

    private readonly ElectronSurface _surface;
    private readonly EngineOpenOptions _opening;
    private readonly Action<ElectronHandle> _released;
    private readonly string _attemptId;
    private string? _artifactsDir;
    private int _disposed;

    public ElectronHandle(ElectronSurface surface, EngineOpenOptions opening, Action<ElectronHandle> released)
    {
        _surface = surface;
        _opening = opening;
        _released = released;
        _attemptId = opening.AttemptId ?? Guid.NewGuid().ToString("N");
    }

    /// <summary>Starts the attempt on the surface and returns the handle that drives it. A start that fails leaves the handle for its owner to dispose.</summary>
    public async Task<EngineSessionHandle> StartAsync()
    {
        _artifactsDir = Directory.CreateTempSubdirectory("e2e-electron-artifacts-").FullName;
        try
        {
            await StartSurfaceAsync().ConfigureAwait(false);
        }
        catch
        {
            RemoveArtifacts();
            throw;
        }

        return Build();
    }

    private Task StartSurfaceAsync() =>
        _surface.StartAttemptAsync(
            new EngineAttemptContext
            {
                AttemptId = _attemptId,
                ArtifactsDir = _artifactsDir!,
                Signal = _opening.Signal,
                ResolveSecret = (_, _) =>
                    throw new ConfigurationException("POLICY_DENIED", "an electron engine holds no secrets"),
                AppLog = entry =>
                {
                    if (EventOf(entry) is { } engineEvent)
                    {
                        Emit(engineEvent);
                    }
                },
                Navigation = line => Emit(new EngineEvent.Navigation(line)),
                Environment = _ => { },
                Download = download =>
                {
                    Emit(new EngineEvent.Download(Blob.OpenAsBlob(download.Path), download.SuggestedFilename));
                    return Task.CompletedTask;
                },
                Screen = _opening.Traced ? snapshot => Emit(new EngineEvent.Snapshot(snapshot)) : null,
                OnEvent = _opening.OnEvent,
                Overrides = _opening.Overrides,
            }
        );

    /// <summary>Ends the attempt: the app is quit, its data removed. Upstream's <c>surface.dispose</c> with its <c>released</c> callback.</summary>
    public async Task DisposeAsync(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            await _surface
                .DisposeAsync(
                    new EngineDisposeContext
                    {
                        CleanupTimeout = options.Timeout ?? Time.Unbounded,
                        Signal = options.Signal,
                        ReuseSignal = options.ReuseSignal,
                    }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            try
            {
                _released(this);
            }
            finally
            {
                RemoveArtifacts();
            }
        }
    }

    private void RemoveArtifacts()
    {
        if (_artifactsDir is not { } directory)
        {
            return;
        }

        try
        {
            Directory.Delete(directory, true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceInformation($"Electron artifacts directory not removed: {cause.Message}");
        }
    }

    private void Emit(EngineEvent engineEvent) => _opening.OnEvent?.Invoke(engineEvent);

    private OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, null, _attemptId);

    /// <summary>One line the app logged as the event upstream's surface reports it with; null for a source the engine has no event for.</summary>
    private static EngineEvent? EventOf(AppLogEntry entry) =>
        entry.Source switch
        {
            AppLogSource.Console => new EngineEvent.Console(
                entry.Level,
                entry.Text,
                entry.Location,
                entry.ScreenId,
                entry.FirstScreen,
                entry.TraceOnly
            ),
            AppLogSource.Error => new EngineEvent.PageError(
                entry.Text,
                entry.Error,
                entry.ScreenId,
                entry.FirstScreen,
                entry.TraceOnly
            ),
            AppLogSource.System => new EngineEvent.System(entry.Level, entry.Text),
            AppLogSource.Network when entry.Request is { } request => new EngineEvent.Network(
                request.Method,
                request.Url,
                request.Status,
                null,
                request.Error
            ),
            _ => null,
        };

    /// <summary>
    /// The handle over the surface: a plain record of its operations, so core reads its capabilities off what it declares and nothing else.
    /// Upstream's <c>electronHandle(surface)</c>, which its unit tests call on a surface no attempt started.
    /// </summary>
    internal EngineSessionHandle Build() =>
        new()
        {
            Observe = (options, call) => _surface.ObserveAsync(Operation(call), options),
            Locate = (expression, call) => _surface.LocateAsync(expression, Operation(call)),
            Perform = (node, action, call) => _surface.PerformAsync(node, action, Operation(call)),
            Actions = s_actions,
            PerformAt = (point, action, call) => _surface.PerformAtAsync(point, action, Operation(call)),
            PointerActions = new EnginePointerActions { Kinds = EngineActionKinds.Pointer },
            // Each window's console calls and uncaught errors, and the main process's console.
            Logs = true,
            Errors = true,
            DomClasses = true,
            MeasureViewportIntersection = (node, call) => _surface.ViewportIntersectionAsync(node, Operation(call)),
            Info = _ => Task.FromResult<IReadOnlyDictionary<string, string>>(_surface.Info()),
            // No `Navigate`: an Electron app loads its own pages, so the runner serves `app.open()` with `Restart`, a fresh launch.
            OpenApp = (options, call) => _surface.OpenAppAsync(options, Operation(call)),
            Back = call => _surface.BackAsync(Operation(call)),
            Restart = call => _surface.RestartAsync(Operation(call)),
            CloseApp = call => _surface.CloseAppAsync(Operation(call)),
            Reset = call => _surface.ResetAsync(Operation(call)),
            Flush = call => _surface.SettleAttemptAsync(new EngineCleanupContext(call.Signal, call.Timeout)),
            Keyboard = new EngineKeyboard
            {
                Type = (options, call) => _surface.TypeTextAsync(options.Text, options.Replace, Operation(call)),
                Press = (options, call) =>
                    _surface.PressKeyAsync(
                        options.Modifiers is { Count: > 0 } modifiers
                            ? string.Join('+', modifiers.Select(modifier => modifier.ToString()).Append(options.Key))
                            : options.Key,
                        Operation(call)
                    ),
            },
            // No `Open`: only the app opens a window.
            Screens = new EngineScreens
            {
                List = call => _surface.ScreensAsync(Operation(call)),
                Focus = (target, call) =>
                    _surface.ActivateWindowAsync(_surface.ScreenWindow(target.Id), Operation(call)),
                Close = (target, call) =>
                    _surface.CloseWindowAsync(
                        _surface.ScreenWindow(target.Id, allowFailedTouch: true),
                        Operation(call)
                    ),
                Url = call =>
                {
                    var operation = Operation(call);
                    return _surface.ScreenUrlAsync(operation.Screen, operation);
                },
                Title = call =>
                {
                    var operation = Operation(call);
                    return _surface.ScreenTitleAsync(operation.Screen, operation);
                },
            },
            Artifacts = new EngineArtifacts
            {
                // Chromium paints the whole page past the viewport, and the masks with it.
                Screenshot = (options, call) => _surface.ScreenshotAsync(Operation(call), options),
                StartVideo = call => _surface.StartVideoAsync(Operation(call)),
                StopVideo = _ => _surface.StopVideoAsync(),
            },
            Extend = (step, screen) => ElectronExtension.Create(_surface, step, screen, _attemptId),
            Dispose = options => DisposeAsync(options),
        };
}
