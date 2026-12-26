// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.XUnit.V3;

namespace E2E.Desktop.XUnit.V3;

/// <summary>
/// Base class for a test that drives a native macOS or Windows app through the desktop engine. The app comes from <c>targets[0]</c> of
/// <c>e2e.config.json</c>: <c>{ "platform": "macos", "app": { "bundleId": "..." } }</c> or <c>{ "platform": "macos", "app": { "appPath": "build/Example.app" } }</c>,
/// or on Windows <c>{ "platform": "windows", "app": { "appPath": "build/Example.exe" } }</c>.
/// A test launches it with <c>App.OpenAsync()</c>, and every test ends with the app quit. A macOS run needs Accessibility permission granted to the
/// process that starts it (and Screen Recording, for screenshots); a Windows run needs a signed-in desktop session. Upstream's <c>test</c> of <c>@e2e-dev/desktop</c> is <c>e2e</c>'s <c>test</c> extended
/// with the <c>desktop</c> fixture; the port's form is this base class.
/// </summary>
public abstract class DesktopTest : E2ETest
{
    private Engine<DesktopWorkerData>? _engine;

    /// <summary>
    /// The test's context on this engine's target: its screens (one per window), its app, and its steps. .NET-only: upstream's <c>context</c> narrows to the
    /// engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected WindowContext WindowContext =>
        (WindowContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>
    /// What the desktop engine adds to the test's context: <c>context.Members&lt;DesktopContextMembers&gt;()</c>. .NET-only: upstream's
    /// <c>context</c> carries them flat, which a C# object cannot do at run time.
    /// </summary>
    protected DesktopContextMembers DesktopContext => WindowContext.Members<DesktopContextMembers>();

    /// <summary>The options of the engine: what an observation captures, whether physical input is allowed, how long to settle, how deep to read.</summary>
    protected virtual DesktopOptions CreateDesktopOptions() => new();

    /// <summary>The <see cref="DesktopEngine"/> over the app the target names, one per run for each set of options.</summary>
    protected override IEngineDefinition? CreateEngineDefinition() =>
        _engine ??= DesktopEngine.ForTests(CreateDesktopOptions());

    /// <summary>A desktop app is slower than a browser: each action waits for the window to settle, and the model sees a new tree after it.</summary>
    protected override TimeSpan StepTimeout => TimeSpan.FromSeconds(90);
}
