// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Picks the engine of a config target for <c>e2e explore</c> and <c>e2e mcp</c>. There is no upstream counterpart: upstream's config
/// holds a live engine handle, and the port's <c>e2e.config.json</c> names a platform instead. The platform decides: <c>web</c> is a
/// <see cref="WebEngine"/>, <c>ios</c> and <c>android</c> are built by <c>mobile</c>, which <c>E2E.Mobile</c> supplies, and <c>windows</c>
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
        if (target.EngineHandle is not null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"target \"{target.Name}\" holds an engine handle, which explore, mcp, and doctor do not drive yet (e2e mcp drives an IEngine until #2341); the runner, E2EFixture, and E2EHost.OpenAsync run it"
            );
        }

        if (target.Engine is { } held)
        {
            TargetApps.CheckTargetApp(target, held);
            return held;
        }

        IEngine engine = target.Platform switch
        {
            "web" => new WebEngine(new WebEngineOptions { Headless = headless, Browser = browser }),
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

    /// <summary>
    /// Whether <c>App.OpenAsync</c> on the target launches a pinned app instead of opening a URL: the target has no app URL, and its
    /// engine pins an app, as a device does. Explore and an MCP session launch it before their first observation, the way a test does.
    /// Upstream's <c>launchesPinnedApp</c> in <c>config/targets.ts</c>; the port takes the engine too, because its config names a platform and holds no engine handle.
    /// </summary>
    public static bool LaunchesPinnedApp(TargetConfig target, EngineHandle engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        return string.IsNullOrWhiteSpace(target.App.Url) && engine.Session is { Restart: not null, Open: null };
    }

    /// <summary><see cref="LaunchesPinnedApp(TargetConfig, EngineHandle)"/> for an in-tree engine.</summary>
    public static bool LaunchesPinnedApp(TargetConfig target, IEngine engine)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(engine);
        return string.IsNullOrWhiteSpace(target.App.Url) && engine.Capabilities.HasFlag(EngineCapabilities.PinnedApp);
    }
}
