// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Engine;
using E2E.WinApp;

namespace E2E.Cli;

/// <summary>
/// The Windows app engine of a config target in <c>e2e explore</c> and <c>e2e mcp</c>. There is no upstream counterpart: upstream has no
/// desktop engine. The engine drives the app through Windows UI Automation, so a <c>windows</c> target is refused on any other host
/// before a session opens.
/// </summary>
internal static class WindowsTargets
{
    /// <summary>Builds the engine of <paramref name="target"/>. The app is launched when the session opens, not here.</summary>
    public static Engine<WinAppWorkerData> Create(TargetConfig target) =>
        Create(target, Environment.GetEnvironmentVariable, OperatingSystem.IsWindows());

    /// <summary>Builds the engine of <paramref name="target"/> with <see cref="WinAppOptions.PhysicalInput"/>, as <c>desktop({ physicalInput: true })</c> of an <c>e2e mcp</c> session asks.</summary>
    public static Engine<WinAppWorkerData> Create(TargetConfig target, bool physicalInput) =>
        Create(target, Environment.GetEnvironmentVariable, OperatingSystem.IsWindows(), physicalInput);

    internal static Engine<WinAppWorkerData> Create(
        TargetConfig target,
        Func<string, string?> environment,
        bool isWindows,
        bool physicalInput = false
    ) => WinAppEngine.Create(Adapter(target, environment, isWindows, physicalInput));

    /// <summary>The surface factory of <see cref="Create(TargetConfig, Func{string, string?}, bool, bool)"/>, which the unit tests read the options of. .NET-only.</summary>
    internal static WinAppEngineAdapter Adapter(
        TargetConfig target,
        Func<string, string?> environment,
        bool isWindows,
        bool physicalInput = false
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!isWindows)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform windows, which drives a desktop app through Windows UI Automation and runs on Windows only; this host is {RuntimeInformation.OSDescription}"
            );
        }

        return WinAppTargetEngine.Create(target, environment, physicalInput);
    }
}
