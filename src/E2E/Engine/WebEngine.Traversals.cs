// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// A Chromium history move that navigates only an iframe (upstream's <c>subframeTraversals</c> and <c>movedSubframe</c> of
/// <c>chromium/page.ts</c>). Playwright's back and forward wait for the main frame, which such a move leaves where it is.
/// </summary>
public sealed partial class WebEngineAdapter
{
    private sealed class SubframeTraversals : IDisposable
    {
        private readonly object _gate = new();
        private readonly List<ICDPSession> _sessions = [];
        private readonly HashSet<string> _subframeTraversals = new(StringComparer.Ordinal);
        private readonly HashSet<string> _loaded = new(StringComparer.Ordinal);
        private readonly TaskCompletionSource _moved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private (string FrameId, string LoaderId)? _movedSubframe;

        // The move loads a new main document, whose load Playwright waits for: an iframe's history move does not end it.
        private bool _mainNavigating;

        // Set once the move is about to be requested: what the frames did while the watch attached is not the move's.
        private bool _armed;

        /// <summary>Completes once an iframe the move navigated has loaded its entry.</summary>
        public Task Moved => _moved.Task;

        /// <summary>Forgets the frames' moves so far, right before the history move is requested (upstream's <c>subframeTraversals.clear()</c>).</summary>
        public void Arm()
        {
            lock (_gate)
            {
                _subframeTraversals.Clear();
                _movedSubframe = null;
                _mainNavigating = false;
                _armed = true;
            }
        }

        /// <summary>Watches <paramref name="page"/> and each of its cross-site iframes, which report on sessions of their own.</summary>
        [SlopwatchSuppress(
            "SW003",
            "A frame with no session of its own is watched on the page's, and one that went away moves nothing"
        )]
        public static async Task<SubframeTraversals> WatchAsync(IPage page, OperationBudget budget)
        {
            var watch = new SubframeTraversals();
            try
            {
                await watch.AttachAsync(page.Context.NewCDPSessionAsync(page), true, budget).ConfigureAwait(false);
                foreach (var frame in page.Frames.Where(frame => frame != page.MainFrame))
                {
                    try
                    {
                        await watch
                            .AttachAsync(page.Context.NewCDPSessionAsync(frame), false, budget)
                            .ConfigureAwait(false);
                    }
                    catch (PlaywrightException)
                    {
                        // A frame of the page's own process has no session of its own, and one that went away moves nothing.
                    }
                }

                return watch;
            }
            catch
            {
                watch.Dispose();
                throw;
            }
        }

        private async Task AttachAsync(Task<ICDPSession> opening, bool ofPage, OperationBudget budget)
        {
            ICDPSession session;
            try
            {
                session = await budget.WithinAsync(opening).ConfigureAwait(false);
            }
            catch
            {
                // A session that opens after the move gave up is nobody's to detach but this one's.
                _ = opening
                    .ContinueWith(
                        static task => task.IsCompletedSuccessfully ? task.Result.DetachAsync() : task,
                        CancellationToken.None,
                        TaskContinuationOptions.None,
                        TaskScheduler.Default
                    )
                    .Unwrap()
                    .ContinueWith(static task => task.Exception, TaskScheduler.Default);
                throw;
            }

            lock (_gate)
            {
                _sessions.Add(session);
            }

            // The page's own main frame is Playwright's to wait for; every frame of a cross-site iframe's session is a subframe.
            string? mainFrame = null;
            if (ofPage)
            {
                var tree = await budget.WithinAsync(session.SendAsync("Page.getFrameTree")).ConfigureAwait(false);
                mainFrame = tree!.Value.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString();
            }

            session.Event("Page.frameStartedNavigating").OnEvent += (_, payload) =>
            {
                var frameId = Text(payload, "frameId");
                var type = Text(payload, "navigationType");
                lock (_gate)
                {
                    if (frameId == mainFrame)
                    {
                        _mainNavigating |= !type.Contains("sameDocument", StringComparison.OrdinalIgnoreCase);
                    }
                    else if (type.StartsWith("history", StringComparison.Ordinal))
                    {
                        _subframeTraversals.Add(frameId);
                    }
                }
            };
            session.Event("Page.frameNavigated").OnEvent += (_, payload) =>
            {
                var frame = payload!.Value.GetProperty("frame");
                var frameId = frame.GetProperty("id").GetString()!;
                var loaderId = frame.GetProperty("loaderId").GetString()!;
                lock (_gate)
                {
                    if (_subframeTraversals.Remove(frameId))
                    {
                        _movedSubframe = (frameId, loaderId);
                        if (_loaded.Contains(loaderId))
                        {
                            Complete();
                        }
                    }
                }
            };
            session.Event("Page.navigatedWithinDocument").OnEvent += (_, payload) =>
            {
                lock (_gate)
                {
                    if (
                        Text(payload, "navigationType") != "historyApi"
                        && _subframeTraversals.Remove(Text(payload, "frameId"))
                    )
                    {
                        Complete();
                    }
                }
            };
            session.Event("Page.lifecycleEvent").OnEvent += (_, payload) =>
            {
                if (Text(payload, "name") != "load")
                {
                    return;
                }

                var loaderId = Text(payload, "loaderId");
                lock (_gate)
                {
                    _loaded.Add(loaderId);
                    if (_movedSubframe?.LoaderId == loaderId)
                    {
                        Complete();
                    }
                }
            };
            session.Event("Page.frameDetached").OnEvent += (_, payload) =>
            {
                lock (_gate)
                {
                    if (Text(payload, "reason") != "swap" && _movedSubframe?.FrameId == Text(payload, "frameId"))
                    {
                        Complete();
                    }
                }
            };
            await budget.WithinAsync(session.SendAsync("Page.enable")).ConfigureAwait(false);
            await budget
                .WithinAsync(
                    session.SendAsync(
                        "Page.setLifecycleEventsEnabled",
                        new Dictionary<string, object> { ["enabled"] = true }
                    )
                )
                .ConfigureAwait(false);
        }

        // Called under _gate.
        private void Complete()
        {
            if (_armed && !_mainNavigating)
            {
                _moved.TrySetResult();
            }
        }

        private static string Text(JsonElement? payload, string name) =>
            payload is { } value && value.TryGetProperty(name, out var property) ? property.GetString() ?? "" : "";

        public void Dispose()
        {
            ICDPSession[] sessions;
            lock (_gate)
            {
                sessions = [.. _sessions];
                _sessions.Clear();
            }

            foreach (var session in sessions)
            {
                // Not awaited: a detach behind a dialog or of a frame that is gone must not hold the move.
                _ = session.DetachAsync().ContinueWith(static task => task.Exception, TaskScheduler.Default);
            }
        }
    }
}
