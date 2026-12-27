// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.XUnit.V3;

namespace E2E.Electron.XUnit.V3;

/// <summary>
/// Base class for a test that drives an Electron app through the Electron engine. The app comes from <c>targets[0]</c> of <c>e2e.config.json</c>:
/// <c>{ "app": { "appPath": "." } }</c>, the app's directory or main script, unless <see cref="CreateElectronOptions"/> names a packaged app with
/// <see cref="ElectronOptions.ExecutablePath"/>. A test launches it with <c>App.OpenAsync()</c> on an empty user-data directory of its own, and every
/// test ends with the app quit. Upstream's <c>test</c> of <c>@e2e-dev/electron</c> types <c>context</c>, <c>app</c>, and <c>screen</c>
/// for an Electron target; the port's form is this base class.
/// </summary>
public abstract class ElectronTest : E2ETest
{
    private Engine<object>? _engine;

    /// <summary>
    /// The test's context on this engine's target: its screens (one per window), its app, and its steps. .NET-only: upstream's <c>context</c> narrows to the
    /// engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected WindowContext WindowContext =>
        (WindowContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>
    /// What the Electron engine adds to the test's context: dialogs and downloads, <c>context.Members&lt;ElectronContextMembers&gt;()</c>. .NET-only:
    /// upstream's <c>context</c> carries them flat, which a C# object cannot do at run time.
    /// </summary>
    protected ElectronContextMembers ElectronContext =>
        (
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        ).Members<ElectronContextMembers>();

    /// <summary>
    /// What the Electron engine adds to the test's app: its data directory, menu bar, and main process, <c>app.Members&lt;ElectronApp&gt;()</c>. .NET-only:
    /// upstream's <c>app</c> carries them flat, which a C# object cannot do at run time.
    /// </summary>
    protected ElectronApp ElectronApp => App.Members<ElectronApp>();

    /// <summary>The options of the engine: the executable, the environment, the working directory, the test id attribute, how long to settle.</summary>
    protected virtual ElectronOptions CreateElectronOptions() => new();

    /// <summary>The <see cref="ElectronEngine"/> over the app the target names, one for the test's whole run.</summary>
    protected override IEngineDefinition? CreateEngineDefinition() =>
        _engine ??= ElectronEngine.Create(CreateElectronOptions());
}
