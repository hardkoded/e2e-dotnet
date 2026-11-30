// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile.Lease;

/// <summary>An agent-device provider plugin a lease's daemon loads (upstream's <c>AgentDevicePlugin</c> type, <c>plugin.ts</c>; the <c>I</c> prefix is C# casing).</summary>
public interface IAgentDevicePlugin
{
    /// <summary>Throws unless the plugin's version is <paramref name="expected"/>, the agent-device this package runs its daemons with.</summary>
    void AssertVersion(string expected);

    /// <summary>Registers the plugin in a daemon's empty agent-device home, the layout <c>agent-device plugins add</c> writes.</summary>
    Task PrepareHomeAsync(string home, CancellationToken cancellationToken);
}

/// <summary>
/// The plugin an integration depends on (upstream's <c>agentDevicePlugin(entry)</c>), as a package name the pinned agent-device is
/// given: <see cref="AgentDeviceVersion.Pinned"/> is the plugin's version too.
/// </summary>
public sealed class AgentDevicePlugin : IAgentDevicePlugin
{
    private readonly string _name;

    /// <summary>The plugin whose npm package is <paramref name="name"/>: <c>@agent-device/revyl</c> (upstream's <c>agentDevicePlugin(entry)</c>).</summary>
    public AgentDevicePlugin(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _name = name;
    }

    /// <summary>
    /// Throws unless <paramref name="expected"/>, the agent-device this package runs its daemons with, is the version of the plugin it
    /// installs (upstream's <c>assertVersion</c>).
    /// </summary>
    public void AssertVersion(string expected)
    {
        if (expected != AgentDeviceVersion.Pinned)
        {
            throw new InvalidOperationException(
                $"{_name} {AgentDeviceVersion.Pinned} is installed, but E2E.Mobile runs agent-device {expected}. Install matching versions."
            );
        }
    }

    /// <summary>
    /// Registers the plugin in a daemon's empty agent-device home, the layout <c>agent-device plugins add</c> writes (upstream's
    /// <c>prepareHome</c>). Upstream links the package its integration installed; this port installs the pinned release from the npm
    /// registry.
    /// </summary>
    public Task PrepareHomeAsync(string home, CancellationToken cancellationToken) =>
        AgentDeviceDaemon.AddPluginAsync(home, $"{_name}@{AgentDeviceVersion.Pinned}", cancellationToken);
}
