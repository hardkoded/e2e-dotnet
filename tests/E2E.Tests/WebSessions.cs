// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests;

/// <summary>The browser session behind an <see cref="E2ESession"/> that runs the v2 web engine, for tests that read the live page or drive it.</summary>
internal static class WebSessions
{
    public static IEngineSession WebSession(this E2ESession session) => session.TargetHandle.WebSurface!.Session;
}
