// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Agent;

/// <summary>
/// An engine whose screen keeps its tree and moves only its address, as a page does when it rewrites its URL after it renders.
/// The screen reads <c>before</c> until <see cref="Moved"/> is set, then <c>after</c> when one is given.
/// A null <c>before</c> is no location override: the inner screen's location stands, as its route does.
/// </summary>
internal sealed class LocationEngine
{
    private volatile bool _moved;

    public LocationEngine(Engine<object> inner, string? before, string? after = null)
    {
        Before = before;
        After = after;
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            return handle with
            {
                Observe = async (options, call) =>
                {
                    var seen = await observe(options, call).ConfigureAwait(false);
                    // No location of its own: the inner screen's route reads as its location, as the adapter reported it.
                    return Location is null ? seen : seen with { Location = Location };
                },
            };
        });
    }

    /// <summary>The engine, over the inner engine's.</summary>
    public Engine<object> Engine { get; }

    private string? Before { get; }

    private string? After { get; }

    /// <summary>Whether the address has moved on to <c>after</c>. Set by the judge's callback, read by the engine's observations.</summary>
    public bool Moved
    {
        get => _moved;
        set => _moved = value;
    }

    /// <summary>The address the screen is at now, or null when the engine reports none.</summary>
    public string? Location => Moved && After is not null ? After : Before;
}
