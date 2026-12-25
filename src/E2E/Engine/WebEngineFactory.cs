// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The web engine for e2e. <see cref="Create"/> is upstream's <c>web()</c> (<c>web/engine.ts</c>): an engine handle built by
/// <see cref="EngineManifest.DefineEngine"/>. <see cref="WebEngineAdapter"/> holds its implementation, and is what the
/// <see cref="IEngine"/> paths (<c>Launch</c>, a test fixture's <c>CreateEngine</c>) take until <see cref="IEngine"/> is removed.
/// </summary>
public static class WebEngine
{
    /// <summary>
    /// Creates one web engine handle. It declares what <see cref="WebEngineAdapter"/> declares, and serves one attempt at a time.
    /// </summary>
    /// <param name="options">The engine's options.</param>
    public static EngineHandle Create(WebEngineOptions? options = null) =>
        EngineHandleAdapter.ToHandle(new WebEngineAdapter(options ?? new WebEngineOptions()));

    /// <summary>
    /// The live Playwright surface bound to a Firefox or WebKit web context, or null. Upstream's <c>surfaceOf</c>
    /// (<c>web/engine.ts</c>): see <see cref="WebEngineAdapter.SurfaceOf(object)"/>.
    /// </summary>
    /// <param name="context">A test's context, or one <c>launch</c> opened.</param>
    public static PlaywrightLiveSurface? SurfaceOf(object? context) => WebEngineAdapter.SurfaceOf(context);
}
