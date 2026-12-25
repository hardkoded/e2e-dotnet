// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile;

namespace E2E.Limrun;

/// <summary>What one worker attaches to its Limrun device: the run, and the build to install (upstream's <c>AttachRequest</c>).</summary>
internal sealed record AttachRequest(string RunId, int Slot, MobilePlatform Platform, string? App, string? AppPath);

/// <summary>The device attached: how a client reaches it, the id agent-device lists it under, and the app it installed (upstream's <c>LeaseBinding</c>).</summary>
internal sealed record LeaseBinding(JsonObject Client, string DeviceId, string? InstalledApp = null);

/// <summary>A daemon whose start was asked for, which may still be starting (upstream's <c>StartedDaemon</c>).</summary>
internal sealed record StartedDaemon(Task Startup, IReadOnlyDictionary<string, string?> Environment);

/// <summary>The daemon beside one Limrun device: allocating its lease, installing the build, and stopping it (upstream's <c>daemon.ts</c>).</summary>
internal static class LimrunDaemon
{
    /// <summary>The tenant every lease is scoped to.</summary>
    private const string Tenant = "e2e";

    /// <summary>The longest a daemon that started after its cleanup gave up may take to stop.</summary>
    private static readonly TimeSpan LateStopTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Allocates the device's lease, which the daemon's Limrun backend resolves from the instance address and token it
    /// started with, and installs the target's build.
    /// </summary>
    public static async Task<LeaseBinding> AttachAsync(
        string stateDirectory,
        AttachRequest request,
        DeviceClientFactory connect,
        CancellationToken cancellationToken
    )
    {
        var platform = request.Platform.WireName();
        var session = LimrunSessions.LeaseSession(stateDirectory);
        var allocator = connect(
            session,
            new DeviceConnection { Client = new JsonObject { ["stateDir"] = stateDirectory } }
        );
        var lease =
            await allocator
                .CallAsync(
                    DeviceMethods.LeasesAllocate,
                    DeviceArgs.Of(
                        ("tenant", Tenant),
                        ("runId", request.RunId),
                        ("clientId", $"worker-{request.Slot}"),
                        ("leaseBackend", $"{platform}-instance"),
                        ("leaseProvider", "limrun"),
                        ("retainOnClose", true)
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false) as JsonObject
            ?? throw new InvalidOperationException("agent-device returned no lease");

        // The daemon closes a lease with its session unless it is retained, and the lease must outlive the worker's sessions.
        if (
            lease["retainOnClose"] is not JsonValue retained
            || !retained.TryGetValue<bool>(out var retainedOnClose)
            || !retainedOnClose
        )
        {
            throw new InvalidOperationException("agent-device did not retain the Limrun lease across session close");
        }

        var client = new JsonObject
        {
            ["stateDir"] = stateDirectory,
            ["tenant"] = Required(lease, "tenantId"),
            ["runId"] = Required(lease, "runId"),
            ["leaseId"] = Required(lease, "leaseId"),
            ["leaseBackend"] = Required(lease, "backend"),
            ["leaseProvider"] = "limrun",
        };
        foreach (var key in new[] { "deviceKey", "clientId" })
        {
            if (Text(lease[key]) is { } value)
            {
                client[key] = value;
            }
        }

        var binding = new LeaseBinding(client, $"limrun:{platform}:{Required(lease, "leaseId")}");
        if (request.AppPath is null)
        {
            return binding;
        }

        var device = connect(session, new DeviceConnection { Client = client });
        var installed = await device
            .CallAsync(
                DeviceMethods.AppsInstall,
                DeviceArgs.Of(
                    ("appPath", request.AppPath),
                    (request.Platform == MobilePlatform.Ios ? "udid" : "serial", binding.DeviceId),
                    ("app", request.App),
                    ("platform", platform)
                ),
                cancellationToken
            )
            .ConfigureAwait(false);
        var id = Text(installed?["appId"])
            ?? Text(installed?["bundleId"])
            ?? Text(installed?["package"])
            ?? request.App
            ?? throw new InvalidOperationException(
                "Limrun installed the build but agent-device returned no app identifier"
            );
        return binding with { InstalledApp = id };
    }

    /// <summary>
    /// Stops a daemon, waiting for its start to finish first: a stop that ran while it was still starting would find
    /// nothing and leave the daemon behind. A start that outlasts <paramref name="cancellationToken"/> is stopped when it
    /// finishes, and the failure names the state kept (upstream's <c>stopStartedDaemon</c>).
    /// </summary>
    public static async Task StopStartedDaemonAsync(
        string stateDirectory,
        StartedDaemon started,
        ILimrunHost host,
        CancellationToken cancellationToken
    )
    {
        var (startup, environment) = started;
        try
        {
            await startup.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException cause) when (cancellationToken.IsCancellationRequested)
        {
            _ = StopLateAsync(stateDirectory, started, host);
            throw new InvalidOperationException(
                $"Could not stop the Limrun daemon: waiting for the Limrun daemon to start timed out. Retained state at {stateDirectory}",
                cause
            );
        }
        catch (Exception)
        {
            // The start's own failure is the acquisition's to report.
            await StopAfterFailedStartAsync(stateDirectory, environment, host, cancellationToken).ConfigureAwait(false);
            return;
        }

        try
        {
            await host.StopDaemonAsync(stateDirectory, environment, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw new InvalidOperationException(
                $"Could not stop the Limrun daemon: {cause.Message}. Retained state at {stateDirectory}",
                cause
            );
        }
    }

    private static async Task StopLateAsync(string stateDirectory, StartedDaemon started, ILimrunHost host)
    {
        var failed = false;
        try
        {
            await started.Startup.ConfigureAwait(false);
        }
        catch (Exception)
        {
            failed = true;
        }

        try
        {
            using var bound = new CancellationTokenSource(LateStopTimeout);
            await (
                failed
                    ? StopAfterFailedStartAsync(stateDirectory, started.Environment, host, bound.Token)
                    : host.StopDaemonAsync(stateDirectory, started.Environment, bound.Token)
            ).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // The cleanup that gave up already reported the state it kept.
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }
    }

    private static async Task StopAfterFailedStartAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        ILimrunHost host,
        CancellationToken cancellationToken
    )
    {
        var registration = Path.Combine(stateDirectory, "daemon.json");
        try
        {
            if (!File.Exists(registration))
            {
                return;
            }

            await host.StopDaemonAsync(stateDirectory, environment, cancellationToken).ConfigureAwait(false);
            if (File.Exists(registration))
            {
                throw new InvalidOperationException("A daemon is still registered");
            }
        }
        catch (Exception cause)
        {
            throw new InvalidOperationException(
                $"Could not confirm daemon exit: {cause.Message}. Retained state at {stateDirectory}",
                cause
            );
        }
    }

    private static string Required(JsonObject lease, string name) =>
        Text(lease[name]) ?? throw new InvalidOperationException($"Invalid lease response from daemon: no {name}");

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
}
