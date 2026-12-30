// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>
/// A v2 engine that counts its runtimes and handles: upstream's <c>createFakeEngine</c> where a test needs each launch to start a runtime of its
/// own (<c>start</c>), or to see what happens when the start or a handle's open outlasts the launch timeout.
/// </summary>
internal sealed class RuntimeFake
{
    private int _starts;
    private int _opens;
    private int _closes;
    private int _disposes;

    public RuntimeFake() =>
        Engine = new Engine<object>
        {
            Name = "fake",
            Version = "1",
            Platform = "fake",
            AppIdentity = (_, _) => "test-app",
            Prepare = _ =>
            {
                Record("prepare");
                return Task.FromResult(
                    new EnginePrepareResult<object>
                    {
                        Dispose = _ =>
                        {
                            Record("prepare.dispose");
                            return Task.CompletedTask;
                        },
                    }
                );
            },
            Start = async options =>
            {
                Interlocked.Increment(ref _starts);
                if (OnStart is { } onStart)
                {
                    await onStart(options.Signal);
                }

                return new EngineWorker
                {
                    Open = async opening =>
                    {
                        Interlocked.Increment(ref _opens);
                        if (OnOpen is { } onOpen)
                        {
                            await onOpen(opening.Signal);
                        }

                        return new EngineSessionHandle
                        {
                            Dispose = _ =>
                            {
                                Interlocked.Increment(ref _closes);
                                return Task.CompletedTask;
                            },
                        };
                    },
                    Dispose = _ =>
                    {
                        Interlocked.Increment(ref _disposes);
                        OnDispose?.Invoke();
                        return Task.CompletedTask;
                    },
                };
            },
        };

    public Engine<object> Engine { get; }

    private readonly List<string> _events = [];

    /// <summary>The prepares and prepare releases, in order. Upstream's <c>events</c>.</summary>
    public IReadOnlyList<string> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    private void Record(string name)
    {
        lock (_events)
        {
            _events.Add(name);
        }
    }

    /// <summary>Runs as the runtime starts, with the start's token.</summary>
    public Func<CancellationToken, Task>? OnStart { get; init; }

    /// <summary>Runs as a handle opens, with the open's token.</summary>
    public Func<CancellationToken, Task>? OnOpen { get; init; }

    /// <summary>Runs as the runtime is disposed of; throw to fail it.</summary>
    public Action? OnDispose { get; init; }

    public int Starts => Volatile.Read(ref _starts);

    public int Opens => Volatile.Read(ref _opens);

    public int Closes => Volatile.Read(ref _closes);

    public int Disposes => Volatile.Read(ref _disposes);
}
