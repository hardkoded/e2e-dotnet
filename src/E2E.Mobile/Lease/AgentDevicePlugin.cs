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
    private static readonly SemaphoreSlim s_installing = new(1, 1);
    private static readonly Dictionary<string, string> s_installed = new(StringComparer.Ordinal);

    private readonly string _name;

    static AgentDevicePlugin() =>
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            foreach (var directory in s_installed.Values)
            {
                TryDelete(directory);
            }
        };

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
    /// registry once per process, into a cache home, and copies that installed layout into each lease's home.
    /// </summary>
    public async Task PrepareHomeAsync(string home, CancellationToken cancellationToken)
    {
        var installed = await InstalledHomeAsync($"{_name}@{AgentDeviceVersion.Pinned}", cancellationToken)
            .ConfigureAwait(false);
        CopyDirectory(installed, home);
    }

    private static async Task<string> InstalledHomeAsync(string package, CancellationToken cancellationToken)
    {
        await s_installing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // A failed install is not cached: the next lease tries again.
            if (s_installed.TryGetValue(package, out var cached) && Directory.Exists(cached))
            {
                return cached;
            }

            var directory = Directory.CreateTempSubdirectory("agent-device-plugin-").FullName;
            try
            {
                await AgentDeviceDaemon.AddPluginAsync(directory, package, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                TryDelete(directory);
                throw;
            }

            s_installed[package] = directory;
            return directory;
        }
        finally
        {
            s_installing.Release();
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A cache folder left behind is temp-folder litter, not a failure of the lease.
            System.Diagnostics.Debug.WriteLine($"Could not delete {directory}: {exception.Message}");
        }
    }
}
