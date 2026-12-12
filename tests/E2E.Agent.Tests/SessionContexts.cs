// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Agent.Tests;

/// <summary>The web context of a session, with the members of the deprecated <c>browser</c> fixture flat on it. .NET-only test helper.</summary>
internal static class SessionContexts
{
    /// <summary>The session's <see cref="WebContext"/>; throws when its target is not a web one.</summary>
    public static WebContext Web(this E2ESession session) =>
        session.Context.Context as WebContext
        ?? throw new InvalidOperationException("The session's target is not a web target.");
}
