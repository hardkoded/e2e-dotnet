// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Reports;

namespace E2E.Tests.RunEvents;

/// <summary>
/// The <c>notice</c> events of the flow that made it, as a test of upstream reads them through <c>onEvent</c>. The port's events are the
/// process's, and tests run side by side, so what another test's flow emits is left out.
/// </summary>
internal sealed class NoticeCapture : IDisposable
{
    private static readonly AsyncLocal<object?> Flow = new();

    private readonly ConcurrentQueue<RunEvent> _events = new();
    private readonly IDisposable _subscription;

    public NoticeCapture()
    {
        var flow = new object();
        Flow.Value = flow;
        _subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("notices", runEvent =>
            {
                if (ReferenceEquals(Flow.Value, flow))
                {
                    _events.Enqueue(runEvent);
                }
            }));
    }

    public IReadOnlyList<NoticeEvent> Notices => [.. _events.Select(each => each.Fact).OfType<NoticeEvent>()];

    /// <summary>Every event of the flow, the envelope included.</summary>
    public IReadOnlyList<RunEvent> Events => [.. _events];

    public void Dispose() => _subscription.Dispose();
}
