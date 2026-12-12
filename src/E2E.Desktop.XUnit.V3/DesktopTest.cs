// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.XUnit.V3;

namespace E2E.Desktop.XUnit.V3;

/// <summary>
/// Base class for a test that drives a native macOS app through the desktop engine. The app comes from <c>targets[0]</c> of
/// <c>e2e.config.json</c>: <c>{ "platform": "macos", "app": { "bundleId": "..." } }</c> or <c>{ "platform": "macos", "app": { "appPath": "build/Example.app" } }</c>.
/// A test launches it with <c>App.OpenAsync()</c>, and every test ends with the app quit. The run needs a Mac with Accessibility permission granted to the
/// process that starts it (and Screen Recording, for screenshots). Upstream's <c>test</c> of <c>@e2e-dev/desktop</c> is <c>e2e</c>'s <c>test</c> extended
/// with the <c>desktop</c> fixture; the port's form is this base class.
/// </summary>
public abstract class DesktopTest : E2ETest
{
    private DesktopEngineAdapter? _engine;

    /// <summary>
    /// The test's context on this engine's target, with the members of the deprecated <c>desktop</c> fixture flat on it. .NET-only: upstream's <c>context</c>
    /// narrows to the engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected DesktopContext DesktopContext =>
        (DesktopContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>The deprecated <c>desktop</c> fixture of the test's session. Use <see cref="E2EFixture.Context"/>, which has the same members flat on it.</summary>
    [Obsolete("Use Context, which has the same members flat on it.")]
    protected Desktop Desktop =>
        (_engine ?? throw new InvalidOperationException("The engine starts with the test session."))
            .ActiveSessions.Single()
            .Desktop;

    /// <summary>The options of the engine: what an observation captures, whether physical input is allowed, how long to settle, how deep to read.</summary>
    protected virtual DesktopOptions CreateDesktopOptions() => new();

    /// <summary>A <see cref="DesktopEngineAdapter"/> over the app the target names.</summary>
    protected override IEngine CreateEngine() => _engine = new DesktopEngineAdapter(CreateDesktopOptions());

    /// <summary>A desktop app is slower than a browser: each action waits for the window to settle, and the model sees a new tree after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);
}
