// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary><c>App</c> on a web target. A <see cref="WebEngine"/> target always declares <c>app.url</c>, so <see cref="BaseUrl"/> is always set. Upstream's <c>WebApp</c> (<c>web/fixtures.ts</c>).</summary>
public sealed class WebApp : App
{
    internal WebApp(
        ITargetSession session,
        string baseUrl,
        Func<CancellationToken> token,
        StepRecorder? steps,
        bool pinnedApp,
        string target,
        bool hasAppIdentity = false
    )
        : base(session, baseUrl, token, steps, pinnedApp, target, hasAppIdentity) { }

    /// <summary>The target's <c>app.url</c> with the run's port and no trailing slash: <c>$"{app.BaseUrl}/api/users"</c>.</summary>
    public new string BaseUrl => base.BaseUrl!;
}

/// <summary>
/// What a context on a <see cref="WebEngine"/> holds beside <c>Screen</c>: <see cref="App"/> with its
/// <see cref="WebApp.BaseUrl"/> always set. Read it from <c>context.Members&lt;WebFixtures&gt;()</c> after a typed
/// <c>Launch.LaunchAsync&lt;WebFixtures&gt;</c>. Upstream's <c>WebFixtures</c> (<c>web/fixtures.ts</c>).
/// </summary>
public sealed class WebFixtures
{
    internal WebFixtures(WebApp app)
    {
        App = app;
    }

    /// <summary>The app, with its base URL always set.</summary>
    public WebApp App { get; }
}
