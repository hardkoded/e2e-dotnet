// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;

namespace E2E.Tests.Agent;

/// <summary>
/// An engine whose screen never holds still: every observation differs from the one before, the way a progress counter or a live
/// timestamp does (upstream's <c>/ticking</c> testbed page). The address carries a clock that ticks every 200 ms once the page is opened.
/// </summary>
internal sealed class TickingEngine
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(200);

    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public TickingEngine(Engine<object> inner)
    {
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            _clock.Restart();
            var observe = handle.Observe!;
            var navigate = handle.Navigate;
            return handle with
            {
                Observe = async (options, call) =>
                {
                    var seen = await observe(options, call).ConfigureAwait(false);
                    var ticks = (long)(_clock.Elapsed / Tick);
                    return seen with { Location = "https://app.test/ticking?clock=" + ticks };
                },
                Navigate = navigate is null
                    ? null
                    : async (options, call) =>
                    {
                        _clock.Restart();
                        await navigate(options, call).ConfigureAwait(false);
                    },
            };
        });
    }

    /// <summary>The engine, over the inner engine's.</summary>
    public Engine<object> Engine { get; }
}
