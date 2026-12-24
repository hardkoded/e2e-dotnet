// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile;

/// <summary>
/// The environment of an agent-device process that works on a daemon of this machine (upstream's <c>localHost</c>, <c>local-host.ts</c>):
/// the given one without the settings that would send it to a remote daemon.
/// </summary>
internal static class LocalHost
{
    private static readonly string[] RemoteDaemonSettings =
    [
        "AGENT_DEVICE_DAEMON_BASE_URL",
        "AGENT_DEVICE_DAEMON_AUTH_TOKEN",
        "AGENT_DEVICE_DAEMON_TRANSPORT",
        "AGENT_DEVICE_DAEMON_SERVER_MODE",
    ];

    /// <summary>Removes the remote daemon settings from a child process's environment.</summary>
    public static void Apply(IDictionary<string, string?> environment)
    {
        foreach (var key in RemoteDaemonSettings)
        {
            environment.Remove(key);
        }
    }
}
