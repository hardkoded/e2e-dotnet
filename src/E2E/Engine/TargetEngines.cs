// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Picks the engine of a config target for <c>e2e explore</c> and <c>e2e mcp</c>. There is no upstream counterpart: upstream's config
/// holds a live engine handle, and the port's <c>e2e.config.json</c> names a platform instead. The platform decides: <c>web</c> is a
/// <see cref="WebEngineAdapter"/>, <c>ios</c> and <c>android</c> are built by <c>mobile</c>, which <c>E2E.Mobile</c> supplies, and <c>windows</c>
/// by <c>windows</c>, which <c>E2E.WinApp</c> supplies, and <c>macos</c> by <c>macos</c>, which <c>E2E.Desktop</c> supplies.
/// </summary>
internal static class TargetEngines
{
    /// <summary>Builds the engine of <paramref name="target"/>. <paramref name="headless"/> is the web window choice; null leaves it to <c>E2E_HEADLESS</c>.</summary>
    public static IEngine Create(
        TargetConfig target,
        bool? headless,
        Func<TargetConfig, IEngine>? mobile,
        Func<TargetConfig, IEngine>? windows = null,
        Func<TargetConfig, IEngine>? macos = null,
        IBrowserProvider? browser = null
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.EngineHandle is not null || target.Engine is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" holds an engine handle{(target.Engine is not null ? " or a v2 engine" : string.Empty)}, which this builder does not drive (#2341); the runner, explore, e2e mcp, doctor, E2EFixture, and E2EHost.OpenAsync drive it as it is"
            );
        }

        IEngine engine = target.Platform switch
        {
            "web" => new WebEngineAdapter(new WebEngineOptions { Headless = headless, Browser = browser }),
            "ios" or "android" => (
                mobile
                ?? throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{target.Name}\" has platform {target.Platform}, but this host has no device engine; use the e2e tool, or set ExploreOptions.Engine."
                )
            ).Invoke(target),
            "windows" => (
                windows
                ?? throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{target.Name}\" has platform windows, but this host has no Windows app engine; use the e2e tool on Windows, or set ExploreOptions.Engine."
                )
            ).Invoke(target),
            "macos" => (
                macos
                ?? throw new ConfigurationException(
                    "INVALID_CONFIG",
                    $"target \"{target.Name}\" has platform macos, but this host has no macOS desktop engine; use the e2e tool on macOS, or set ExploreOptions.Engine."
                )
            ).Invoke(target),
            "electron" => throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform electron, which only an ElectronTest runs (E2E.Electron.NUnit, .XUnit.V3 or .TUnit); the runner, explore, and MCP sessions do not start an Electron app yet"
            ),
            _ => throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform {target.Platform}; the platform must be web, ios, android, windows, or macos"
            ),
        };

        TargetApps.CheckTargetApp(target, engine);
        return engine;
    }
}
