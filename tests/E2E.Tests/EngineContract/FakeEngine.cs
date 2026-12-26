// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineContract;

/// <summary>One engine call as the fake engine saw it: the member and what the call carried about itself.</summary>
internal sealed record RecordedCall(string Method, bool Cancelled, E2E.Engine.EngineCall Call);

/// <summary>
/// The tests' <c>createFakeEngine</c> (<c>tests/helpers/fake-engine.ts</c>): a document engine whose opened handle records every call,
/// with the hooks upstream's fake takes (<c>onNavigate</c>, <c>onDispose</c>) and the counts its <c>stats()</c> keeps.
/// </summary>
internal sealed class FakeEngine
{
    private readonly Engine<object> _inner;
    private readonly byte _shade;
    private readonly List<RecordedCall> _calls = [];
    private int _started;
    private int _disposed;

    public FakeEngine(Engine<object> inner, byte shade = 255)
    {
        _inner = inner;
        _shade = shade;
        Engine = new Engine<object>
        {
            Name = inner.Name,
            Version = inner.Version,
            Platform = inner.Platform,
            Secrets = inner.Secrets,
            AppIdentity = inner.AppIdentity,
            Validate = inner.Validate,
            Doctor = inner.Doctor,
            ReplayProfile = inner.ReplayProfile,
            Sibling = inner.Sibling is { } sibling ? () => new FakeEngine(sibling(), _shade).Engine : null,
            Prepare = inner.Prepare,
            Start = inner.Start is { } start
                ? async options =>
                {
                    var worker = await start(options).ConfigureAwait(false);
                    return new EngineWorker
                    {
                        Open = async open =>
                        {
                            Interlocked.Increment(ref _started);
                            lock (AttemptIds)
                            {
                                AttemptIds.Add(open.AttemptId);
                            }

                            return Wrap(await worker.Open(open).ConfigureAwait(false));
                        },
                        Dispose = worker.Dispose,
                    };
                }
                : null,
        };
    }

    /// <summary>The engine whose opened handles record every call.</summary>
    public Engine<object> Engine { get; }

    /// <summary>Runs before the engine opens a URL (upstream's <c>onNavigate</c>); throw to fail the navigation.</summary>
    public Action<string>? OnNavigate { get; init; }

    /// <summary>Runs when an attempt's engine session is disposed (upstream's <c>onEndAttempt</c>); throw to fail the release.</summary>
    public Action? OnDispose { get; init; }

    /// <summary>The attempt id of each open, in order.</summary>
    public List<string?> AttemptIds { get; } = [];

    /// <summary>The engine calls so far, in order.</summary>
    public IReadOnlyList<RecordedCall> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>The engine sessions started (upstream's <c>attemptsStarted</c>).</summary>
    public int Started => Volatile.Read(ref _started);

    /// <summary>The engine sessions disposed (upstream's <c>attemptsEnded</c>).</summary>
    public int Disposed => Volatile.Read(ref _disposed);

    public string Name => _inner.Name;

    public string Platform => _inner.Platform;

    public string Version => _inner.Version;

    private EngineSessionHandle Wrap(EngineSessionHandle handle)
    {
        var observe = handle.Observe!;
        var locate = handle.Locate!;
        var perform = handle.Perform!;
        var navigate = handle.Navigate!;
        return handle with
        {
            Observe = (options, call) =>
            {
                Record("observe", call);
                return observe(options, call);
            },
            Locate = (expression, call) =>
            {
                Record("locate", call);
                return locate(expression, call);
            },
            Perform = (nodeRef, action, call) =>
            {
                Record("perform", call);
                return perform(nodeRef, action, call);
            },
            Navigate = (options, call) =>
            {
                Record("navigate", call);
                OnNavigate?.Invoke(options.Url);
                return navigate(options, call);
            },
            Back = handle.Back is { } back
                ? call =>
                {
                    Record("back", call);
                    return back(call);
                }
                : null,
            Restart = handle.Restart is { } restart
                ? call =>
                {
                    Record("restart", call);
                    return restart(call);
                }
                : null,
            Reset = handle.Reset is { } reset
                ? call =>
                {
                    Record("reset", call);
                    return reset(call);
                }
                : null,
            Keyboard = handle.Keyboard is { } keyboard
                ? new EngineKeyboard
                {
                    Type = keyboard.Type is { } type
                        ? (options, call) =>
                        {
                            Record("type", call);
                            return type(options, call);
                        }
                        : null,
                    Press = keyboard.Press is { } press
                        ? (options, call) =>
                        {
                            Record("press", call);
                            return press(options, call);
                        }
                        : null,
                    Dismiss = keyboard.Dismiss is { } dismiss
                        ? call =>
                        {
                            Record("dismiss", call);
                            return dismiss(call);
                        }
                        : null,
                }
                : null,
            Artifacts = new EngineArtifacts
            {
                Screenshot = (options, call) =>
                {
                    Record("screenshot", call);
                    return Task.FromResult(Blob.FromBytes(Agent.ScreenshotEngine.Png(_shade), "image/png"));
                },
                StartVideo = handle.Artifacts?.StartVideo,
                StopVideo = handle.Artifacts?.StopVideo,
            },
            Dispose = options =>
            {
                Interlocked.Increment(ref _disposed);
                return DisposeAttemptAsync(handle.Dispose!, options);
            },
        };
    }

    private async Task DisposeAttemptAsync(Func<EngineDisposeOptions, Task> inner, EngineDisposeOptions options)
    {
        await inner(options).ConfigureAwait(false);
        OnDispose?.Invoke();
    }

    private void Record(string method, E2E.Engine.EngineCall call)
    {
        lock (_calls)
        {
            _calls.Add(new RecordedCall(method, call.Signal.IsCancellationRequested, call));
        }
    }
}
