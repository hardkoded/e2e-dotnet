// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop;

/// <summary>What <see cref="DesktopContext.Metadata"/> names about a desktop target. Upstream's <c>DesktopMetadata</c> (<c>desktop/desktop.ts</c>).</summary>
/// <param name="DriverVersion">The version of the package the native driver came from.</param>
public sealed record DesktopMetadata(string DriverVersion);

/// <summary>
/// The context of a desktop target: the app, with every window it has open as a screen, and what the desktop does, flat on it:
/// <c>context.CloseAppAsync()</c>, <c>context.Keyboard.PressAsync()</c>. The window calls are left out, since <see cref="WindowContext.ScreensAsync"/> and
/// <c>WaitForScreenAsync</c> replace them. Each call is a <c>context.&lt;method&gt;</c> step. Upstream's <c>DesktopContext</c>
/// (<c>desktop/fixtures.ts</c>). The <see cref="Desktop"/> fixture is the deprecated alias of the members here: the same object.
/// </summary>
public sealed class DesktopContext : WindowContext
{
    internal DesktopContext(ContextInit init)
        : base(init) { }

    /// <summary>The engine's <see cref="EngineMembersSpec.ContextFactory"/>: what the harness builds a desktop target's context with.</summary>
    internal static Context Create(ContextInit init) => new DesktopContext(init);

    /// <summary>The version of the native driver. Reads the running driver, and fails with <c>INVALID_STATE</c> once the attempt has ended.</summary>
    public override DesktopMetadata Metadata => new(Desktop.Surface.DriverVersion);

    /// <summary>The deprecated alias of this context's members: the same calls, kept for tests written before the members moved onto the context.</summary>
    public Desktop Desktop => Members<Desktop>();

    /// <inheritdoc cref="E2E.Desktop.Desktop.Keyboard"/>
    public DesktopKeyboard Keyboard => Desktop.Keyboard;

    /// <inheritdoc cref="E2E.Desktop.Desktop.CloseAppAsync"/>
    public Task CloseAppAsync(CancellationToken cancellationToken = default) =>
        Desktop.CloseAppAsync(cancellationToken);
}
