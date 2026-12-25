// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

public sealed partial class WebEngineAdapter
{
    private sealed partial class WebSession : IRequestTrackingSession
    {
        /// <summary>The attempt's <c>trackRequests</c> trackers, fed by every context it opens (upstream's <c>requestTrackers</c>).</summary>
        public RequestTrackerHub RequestTrackers { get; }
    }
}
