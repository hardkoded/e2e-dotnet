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
/// test ends with the app quit. Upstream's <c>test</c> of <c>@e2e-dev/electron</c> is <c>e2e</c>'s <c>test</c> extended with the <c>electron</c>
/// fixture; the port's form is this base class.
/// </summary>
public abstract class ElectronTest : E2ETest
{
    private ElectronEngineAdapter? _engine;

    /// <summary>
    /// The test's context on this engine's target, with the members of the deprecated <c>electron</c> fixture flat on it. .NET-only: upstream's <c>context</c>
    /// narrows to the engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected ElectronContext ElectronContext =>
        (ElectronContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>The deprecated <c>electron</c> fixture of the test's session. Use <see cref="E2EFixture.Context"/>, which has the same members flat on it.</summary>
    [Obsolete("Use Context, which has the same members flat on it.")]
    protected Electron Electron =>
        (_engine ?? throw new InvalidOperationException("The engine starts with the test session."))
            .ActiveSessions.Single()
            .Electron;

    /// <summary>The options of the engine: the executable, the environment, the working directory, the test id attribute, how long to settle.</summary>
    protected virtual ElectronOptions CreateElectronOptions() => new();

    /// <summary>An <see cref="ElectronEngineAdapter"/> over the app the target names.</summary>
    protected override IEngine CreateEngine() => _engine = new ElectronEngineAdapter(CreateElectronOptions());
}
