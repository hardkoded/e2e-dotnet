// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Picks the engine of a config target for <c>e2e explore</c> and <c>e2e mcp</c>. There is no upstream counterpart: upstream's config
/// holds a live engine, and the port's <c>e2e.config.json</c> names a platform instead. The platform decides: <c>web</c> is
/// <see cref="WebEngine.Create"/>. <c>ios</c>, <c>android</c>, <c>windows</c>, and <c>macos</c> targets run on v2 engines, which the hosts build themselves
/// (<c>E2E.Mobile</c>, <c>E2E.WinApp</c>, <c>E2E.Desktop</c>).
/// </summary>
internal static class TargetEngines
{
    /// <summary>Builds the engine of <paramref name="target"/>. <paramref name="headless"/> is the web window choice; null leaves it to <c>E2E_HEADLESS</c>.</summary>
    public static IEngineDefinition Create(TargetConfig target, bool? headless, IBrowserProvider? browser = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.EngineHandle is not null || target.Engine is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" holds an engine handle{(target.Engine is not null ? " or a v2 engine" : string.Empty)}, which this builder does not drive (#2341); the runner, explore, e2e mcp, doctor, E2EFixture, and E2EHost.OpenAsync drive it as it is"
            );
        }

        Engine<WebResource> engine = target.Platform switch
        {
            "web" => WebEngine.Create(new WebEngineOptions { Headless = headless, Browser = browser }),
            "ios" or "android" => throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform {target.Platform}, but this host has no device engine; use the e2e tool, or set E2EConfig.WithTarget or ExploreOptions.EngineDefinition."
            ),
            "windows" => throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform windows, which runs on a v2 engine (E2E.WinApp's WinAppEngine): the e2e tool builds it on Windows, or set E2EConfig.WithTarget or ExploreOptions.EngineDefinition."
            ),
            "macos" => throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" has platform macos, which runs on a v2 engine (E2E.Desktop's DesktopEngine): the e2e tool builds it on macOS, or set E2EConfig.WithTarget or ExploreOptions.EngineDefinition."
            ),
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
