// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.XUnit.V3;

namespace E2E.Bidi.XUnit.V3;

/// <summary>
/// Base class for a test that drives a browser through the WebDriver BiDi engine (Chromium or Firefox, with no automation library). The app
/// comes from <c>targets[0]</c> of <c>e2e.config.json</c>: <c>{ "app": { "url": "http://localhost:3000" } }</c>. A test opens it with
/// <c>App.OpenAsync()</c> or <c>context.GotoAsync()</c>, in a browser context of its own that holds none of another test's cookies, storage,
/// or tabs. Experimental. Upstream's <c>test</c> of <c>@e2e-dev/bidi</c> (<c>runner-test.ts</c> and <c>index.ts</c>) is <c>e2e</c>'s <c>test</c>
/// extended with this engine's <c>context</c> and <c>screen</c>; the port's form is this base class, as <c>ElectronTest</c> is for Electron.
/// </summary>
public abstract class BidiTest : E2ETest
{
    private EngineHandle? _engine;

    /// <summary>
    /// The test's context on this engine's target, with the browser's members flat on it. .NET-only: upstream's <c>context</c> narrows to the
    /// engine's context type, which a C# base class cannot do through <see cref="E2EFixture.Context"/>.
    /// </summary>
    protected BidiContext BidiContext =>
        (BidiContext)(
            Context.Context ?? throw new InvalidOperationException("The engine starts with the test session.")
        );

    /// <summary>The options of the engine: the browser, its executable and arguments, the viewport, the test id attribute, how long to settle.</summary>
    protected virtual BidiOptions CreateBidiOptions() => new();

    /// <summary>The engine the target runs: <see cref="BidiEngine.Create"/> over <see cref="CreateBidiOptions"/>.</summary>
    protected override EngineHandle? CreateEngineHandle() => _engine ??= BidiEngine.Create(CreateBidiOptions());
}
