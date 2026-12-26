// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop;

/// <summary>
/// What <c>context.Metadata</c> names about a desktop target. Upstream's <c>DesktopMetadata</c> (<c>desktop/fixtures.ts</c>). Each read asks the
/// running driver, and fails with <c>INVALID_STATE</c> once the context has closed.
/// </summary>
public sealed class DesktopMetadata
{
    private readonly Func<string> _driverVersion;

    internal DesktopMetadata(Func<string> driverVersion) => _driverVersion = driverVersion;

    /// <summary>The version of the package the native driver came from.</summary>
    public string DriverVersion => _driverVersion();
}

/// <summary>
/// What a desktop target adds to its <c>context</c>, read with <c>context.Members&lt;DesktopContextMembers&gt;()</c>: <c>CloseAppAsync()</c> and
/// <c>Keyboard</c>. The window calls are left out, since the core context's <c>ScreensAsync</c> and <c>WaitForScreenAsync</c> replace them. Each call
/// is a <c>context.&lt;method&gt;</c> step. Upstream's <c>DesktopContext</c> (<c>desktop/fixtures.ts</c>); upstream copies these onto <c>context</c>,
/// which a C# object cannot take at run time.
/// </summary>
public sealed class DesktopContextMembers
{
    internal DesktopContextMembers(Desktop desktop) => Desktop = desktop;

    internal Desktop Desktop { get; }

    /// <inheritdoc cref="E2E.Desktop.Desktop.Keyboard"/>
    public DesktopKeyboard Keyboard => Desktop.Keyboard;

    /// <inheritdoc cref="E2E.Desktop.Desktop.CloseAppAsync"/>
    public Task CloseAppAsync(CancellationToken cancellationToken = default) =>
        Desktop.CloseAppAsync(cancellationToken);
}
