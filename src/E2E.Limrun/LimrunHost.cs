// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using E2E.Mobile;

namespace E2E.Limrun;

/// <summary>What the provider needs of the machine it runs on: the Android tools, the daemon beside each device, and its lease. A test swaps it for a fake.</summary>
internal interface ILimrunHost
{
    Task AssertAndroidToolsAsync(IReadOnlyDictionary<string, string?> environment, CancellationToken cancellationToken);

    /// <summary>
    /// Starts the daemon in <paramref name="stateDirectory"/> (upstream's <c>ensureDaemon</c>). It takes no token: the
    /// caller stops waiting on its own, and the stop waits for the start.
    /// </summary>
    Task EnsureDaemonAsync(string stateDirectory, IReadOnlyDictionary<string, string?> environment);

    /// <summary>Allocates the device's lease from its daemon and installs the build (upstream's <c>attach</c>).</summary>
    Task<LeaseBinding> AttachAsync(string stateDirectory, AttachRequest request, CancellationToken cancellationToken);

    Task StopDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    );

    /// <summary>Starts renewing the binding's lease; the function it returns stops that and waits for it.</summary>
    Task<Func<Task>> StartHeartbeatAsync(LeaseBinding binding, Action<string> log, CancellationToken cancellationToken);
}

/// <summary>The real host: a local agent-device daemon per device, started with that device's credentials alone.</summary>
internal sealed class LimrunHost : ILimrunHost
{
    private static readonly DeviceClientFactory Connect = static (session, connection) =>
        DeviceClientConfig.For(session, connection).Connect();

    public static LimrunHost Instance { get; } = new();

    public async Task AssertAndroidToolsAsync(
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    )
    {
        var start = new ProcessStartInfo("adb", "version")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment.Clear();
        foreach (var (key, value) in environment)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        try
        {
            using var process = Process.Start(start) ?? throw new Win32Exception("adb did not start");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var error = process.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // It exited on its own first.
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new TimeoutException("adb version did not finish in 30 s");
            }

            await Task.WhenAll(output, error).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"adb version exited with code {process.ExitCode}");
            }
        }
        catch (Exception cause) when (cause is Win32Exception or InvalidOperationException or TimeoutException)
        {
            throw new InvalidOperationException(
                "Limrun Android requires the Android SDK Platform-Tools adb executable on PATH. The device still runs in Limrun.",
                cause
            );
        }
    }

    // Starts the daemon this device's lease runs in, with the instance's address and token among its variables.
    public Task EnsureDaemonAsync(string stateDirectory, IReadOnlyDictionary<string, string?> environment) =>
        AgentDeviceDaemon.LocalAsync(stateDirectory, CancellationToken.None, environment);

    public Task<LeaseBinding> AttachAsync(
        string stateDirectory,
        AttachRequest request,
        CancellationToken cancellationToken
    ) => LimrunDaemon.AttachAsync(stateDirectory, request, Connect, cancellationToken);

    public Task StopDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    ) => AgentDeviceDaemon.StopAsync(stateDirectory, environment, cancellationToken);

    public Task<Func<Task>> StartHeartbeatAsync(
        LeaseBinding binding,
        Action<string> log,
        CancellationToken cancellationToken
    ) =>
        LimrunHeartbeat.StartAsync(
            binding,
            Connect,
            log,
            static (delay, token) => Task.Delay(delay, token),
            cancellationToken
        );
}
