// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;

namespace E2E.Argent.Mobile;

/// <summary>What the provider asks of a lease's agent-device daemon: start it, and stop it. A test swaps it for a fake (upstream's provider test mocks <c>startDaemon</c> and <c>stopDaemon</c>).</summary>
internal interface IArgentDaemon
{
    Task StartAsync(
        DriverRequest request,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    );

    Task StopAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// The lease's agent-device daemon (upstream's <c>daemon.ts</c>): <see cref="StartAsync"/> and <see cref="StopAsync"/>. Upstream's
/// <c>agentDevice()</c>, which finds the installed agent-device package, is <c>AgentDeviceDaemon.AgentDeviceAsync</c>: the port runs the one version
/// <see cref="AgentDeviceVersion.Pinned"/>, through <see cref="AgentDeviceDaemon"/>.
/// </summary>
internal sealed class ArgentDaemon(
    LeaseTeardown teardown,
    Func<string, IReadOnlyDictionary<string, string?>, CancellationToken, Task> agentDeviceStop,
    IDriverClient? driver = null
) : IArgentDaemon
{
    /// <summary>A hung <c>daemon stop</c> must leave the rest of the release its time.</summary>
    private static readonly TimeSpan StopBound = TimeSpan.FromSeconds(10);

    public static ArgentDaemon Instance { get; } =
        new(LeaseTeardown.Default, static (stateDirectory, environment, token) =>
            AgentDeviceDaemon.StopAsync(stateDirectory, environment, token)
        );

    /// <summary>Starts the agent-device daemon in <c>request.StateDir</c> with <paramref name="environment"/>, without changing this process's environment (upstream's <c>startDaemon</c>).</summary>
    public Task StartAsync(
        DriverRequest request,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ArgentDriver.StartAsync(request, environment, cancellationToken, driver);
    }

    /// <summary>
    /// Stops the daemon in <paramref name="stateDirectory"/>, and with it the runner it keeps on the leased simulator. A lease's daemon
    /// never idles out, so one that is still alive a few seconds after <c>daemon stop</c> is killed (upstream's <c>stopDaemon</c>).
    /// </summary>
    public async Task StopAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        var daemon = await teardown.RegisteredDaemonAsync(stateDirectory, cancellationToken).ConfigureAwait(false);
        try
        {
            // Bounded on its own: a hung stop must leave the rest of the release its time.
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bound.CancelAfter(StopBound);
            await agentDeviceStop(stateDirectory, environment, bound.Token).ConfigureAwait(false);
        }
        finally
        {
            if (daemon is not null)
            {
                await teardown.ReapAsync(daemon, TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
        }
    }
}
