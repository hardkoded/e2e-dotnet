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
