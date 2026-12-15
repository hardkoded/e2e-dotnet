// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>Which frames of a page a <see cref="DocumentWatch"/> listens to (upstream's <c>frames: 'main' | 'every'</c>).</summary>
internal enum WatchedFrames
{
    /// <summary>A navigation or detach of any frame counts.</summary>
    Every,

    /// <summary>Only the main frame's navigation counts, for a read of the main frame's document alone.</summary>
    Main,
}

/// <summary>
/// Watching a page for the documents it replaces while a capture or a page call reads one (upstream's <c>web/src/document-watch.ts</c>).
/// Watches a page until disposed for a frame that commits a new document or detaches, either of which replaces a document a capture is
/// reading (upstream's <c>watchDocuments</c>). A same-document navigation counts too: the page does not tell the two apart here.
/// </summary>
internal sealed class DocumentWatch : IDisposable
{
    /// <summary>
    /// How long a screenshot or a page call waits for the navigation event after Playwright has already reported the document's context
    /// destroyed (upstream's <c>NAVIGATION_EVENT_GRACE_MS</c>). The event is already in flight by then, so a short wait tells a real
    /// navigation from an error that only looks like one.
    /// </summary>
    public const int NavigationEventGraceMs = 250;

    private readonly IPage _page;
    private readonly WatchedFrames _frames;
    private readonly TaskCompletionSource _signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _replaced;

    public DocumentWatch(IPage page, WatchedFrames frames = WatchedFrames.Every)
    {
        _page = page;
        _frames = frames;
        page.FrameNavigated += Mark;
        page.FrameDetached += Mark;
    }

    public bool Replaced => _replaced;

    /// <summary>Completes when a document has been replaced, or after <paramref name="timeout"/> if none was. An aborted caller ends the wait; the caller sees the cancellation itself.</summary>
    public async Task WhenReplacedAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (_replaced || timeout <= TimeSpan.Zero)
        {
            return;
        }

        // A timeout or an aborted caller only ends the wait: the caller reads Replaced, and sees its own cancellation.
        await _signal
            .Task.WaitAsync(timeout, cancellationToken)
            .ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
            .ConfigureAwait(false);
    }

    public void Dispose()
    {
        _page.FrameNavigated -= Mark;
        _page.FrameDetached -= Mark;
    }

    private void Mark(object? sender, IFrame frame)
    {
        if (_frames == WatchedFrames.Main && frame != _page.MainFrame)
        {
            return;
        }

        _replaced = true;
        _signal.TrySetResult();
    }
}
