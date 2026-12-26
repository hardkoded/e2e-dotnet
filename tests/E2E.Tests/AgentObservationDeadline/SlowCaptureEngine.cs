// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentObservationDeadline;

/// <summary>A document engine whose every capture after a swipe takes a while, and that counts those captures.</summary>
internal sealed class SlowCaptureEngine
{
    private readonly TimeSpan _captureTime;
    private volatile bool _scrolled;
    private int _captures;
    private string? _rootId;

    public SlowCaptureEngine(DocumentWorld world, TimeSpan captureTime)
    {
        _captureTime = captureTime;
        var inner = E2E.Engine.DocumentEngine.Create(world);
        Engine = EngineDefinitionWrap.Wrap(inner, handle =>
        {
            var observe = handle.Observe!;
            var locate = handle.Locate!;
            var perform = handle.Perform!;
            return handle with
            {
                Observe = async (options, call) =>
                {
                    await DelayAsync(call.Signal).ConfigureAwait(false);
                    var snapshot = await observe(options, call).ConfigureAwait(false);
                    _rootId = snapshot.Root.Ref.Id;
                    return snapshot;
                },
                Locate = async (expression, call) =>
                {
                    await DelayAsync(call.Signal).ConfigureAwait(false);
                    return await locate(expression, call).ConfigureAwait(false);
                },
                Perform = (nodeRef, action, call) =>
                {
                    if (action is LocatorAction.Swipe && nodeRef.Id == _rootId)
                    {
                        _scrolled = true;
                    }

                    return perform(nodeRef, action, call);
                },
            };
        });

        async Task DelayAsync(CancellationToken signal)
        {
            if (_scrolled)
            {
                Interlocked.Increment(ref _captures);
                await Task.Delay(_captureTime, signal).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The engine, over the document engine's.</summary>
    public Engine<object> Engine { get; }

    /// <summary>The captures taken after the swipe.</summary>
    public int Captures => Volatile.Read(ref _captures);
}
