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

/// <summary>A mouse button for <see cref="DesktopMouse.DownAsync"/> and <see cref="DesktopMouse.UpAsync"/>. Upstream's <c>DesktopMouseButton</c>.</summary>
public enum DesktopMouseButton
{
    /// <summary>The primary button.</summary>
    Left,

    /// <summary>The secondary button.</summary>
    Right,

    /// <summary>The middle button.</summary>
    Middle,
}

/// <summary>Options for <see cref="DesktopMouse.MoveAsync"/>. Upstream's <c>DesktopMouseMoveOptions</c>.</summary>
public sealed class DesktopMouseMoveOptions : ActionOptions
{
    /// <summary>
    /// Number of pointer events along the path from the previous <c>MoveAsync</c> position to the new one, from 1 to 1000. The first move in a
    /// session, or one after another physical pointer action, jumps directly there in a single event, so the cursor never sweeps across other
    /// apps. Null is one when no button is held, and interpolated steps along the path while dragging.
    /// </summary>
    public int? Steps { get; init; }
}

/// <summary>Options for <see cref="DesktopMouse.DownAsync"/> and <see cref="DesktopMouse.UpAsync"/>. Upstream's <c>DesktopMouseButtonOptions</c>.</summary>
public sealed class DesktopMouseButtonOptions : ActionOptions
{
    /// <summary>The button to press or release. Default <see cref="DesktopMouseButton.Left"/>.</summary>
    public DesktopMouseButton? Button { get; init; }
}

/// <summary>
/// What this engine adds to each <c>screen</c> of a <c>context</c>: its mouse. Upstream's <c>DesktopScreen</c> adds <c>mouse</c> to the core
/// screen; C# objects take no members at run time, so a test reads it as <c>screen.Members&lt;DesktopScreenMembers&gt;().Mouse</c>
/// (<see cref="Screen.Members{T}"/>).
/// </summary>
public sealed class DesktopScreenMembers
{
    internal DesktopScreenMembers(DesktopMouse mouse) => Mouse = mouse;

    /// <summary>Physical pointer input in this window's coordinates. Requires <see cref="DesktopOptions.PhysicalInput"/>. Upstream's <c>mouse</c>.</summary>
    public DesktopMouse Mouse { get; }
}
