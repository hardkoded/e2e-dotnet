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
        var inner = E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(world));
        Handle = EngineHandleWrap.Wrap(inner, spec => spec with { Observe = async (context, options) =>
                {
                    var snapshot = await CaptureAsync(context, options).ConfigureAwait(false);
                    _rootId = snapshot.Root.Ref.Id;
                    return snapshot;
                }, Locate = async (expression, context) =>
                {
                    await CaptureAsync(context, null).ConfigureAwait(false);
                    return await inner.Locate!(expression, context).ConfigureAwait(false);
                }, Perform = (nodeRef, action, context) =>
                {
                    if (action is LocatorAction.Swipe && nodeRef.Id == _rootId)
                    {
                        _scrolled = true;
                    }

                    return inner.Perform!(nodeRef, action, context);
                } });

        async Task<EngineSnapshot> CaptureAsync(OperationContext context, ObserveOptions? options)
        {
            if (_scrolled)
            {
                Interlocked.Increment(ref _captures);
                await Task.Delay(_captureTime, context.Signal).ConfigureAwait(false);
            }

            return await inner.Observe!(context, options).ConfigureAwait(false);
        }
    }

    /// <summary>The handle of this engine, over the document engine's.</summary>
    public EngineHandle Handle { get; }

    /// <summary>The captures taken after the swipe.</summary>
    public int Captures => Volatile.Read(ref _captures);
}
