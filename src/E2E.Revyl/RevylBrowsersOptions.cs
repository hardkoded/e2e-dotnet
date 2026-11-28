// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Revyl;

/// <summary>Every option <see cref="RevylBrowsers"/> takes (upstream <c>RevylBrowsersOptions</c>).</summary>
public sealed record RevylBrowsersOptions
{
    /// <summary>Id of the Revyl web app the sessions run under.</summary>
    public required string App { get; init; }

    /// <summary>
    /// <c>http(s)</c> URL each session opens on, registered as a build of <see cref="App"/>. Revyl checks it loads before the
    /// session is ready, and the test then goes to the target's <c>App.Url</c> as on any browser.
    /// </summary>
    public required string Url { get; init; }

    /// <summary>CSS viewport each session opens with, 1280 by 800 (Revyl's default) when null. The browser keeps it for the session.</summary>
    public WebViewport? Viewport { get; init; }

    /// <summary>Seconds without activity before Revyl ends a session the run left open; 600 when null.</summary>
    public int? IdleTimeoutSeconds { get; init; }
}
