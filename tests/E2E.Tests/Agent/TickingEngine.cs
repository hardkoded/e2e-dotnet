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

    private readonly EngineHandle _inner;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public TickingEngine(IEngine inner)
    {
        _inner = E2E.Engine.EngineHandleAdapter.ToHandle(inner);
        Handle = EngineHandleWrap.Wrap(_inner, spec => spec with { StartAttempt = context =>
                {
                    _clock.Restart();
                    EngineHandleWrap.BindStart(_inner, context);
                    return _inner.StartAttempt!(context);
                }, Observe = async (context, options) =>
                {
                    var seen = await _inner.Observe!(context, options).ConfigureAwait(false);
                    var ticks = (long)(_clock.Elapsed / Tick);
                    return seen with { Location = "https://app.test/ticking?clock=" + ticks };
                }, Session = _inner.Session is { } session
                    ? session with
                    {
                        Open = session.Open is null
                            ? null
                            : async (url, context) =>
                            {
                                _clock.Restart();
                                await session.Open(url, context).ConfigureAwait(false);
                            },
                    }
                    : null });
    }

    /// <summary>The handle of this engine, over the inner engine's.</summary>
    public EngineHandle Handle { get; }
}
