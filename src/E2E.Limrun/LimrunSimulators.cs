// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Limrun;

/// <summary>
/// Limrun for <see cref="MobileOptions.Provider"/>: one hosted iOS simulator or Android emulator per worker slot, each
/// driven through an agent-device daemon of its own that the provider starts and stops. It authenticates with
/// <c>LIMRUN_API_KEY</c> from the run's environment (and <c>LIMRUN_BASE_URL</c> to reach another API), installs the
/// target's build when it names one, keeps the device's lease alive while other targets run, and deletes the device
/// on release. An Android device needs the Android SDK Platform-Tools <c>adb</c> on the path, for the daemon's tunnel.
/// </summary>
public sealed class LimrunSimulators : IDeviceProvider
{
    private const string DefaultBaseUrl = "https://api.limrun.com";

    /// <summary>How long a device may take to become ready.</summary>
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ReadyPoll = TimeSpan.FromMilliseconds(500);

    private static readonly HttpClient SharedHttp = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>agent-device's Limrun provider, which each instance's daemon loads from a home of its own.</summary>
    private static readonly AgentDevicePlugin Plugin = new("@agent-device/limrun");

    private readonly TimeSpan _readyTimeout;
    private readonly TimeSpan _cleanupTimeout;
    private readonly LimrunSimulatorsOptions _options;
    private readonly ILimrunHost _host;
    private readonly IAgentDevicePlugin _plugin;
    private readonly HttpClient _http;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly ConcurrentDictionary<string, Held> _held = new(StringComparer.Ordinal);

    public LimrunSimulators(LimrunSimulatorsOptions? options = null)
        : this(options, LimrunHost.Instance, SharedHttp, static (delay, token) => Task.Delay(delay, token)) { }

    internal LimrunSimulators(
        LimrunSimulatorsOptions? options,
        ILimrunHost host,
        HttpClient http,
        Func<TimeSpan, CancellationToken, Task> delay,
        IAgentDevicePlugin? plugin = null,
        TimeSpan? readyTimeout = null,
        TimeSpan? cleanupTimeout = null
    )
    {
        _readyTimeout = readyTimeout ?? ReadyTimeout;
        _cleanupTimeout = cleanupTimeout ?? CleanupTimeout;
        _plugin = plugin ?? Plugin;
        _options = options ?? new LimrunSimulatorsOptions();
        _host = host;
        _http = http;
        _delay = delay;
    }

    public string Name => "limrun";

    /// <summary>What a device holds until release: its daemon's directory and environment, the API it was created with, and its heartbeat.</summary>
    private sealed class Held(string directory, string stateDirectory, LimrunApi api, MobilePlatform platform)
    {
        /// <summary>The device's own directory: its daemon's state and its plugin home.</summary>
        public string Directory { get; } = directory;

        public string StateDirectory { get; } = stateDirectory;

        public LimrunApi Api { get; } = api;

        public MobilePlatform Platform { get; } = platform;

        public Func<Task>? StopHeartbeat { get; set; }

        /// <summary>The device's daemon, once its start was asked for.</summary>
        public StartedDaemon? Daemon { get; set; }
    }

    public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
    {
        // The daemon the provider starts is the pinned release, and a client that speaks another would read it wrongly.
        if (request.AgentDeviceVersion != AgentDeviceVersion.Pinned)
        {
            throw new InvalidOperationException(
                $"LimrunSimulators starts agent-device {AgentDeviceVersion.Pinned}, but the engine asked for {request.AgentDeviceVersion}."
            );
        }

        _plugin.AssertVersion(request.AgentDeviceVersion);
        cancellationToken.ThrowIfCancellationRequested();
        var api = ApiFor(request.Env);
        if (request.Platform == MobilePlatform.Android)
        {
            await _host.AssertAndroidToolsAsync(request.Env, cancellationToken).ConfigureAwait(false);
        }

        var created = await api.CreateAsync(request.Platform, CreateBody(request), CancellationToken.None)
            .ConfigureAwait(false);
        // The id is known even when the run is interrupted during the create, so cleanup can delete it.
        var id = created.Id;
        Held? resource = null;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            var directory = System.IO.Directory.CreateTempSubdirectory("e2e-limrun-").FullName;
            var stateDirectory = Path.Combine(directory, "state");
            var home = Path.Combine(directory, "home");
            resource = new Held(directory, stateDirectory, api, request.Platform);
            _held[id] = resource;
            request.Log($"created {id}");
            budget.CancelAfter(_readyTimeout);
            var instance = await ReadyAsync(api, request.Platform, created, budget.Token).ConfigureAwait(false);
            await _plugin.PrepareHomeAsync(home, cancellationToken).ConfigureAwait(false);
            var environment = DriverEnvironment(request.Env, instance, request.Platform, home);
            budget.Token.ThrowIfCancellationRequested();
            resource.Daemon = new StartedDaemon(_host.EnsureDaemonAsync(stateDirectory, environment), environment);
            await resource.Daemon.Startup.WaitAsync(budget.Token).ConfigureAwait(false);
            var binding = await RejectWithAbortReasonAsync(
                    stateDirectory,
                    new AttachRequest(request.RunId, request.Slot, request.Platform, request.App, request.AppPath),
                    cancellationToken,
                    budget.Token
                )
                .ConfigureAwait(false);
            resource.StopHeartbeat = await _host
                .StartHeartbeatAsync(binding, request.Log, cancellationToken)
                .ConfigureAwait(false);
            return new DeviceLease
            {
                Id = id,
                Client = binding.Client,
                DeviceId = binding.DeviceId,
                InstalledApp = binding.InstalledApp,
            };
        }
        catch (Exception cause)
        {
            // Not the request's token: cleanup is owed even after the run was interrupted.
            using var cleanup = new CancellationTokenSource(_cleanupTimeout);
            try
            {
                if (resource is not null)
                {
                    await ReleaseAsync(id, resource, cleanup.Token).ConfigureAwait(false);
                }
                else
                {
                    await DeleteAsync(api, request.Platform, id, cleanup.Token).ConfigureAwait(false);
                }
            }
            catch (Exception cleanupCause)
            {
                throw new AggregateException(
                    $"Limrun acquisition failed: {cause.Message}; cleanup also failed for {id}: {cleanupCause.Message}",
                    cause,
                    cleanupCause
                );
            }

            // The budget's token is not the caller's: a cancelled run surfaces as its own cancellation.
            if (cause is OperationCanceledException)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (budget.IsCancellationRequested)
                {
                    throw new TimeoutException(
                        $"Limrun instance {id} did not finish setting up within {_readyTimeout.TotalMinutes:0} minutes",
                        cause
                    );
                }
            }

            throw;
        }
    }

    private async Task<LeaseBinding> RejectWithAbortReasonAsync(
        string stateDirectory,
        AttachRequest request,
        CancellationToken cancellationToken,
        CancellationToken budget
    )
    {
        try
        {
            return await _host.AttachAsync(stateDirectory, request, budget).ConfigureAwait(false);
        }
        catch (AgentDeviceError cause)
            when (cause.Details is { } details
                && details.TryGetValue("reason", out var reason)
                && reason is "request_canceled"
            )
        {
            cancellationToken.ThrowIfCancellationRequested();
            budget.ThrowIfCancellationRequested();
            throw;
        }
    }

    public async Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
    {
        if (_held.TryGetValue(lease.Id, out var resource))
        {
            await ReleaseAsync(lease.Id, resource, cancellationToken).ConfigureAwait(false);
        }
    }

    private LimrunApi ApiFor(IReadOnlyDictionary<string, string?> environment)
    {
        var apiKey = Variable(environment, "LIMRUN_API_KEY");
        if (apiKey is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "LimrunSimulators requires LIMRUN_API_KEY in the run environment"
            );
        }

        return new LimrunApi(_http, apiKey, new Uri(Variable(environment, "LIMRUN_BASE_URL") ?? DefaultBaseUrl));
    }

    private JsonObject CreateBody(DeviceRequest request)
    {
        var spec = new JsonObject { ["hardTimeout"] = _options.HardTimeout ?? "1h" };
        if (_options.Region is not null)
        {
            spec["region"] = _options.Region;
        }

        if (request.Platform == MobilePlatform.Ios)
        {
            if (_options.Ios?.Model is { } model)
            {
                spec["model"] = model == LimrunIosModel.Ipad ? "ipad" : "iphone";
            }
        }
        else
        {
            if (_options.Android?.Model is { } model)
            {
                spec["model"] = model == LimrunAndroidModel.Tablet ? "tablet" : "phone";
            }

            spec["clues"] = new JsonArray(
                new JsonObject { ["kind"] = "OSVersion", ["osVersion"] = _options.Android?.OsVersion ?? "15" }
            );
        }

        return new JsonObject
        {
            ["metadata"] = new JsonObject
            {
                ["displayName"] = $"e2e {request.TargetName} worker {request.Slot + 1}",
                ["labels"] = new JsonObject
                {
                    ["source"] = "e2e",
                    ["run"] = request.RunId,
                    ["target"] = request.TargetName,
                    ["slot"] = request.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture),
                },
            },
            ["spec"] = spec,
        };
    }

    private async Task<LimrunInstance> ReadyAsync(
        LimrunApi api,
        MobilePlatform platform,
        LimrunInstance instance,
        CancellationToken cancellationToken
    )
    {
        var current = instance;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (current.State == "ready")
            {
                return current;
            }

            if (current.State == "terminated")
            {
                throw new InvalidOperationException(
                    $"Limrun instance {instance.Id} terminated before readiness: {current.ErrorMessage ?? current.TerminationReason ?? "unknown"}"
                );
            }

            await _delay(ReadyPoll, cancellationToken).ConfigureAwait(false);
            try
            {
                current = await api.GetAsync(platform, instance.Id, cancellationToken).ConfigureAwait(false);
            }
            catch (LimrunApiException cause) when (cause.Status == HttpStatusCode.NotFound)
            {
                // The regional create can precede the backend read model. The ready budget bounds the wait.
            }
        }
    }

    private static async Task DeleteAsync(
        LimrunApi api,
        MobilePlatform platform,
        string id,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await api.DeleteAsync(platform, id, cancellationToken).ConfigureAwait(false);
        }
        catch (LimrunApiException cause) when (cause.Status == HttpStatusCode.NotFound)
        {
            // An expired or already deleted instance needs no further cleanup.
        }
    }

    /// <summary>Stops the heartbeat, then the daemon and the device together, so one failing leaves the other cleaned. The device is held until both are.</summary>
    private async Task ReleaseAsync(string id, Held resource, CancellationToken cancellationToken)
    {
        if (resource.StopHeartbeat is { } stopHeartbeat)
        {
            await stopHeartbeat().ConfigureAwait(false);
        }

        var results = await Task.WhenAll(
                Settle(async () =>
                {
                    // A device that never became ready has no daemon to stop.
                    if (resource.Daemon is { } daemon)
                    {
                        await LimrunDaemon
                            .StopStartedDaemonAsync(resource.StateDirectory, daemon, _host, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    // `daemon stop --clean` may have removed it already.
                    if (System.IO.Directory.Exists(resource.Directory))
                    {
                        System.IO.Directory.Delete(resource.Directory, recursive: true);
                    }
                }),
                Settle(() => DeleteAsync(resource.Api, resource.Platform, id, cancellationToken))
            )
            .ConfigureAwait(false);
        var errors = results.OfType<Exception>().ToArray();
        if (errors.Length > 0)
        {
            throw new AggregateException(
                $"Could not fully release Limrun instance {id}: {string.Join("; ", errors.Select(error => error.Message))}",
                errors
            );
        }

        _held.TryRemove(id, out _);
    }

    private static async Task<Exception?> Settle(Func<Task> work)
    {
        try
        {
            await work().ConfigureAwait(false);
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }

    /// <summary>
    /// The environment the device's daemon starts with: the run's, minus any instance address or daemon setting of the
    /// user's that would select another device, plus this instance's address and token. The user's daemon policy stays,
    /// as the policy applies to the daemon and its clients alike.
    /// </summary>
    private static Dictionary<string, string?> DriverEnvironment(
        IReadOnlyDictionary<string, string?> environment,
        LimrunInstance instance,
        MobilePlatform platform,
        string home
    )
    {
        var result = new Dictionary<string, string?>(environment, StringComparer.Ordinal);
        foreach (var key in result.Keys.ToArray())
        {
            if (key == "AGENT_DEVICE_DAEMON_POLICY")
            {
                continue;
            }

            if (
                key.StartsWith("LIM_IOS_INSTANCE_", StringComparison.Ordinal)
                || key.StartsWith("LIM_ANDROID_INSTANCE_", StringComparison.Ordinal)
                || key.StartsWith("AGENT_DEVICE_", StringComparison.Ordinal)
            )
            {
                result.Remove(key);
            }
        }

        if (instance.ApiUrl is not { Length: > 0 } apiUrl || instance.Token is not { Length: > 0 } token)
        {
            throw new InvalidOperationException(
                $"Limrun instance {instance.Id} has no control endpoint or token. Use an API key with full control."
            );
        }

        var prefix = platform == MobilePlatform.Ios ? "LIM_IOS_INSTANCE" : "LIM_ANDROID_INSTANCE";
        result[$"{prefix}_URL"] = apiUrl;
        result[$"{prefix}_TOKEN"] = token;
        if (platform == MobilePlatform.Android)
        {
            result["LIM_ANDROID_INSTANCE_ADB_URL"] = instance.AdbWebSocketUrl is { Length: > 0 } adbUrl
                ? adbUrl
                : throw new InvalidOperationException($"Limrun instance {instance.Id} has no ADB endpoint");
        }

        result["LIMRUN_KEEP_ALIVE"] = "true";
        result["AGENT_DEVICE_HOME"] = home;
        return result;
    }

    private static string? Variable(IReadOnlyDictionary<string, string?> environment, string name) =>
        environment.TryGetValue(name, out var value) && value?.Trim() is { Length: > 0 } trimmed ? trimmed : null;
}
