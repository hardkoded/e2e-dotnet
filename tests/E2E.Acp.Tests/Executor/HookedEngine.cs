// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Acp.Tests.Executor;

/// <summary>
/// The document engine with a hook on its observations, for a test that ends a step while the executor reads the screen: the C# shape of
/// upstream's <c>ctx.observe</c> mock that aborts the step.
/// </summary>
internal sealed class HookedEngine
{
    private int _observations;
    private Task? _hold;

    public HookedEngine(Engine<object> inner)
    {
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
            Sibling = inner.Sibling is { } sibling ? () => new HookedEngine(sibling()).Engine : null,
            Prepare = inner.Prepare,
            Start = inner.Start is { } start
                ? async options =>
                {
                    var worker = await start(options).ConfigureAwait(false);
                    return new EngineWorker
                    {
                        Open = async open => Wrap(await worker.Open(open).ConfigureAwait(false)),
                        Dispose = worker.Dispose,
                    };
                }
                : null,
        };
    }

    /// <summary>The engine whose opened handles hook their observations.</summary>
    public Engine<object> Engine { get; }

    /// <summary>Runs on the observation that follows <see cref="After"/> others, before it answers.</summary>
    public Func<Task>? OnObserve { get; set; }

    public int After { get; set; }

    /// <summary>When set, the observations that follow it wait for it before they answer: upstream's <c>ctx.observe</c> mock that holds the screen.</summary>
    public Task? Hold
    {
        get => Volatile.Read(ref _hold);
        set => Volatile.Write(ref _hold, value);
    }

    /// <summary>How many observations the engine took.</summary>
    public int Observations => Volatile.Read(ref _observations);

    private EngineSessionHandle Wrap(EngineSessionHandle handle)
    {
        var observe = handle.Observe!;
        return handle with
        {
            Observe = async (options, call) =>
            {
                if (Interlocked.Increment(ref _observations) > After && OnObserve is { } hook)
                {
                    OnObserve = null;
                    await hook().ConfigureAwait(false);
                }

                if (Hold is { } hold)
                {
                    await hold.ConfigureAwait(false);
                }

                return await observe(options, call).ConfigureAwait(false);
            },
        };
    }
}
