// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile.State;

/// <summary>Where a worker's cleanup receipt lives. Upstream's <c>SlotTaintKey</c>.</summary>
internal sealed record SlotTaintKey(string Directory, string Session, string? LeaseId = null);

/// <summary>What a backend call is given. Upstream's <c>StateBackendCall</c>; <see cref="Signal"/> is its <c>signal</c> and <see cref="Timeout"/> its <c>timeoutMs</c>.</summary>
internal sealed record StateBackendCall(
    string AppId,
    TimeSpan Timeout,
    CancellationToken Signal,
    Action? OnMutate = null
);

/// <summary>Reads, replaces, and clears an app's storage on the worker's device. Upstream's <c>StorageBackend</c>.</summary>
internal interface IStorageBackend
{
    Task<EngineStorageData> GetAsync(StateBackendCall call);

    Task SetAsync(EngineStorageData storage, StateBackendCall call);

    Task ClearAsync(StateBackendCall call);
}

/// <summary>
/// What the lifecycle asks of the worker's surface: the four callbacks upstream's <c>MobileStateLifecycle</c> constructor takes
/// (<c>trackDeviceCommand</c>, <c>settleDeviceCommands</c>, <c>runAppOperation</c>, <c>onScreenMutated</c>). .NET-only: an interface, since a
/// C# delegate cannot be generic over a call.
/// </summary>
internal interface IStateLifecycleHost
{
    Task TrackDeviceCommand(Task pending);

    Task SettleDeviceCommandsAsync(CancellationToken cancellationToken);

    Task<T> RunAppOperationAsync<T>(CancellationToken cancellationToken, string label, Func<string, Task<T>> run);

    void OnScreenMutated(string? closedApp = null);
}

/// <summary>Tracks which apps a handle left dirty on a device, receipts what it must still wipe, and wipes it. Upstream's <c>state/lifecycle.ts</c>.</summary>
internal sealed partial class MobileStateLifecycle(IStateLifecycleHost host, TimeProvider? clock = null)
{
    private static readonly TimeSpan DefaultCleanupTimeout = TimeSpan.FromSeconds(30);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private IStorageBackend? _backend;
    private SlotTaintKey? _slot;
    private int _pending;
    private readonly HashSet<string> _dirtyAppIds = new(StringComparer.Ordinal);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SafeBundleId();

    /// <summary>Whether the value is a bundle id or Android package name. Upstream's <c>isValidAppId</c>.</summary>
    public static bool IsValidAppId(string value) =>
        SafeBundleId().IsMatch(value)
        && value.Contains('.', StringComparison.Ordinal)
        && !value.Contains("..", StringComparison.Ordinal);

    /// <summary>A fresh receipt directory in the temporary directory, whose root is named by <paramref name="readEnvironment"/> (<c>TMPDIR</c>, or <c>TEMP</c> on Windows) before the system's. Upstream's <c>receiptDirectory</c>.</summary>
    public static string ReceiptDirectory(Func<string, string?>? readEnvironment = null)
    {
        var variable = OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR";
        var root = readEnvironment?.Invoke(variable) is { Length: > 0 } scripted ? scripted : Path.GetTempPath();
        return Path.GetFullPath(Path.Combine(root, $"e2e-mobile-storage-taint-{Guid.NewGuid():D}"));
    }

    public static string TaintFilePath(SlotTaintKey slot)
    {
        var key = new JsonArray(
            JsonValue.Create(slot.Session),
            slot.LeaseId is null ? null : JsonValue.Create(slot.LeaseId)
        ).ToJsonString();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(slot.Directory, $"{hash}.json");
    }

    private static EngineException Failure(string message, Exception? cause = null) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false, cause);

    private static List<string> ReadSlotTaint(SlotTaintKey slot)
    {
        var file = TaintFilePath(slot);
        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (Exception cause) when (cause is FileNotFoundException or DirectoryNotFoundException)
        {
            return [];
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            throw Failure("mobile storage slot has an unreadable receipt; use a clean device in a new run", cause);
        }

        try
        {
            if (
                StateCodec.ParseJson(text) is JsonObject receipt
                && receipt["appIds"] is JsonArray ids
                && receipt["undrained"] is JsonValue flag
                && flag.TryGetValue<bool>(out var undrained)
            )
            {
                var appIds = new List<string>();
                foreach (var id in ids)
                {
                    if (id is not JsonValue value || !value.TryGetValue<string>(out var text2) || !IsValidAppId(text2))
                    {
                        throw new JsonException("invalid app id");
                    }

                    appIds.Add(text2);
                }

                if (!undrained)
                {
                    return appIds;
                }
            }
            else
            {
                throw new JsonException("invalid receipt");
            }
        }
        catch (JsonException cause)
        {
            throw Failure("mobile storage slot has an unreadable receipt; use a clean device in a new run", cause);
        }

        throw Failure("mobile storage slot has an undrained operation; use a clean device in a new run");
    }

    [SlopwatchSuppress("SW003", "The write failure is the one to report, not the cleanup failure")]
    private static void WriteSlotTaint(SlotTaintKey slot, IReadOnlyCollection<string> dirty, bool undrained)
    {
        var file = TaintFilePath(slot);
        var temporary = $"{file}.{Guid.NewGuid():D}";
        try
        {
            if (!undrained && dirty.Count == 0)
            {
                File.Delete(file);
                return;
            }

            var directory = Path.GetDirectoryName(file)!;
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(directory);
            }
            else
            {
                Directory.CreateDirectory(
                    directory,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }

            var body = new JsonObject
            {
                ["appIds"] = new JsonArray([.. dirty.Select(id => (JsonNode?)JsonValue.Create(id))]),
                ["undrained"] = undrained,
            }.ToJsonString();
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }

                stream.Write(Encoding.UTF8.GetBytes(body));
            }

            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception) when (cause is not null)
            {
                // The write failure is the one to report.
            }

            throw Failure("could not persist the mobile storage cleanup receipt in the OS temporary directory", cause);
        }
    }

    /// <summary>Removes a receipt directory when its run is over. Upstream's <c>pruneDirtySlotLedger</c>.</summary>
    [SlopwatchSuppress("SW003", "A ledger that stays is cleaned with the temporary directory")]
    public static void PruneDirtySlotLedger(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // A ledger that stays is cleaned with the temporary directory.
        }
    }

    /// <summary>The backend of a leased device: the storage its provider declares. Upstream's <c>createLeaseStorageBackend</c>.</summary>
    public static IStorageBackend CreateLeaseStorageBackend(
        IDeviceProvider provider,
        DeviceLease lease,
        MobilePlatform platform,
        string runId,
        string targetName,
        IReadOnlyDictionary<string, string?> env
    ) => new LeaseStorageBackend(provider, lease, platform, runId, targetName, env);

    private sealed class LeaseStorageBackend(
        IDeviceProvider provider,
        DeviceLease lease,
        MobilePlatform platform,
        string runId,
        string targetName,
        IReadOnlyDictionary<string, string?> env
    ) : IStorageBackend
    {
        private DeviceStorageContext Context(StateBackendCall call) =>
            new()
            {
                Platform = platform,
                AppId = call.AppId,
                RunId = runId,
                TargetName = targetName,
                Env = env,
                Timeout = call.Timeout,
                OnMutate = call.OnMutate,
            };

        public Task<EngineStorageData> GetAsync(StateBackendCall call) =>
            DeviceProviders.GetLeaseStorageAsync(provider, lease, Context(call), call.Signal);

        public Task SetAsync(EngineStorageData storage, StateBackendCall call) =>
            DeviceProviders.SetLeaseStorageAsync(provider, lease, storage, Context(call), call.Signal);

        public Task ClearAsync(StateBackendCall call) =>
            DeviceProviders.ClearLeaseStorageAsync(provider, lease, Context(call), call.Signal);
    }

    public bool HasBackend => _backend is not null;

    public bool NeedsCleanup => _pending > 0 || _dirtyAppIds.Count > 0;

    /// <summary>Starts the lifecycle on a slot, taking over the apps an earlier worker left dirty there. Upstream's <c>attach</c>.</summary>
    public void Attach(IStorageBackend? backend, SlotTaintKey slot)
    {
        var appIds = ReadSlotTaint(slot);
        if (appIds.Count > 0 && backend is null)
        {
            throw Failure(
                "mobile storage slot needs cleanup but storage is unavailable; use a clean device in a new run"
            );
        }

        _backend = backend;
        _slot = slot;
        foreach (var appId in appIds)
        {
            _dirtyAppIds.Add(appId);
        }
    }

    public void Detach()
    {
        _backend = null;
        _slot = null;
        _dirtyAppIds.Clear();
    }

    private Task<T> TrackState<T>(Func<Task<T>> run)
    {
        var slot = _slot ?? throw DeviceSupport.Unsupported("mobile session storage is unavailable on this device");
        WriteSlotTaint(slot, _dirtyAppIds, true);
        Interlocked.Increment(ref _pending);
        async Task<T> Settled()
        {
            try
            {
                return await run().ConfigureAwait(false);
            }
            finally
            {
                var left = Interlocked.Decrement(ref _pending);
                if (ReferenceEquals(_slot, slot))
                {
                    WriteSlotTaint(slot, _dirtyAppIds, left > 0);
                }
            }
        }

        var pending = Settled();
        host.TrackDeviceCommand(pending);
        return pending;
    }

    private async Task<T> WithOperationBudgetAsync<T>(
        TimeSpan timeout,
        CancellationToken operationSignal,
        string label,
        Func<CancellationToken, Func<TimeSpan>, Task<T>> run
    )
    {
        if (operationSignal.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"{label} cancelled");
        }

        if (timeout == Timeout.InfiniteTimeSpan)
        {
            timeout = Time.Unbounded;
        }

        var deadline = _clock.GetUtcNow() + timeout;
        TimeSpan Remaining()
        {
            var left = deadline - _clock.GetUtcNow();
            return left < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : left;
        }

        using var timeoutSource = new CancellationTokenSource(
            timeout < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : timeout,
            _clock
        );
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(operationSignal, timeoutSource.Token);
        try
        {
            return await Timing
                .RaceAbortAsync(() => run(linked.Token, Remaining), linked.Token, label)
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (operationSignal.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled($"{label} cancelled");
            }

            if (timeoutSource.IsCancellationRequested)
            {
                throw new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    $"{label} timed out after {(long)timeout.TotalMilliseconds}ms",
                    retryable: false
                );
            }

            if (cause is OperationCanceledException)
            {
                throw DeviceSupport.Cancelled($"{label} cancelled");
            }

            throw;
        }
    }

    private Task<T> Operate<T>(
        OperationContext operation,
        string action,
        Func<IStorageBackend, StateBackendCall, Task<T>> run
    )
    {
        var backend = _backend
            ?? throw DeviceSupport.Unsupported("mobile session storage is unavailable on this device");
        var label = $"{action} mobile session state";
        var restoring = action == "restoring";
        return WithOperationBudgetAsync(
            operation.Timeout ?? Time.Unbounded,
            operation.Signal,
            label,
            (signal, remaining) => host.RunAppOperationAsync(signal, label, appId => TrackState(async () =>
                    {
                        if (_slot?.LeaseId is not null)
                        {
                            _dirtyAppIds.Add(appId);
                        }

                        var mutated = false;
                        void OnMutate()
                        {
                            if (mutated)
                            {
                                return;
                            }

                            mutated = true;
                            _dirtyAppIds.Add(appId);
                            host.OnScreenMutated();
                        }

                        try
                        {
                            var result = await run(backend, new StateBackendCall(appId, remaining(), signal, OnMutate))
                                .ConfigureAwait(false);
                            _dirtyAppIds.Add(appId);
                            return result;
                        }
                        finally
                        {
                            if (mutated)
                            {
                                host.OnScreenMutated(restoring ? appId : null);
                            }
                        }
                    }))
        );
    }

    /// <summary>Reads the pinned app's storage. Upstream's <c>capture</c>.</summary>
    public Task<EngineStorageData> CaptureAsync(OperationContext operation) =>
        Operate(operation, "capturing", (backend, call) => backend.GetAsync(call));

    /// <summary>Replaces the pinned app's storage. Upstream's <c>restore</c>.</summary>
    public Task RestoreAsync(EngineStorageData state, OperationContext operation) =>
        Operate<bool>(operation, "restoring", async (backend, call) =>
        {
            await backend.SetAsync(state, call).ConfigureAwait(false);
            call.OnMutate?.Invoke();
            return true;
        });

    /// <summary>Waits for the commands in flight, then wipes every app the handle left dirty. Upstream's <c>drainAndScrub</c>.</summary>
    public async Task DrainAndScrubAsync(CancellationToken signal, TimeSpan? timeout = null)
    {
        var backend = _backend;
        if (!NeedsCleanup || backend is null)
        {
            return;
        }

        try
        {
            await WithOperationBudgetAsync(
                    timeout ?? DefaultCleanupTimeout,
                    signal,
                    "clearing restored mobile session state",
                    async (budgetSignal, remaining) =>
                    {
                        await host.SettleDeviceCommandsAsync(budgetSignal).ConfigureAwait(false);
                        foreach (var appId in _dirtyAppIds.ToList())
                        {
                            if (budgetSignal.IsCancellationRequested)
                            {
                                return true;
                            }

                            await TrackState(async () =>
                                {
                                    await backend
                                        .ClearAsync(new StateBackendCall(appId, remaining(), budgetSignal))
                                        .ConfigureAwait(false);
                                    _dirtyAppIds.Remove(appId);
                                    return true;
                                })
                                .ConfigureAwait(false);
                        }

                        return true;
                    }
                )
                .ConfigureAwait(false);
        }
        finally
        {
            host.OnScreenMutated();
        }
    }
}
