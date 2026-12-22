// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.StateFixtures;

namespace E2E.Mobile.Tests.StateLifecycle;

/// <summary>Upstream's <c>describe('DeviceProvider.storage seam')</c> of <c>state-lifecycle.test.ts</c>.</summary>
public sealed class DeviceProviderStorageSeamTests
{
    private static async Task<EngineException> Rejection(Task pending) =>
        await Assert.ThrowsAnyAsync<EngineException>(() => pending);

    /// <summary>A started worker, and what starts another over the same resource. .NET-only: the port's runtime keeps one in-flight set per slot, so a worker started again waits for the commands the disposed one abandoned; upstream's new worker is a new surface with none. The replacement runs on a runtime of its own.</summary>
    private sealed record Rig(StateHarness H, MobilePrepareResult Prepared, Func<StateHarness> Replacement);

    /// <summary>A lease a provider returns that carries a field upstream's lease shape allows but the port's typed <see cref="DeviceLease"/> does not.</summary>
    private sealed class SecretTokenLease : DeviceLease
    {
        public string? SecretToken { get; init; }
    }

    private static async Task<Rig> StartAsync(
        IDeviceProvider provider,
        MobilePlatform platform,
        string runId,
        string? bundleId = "com.example.cloud",
        string? appPath = null,
        string deviceName = "iPhone",
        string deviceId = "r-1",
        Func<IReadOnlyDictionary<string, string?>>? stateEnvironment = null,
        bool pinned = true,
        bool open = true
    )
    {
        StateHarness Make() =>
            StateHarness.Create(
                options => options with { Platform = platform, Provider = provider },
                pinned,
                app => app with { BundleId = bundleId, AppPath = appPath },
                target: "cloud",
                runId: runId
            );
        var h = Make();
        if (stateEnvironment is not null)
        {
            h.Runtime.StateEnvironment = stateEnvironment;
        }

        var prepared = await h.H.Engine.PrepareAsync(
            h.H.PrepareInfo(slots: 1, targetName: "cloud") with
            {
                RunId = runId,
            },
            CancellationToken.None
        );
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
        {
            ["platform"] = platform.WireName(),
            ["target"] = "mobile",
            ["device"] = deviceName,
            ["id"] = deviceId,
            ["kind"] = platform == MobilePlatform.Ios ? "simulator" : "emulator",
            ["booted"] = true,
        });
        await h.StartAsync(prepared);
        if (open)
        {
            await h.OpenAsync();
        }

        return new Rig(h, prepared, () =>
        {
            var replacement = Make();
            replacement.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
            {
                ["platform"] = platform.WireName(),
                ["target"] = "mobile",
                ["device"] = deviceName,
                ["id"] = deviceId,
                ["kind"] = platform == MobilePlatform.Ios ? "simulator" : "emulator",
                ["booted"] = true,
            });
            return replacement;
        });
    }

    [Fact]
    public async Task Partial_Enables_storage_on_hosted_providers_with_storage_passes_travelled_lease_fields_only_and_scrubs_dirty_state()
    {
        var events = new List<string>();
        DeviceLease? seenLease = null;
        DeviceStorageContext? seenContext = null;
        var provider = new StorageTestProvider(
            "cloud-farm",
            "lease-42",
            "Pixel Cloud",
            new StorageHooks
            {
                Get = (lease, context, _) =>
                {
                    seenLease = lease;
                    seenContext = context;
                    events.Add($"get:{lease.Id}");
                    return Task.FromResult(BlobState(new JsonObject { ["token"] = "remote-alice" }));
                },
                Set = (lease, _, context, _) =>
                {
                    context.OnMutate?.Invoke();
                    events.Add($"set:{lease.Id}");
                    return Task.CompletedTask;
                },
                Clear = (lease, _, _) =>
                {
                    events.Add($"clear:{lease.Id}");
                    return Task.CompletedTask;
                },
            },
            () =>
                new SecretTokenLease
                {
                    Id = "lease-42",
                    Device = "Pixel Cloud",
                    Daemon = new DeviceDaemon("https://farm.example.test"),
                    SecretToken = "runner-only",
                }
        );
        var rig = await StartAsync(
            provider,
            MobilePlatform.Android,
            "run-cloud",
            "com.example.cloud",
            deviceName: "Pixel Cloud",
            deviceId: "remote-1",
            stateEnvironment: () => new Dictionary<string, string?> { ["CLOUD_KEY"] = "k" }
        );
        var h = rig.H;
        Assert.True(h.DeclaresStorage);
        var captured = await h.GetStorageAsync(StateCall());
        Assert.Equal("lease-42", seenLease!.Id);
        Assert.Equal("https://farm.example.test", seenLease.Daemon!.BaseUrl);
        Assert.Equal("Pixel Cloud", seenLease.Device);
        Assert.Null(seenLease.DeviceId);
        Assert.Null(seenLease.Client);
        Assert.Null(seenLease.InstalledApp);
        Assert.Equal("k", seenContext!.Env["CLOUD_KEY"]);
        // .NET-only: the provider's lease carries a secretToken the port's typed DeviceLease does not, so the seen lease (the travelled one) has none.
        Assert.IsType<DeviceLease>(seenLease);
        await h.EndAttemptAsync();

        await h.OpenAsync();
        await h.SetStorageAsync(captured, StateCall());
        await h.EndAttemptAsync();
        Assert.Equal(["get:lease-42", "clear:lease-42", "set:lease-42", "clear:lease-42"], events);
    }

    [Fact]
    public async Task Retries_failed_clear_on_open_and_worker_dispose_and_honors_cancellation_timeout()
    {
        var failClearsRemaining = 2;
        var clearCalls = 0;
        TaskCompletionSource? releaseRestore = null;
        var provider = new StorageTestProvider(
            "flaky-clear-farm",
            "lease-retry",
            storage: new StorageHooks
            {
                Get = (_, _, ct) =>
                    ct.IsCancellationRequested
                        ? throw new InvalidOperationException("aborted")
                        : Task.FromResult(BlobState(new JsonObject { ["ok"] = true })),
                Set = (_, _, _, _) =>
                {
                    releaseRestore = new TaskCompletionSource();
                    return releaseRestore.Task;
                },
                Clear = (_, _, _) =>
                {
                    clearCalls++;
                    if (failClearsRemaining > 0)
                    {
                        failClearsRemaining--;
                        throw new InvalidOperationException("temporary clear error");
                    }

                    return Task.CompletedTask;
                },
            }
        );
        var rig = await StartAsync(provider, MobilePlatform.Ios, "run-retry", open: false);
        var h = rig.H;
        await h.OpenAsync();
        await h.GetStorageAsync(StateCall());
        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.EndAttemptAsync())).Code);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.OpenAsync())).Code);
        await h.OpenAsync();
        Assert.Equal(3, clearCalls);

        using var abort = new CancellationTokenSource();
        await abort.CancelAsync();
        Assert.Equal("CANCELLED", (await Rejection(h.GetStorageAsync(StateCall(5_000, abort.Token)))).Code);
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Rejection(h.SetStorageAsync(BlobState(new JsonObject()), StateCall(25)))).Code
        );
        releaseRestore?.SetResult();

        failClearsRemaining = 3;
        var closedSessions = 0;
        h.Fake.Respond(DeviceMethods.SessionsClose, _ =>
        {
            closedSessions++;
            return new JsonObject { ["closed"] = true };
        });
        await h.GetStorageAsync(StateCall());
        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.EndAttemptAsync())).Code);
        using var reuse = new CancellationTokenSource();
        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.DisposeWorkerAsync(reuse: reuse.Token))).Code);
        Assert.Equal(5, clearCalls);
        Assert.Equal(1, closedSessions);

        Assert.Equal("ENGINE_FAILURE", (await Rejection(RestartAsync(rig))).Code);
        Assert.Equal(6, clearCalls);

        await RestartAsync(rig);
        Assert.Equal(7, clearCalls);
    }

    private static async Task RestartAsync(Rig rig)
    {
        var replacement = rig.Replacement();
        await replacement.StartAsync(rig.Prepared);
        await replacement.OpenAsync();
    }

    [Fact]
    public async Task Partial_Validates_provider_storage_preserves_INVALID_STATE_and_clears_rejected_operations_once()
    {
        // .NET-only: upstream's badShape (a storage with only get) is not expressible, because IDeviceProviderStorage has get, set, and clear by type.
        var stateless = new StorageTestProvider("stateless");
        var statelessRig = await StartAsync(stateless, MobilePlatform.Ios, "run-stateless", deviceId: "r-0");
        Assert.False(statelessRig.H.DeclaresStorage);

        var clearCalls = 0;
        // .NET-only: upstream's {} and { data: 'not-a-blob' } capture cases are collapsed into the null-Data case, because EngineStorageData.Data is a byte[] (the port's Blob equivalent) and a string data cannot be represented.
        var badCaptures = new (EngineStorageData? Value, string ExpectedDetail)[]
        {
            (null, "must return { data, expiresAt? }"),
            (new EngineStorageData(null!), "data: expected bytes"),
            (
                new EngineStorageData("ok"u8.ToArray(), "not-a-timestamp"),
                "expiresAt must be a valid ISO-8601 timestamp"
            ),
        };
        var captureIdx = 0;
        var provider = new StorageTestProvider(
            "bad-payload-farm",
            "lease-bad",
            storage: new StorageHooks
            {
                Get = (_, _, _) => Task.FromResult(badCaptures[captureIdx++].Value!),
                Set = (_, _, _, _) =>
                    throw new EngineException("INVALID_STATE", "snapshot rejected before mutation", retryable: false),
                Clear = (_, _, _) =>
                {
                    clearCalls++;
                    return Task.CompletedTask;
                },
            }
        );
        var h = (await StartAsync(provider, MobilePlatform.Ios, "run-bad")).H;

        foreach (var (_, expectedDetail) in badCaptures)
        {
            var failure = await Rejection(h.GetStorageAsync(StateCall()));
            Assert.Equal("ENGINE_FAILURE", failure.Code);
            Assert.Contains(expectedDetail, failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal(
            "INVALID_STATE",
            (await Rejection(h.SetStorageAsync(BlobState(new JsonObject { ["bad"] = true }), StateCall()))).Code
        );
        await h.EndAttemptAsync();
        Assert.Equal(1, clearCalls);
    }

    [Fact]
    public async Task Drains_timed_out_restore_before_scrubbing_late_onMutate_and_blocks_reuse_if_dispose_cannot_drain_it()
    {
        var events = new List<string>();
        TaskCompletionSource? releaseLateRestore = null;
        var restoreCall = 0;
        var provider = new StorageTestProvider(
            "slow-restore-farm",
            "lease-slow",
            storage: new StorageHooks
            {
                Get = (_, _, _) => Task.FromResult(BlobState(new JsonObject())),
                Set = async (_, _, context, _) =>
                {
                    restoreCall++;
                    if (restoreCall == 1)
                    {
                        var late = new TaskCompletionSource();
                        releaseLateRestore = late;
                        await late.Task;
                        context.OnMutate?.Invoke();
                        events.Add("restore-late-mutate");
                        return;
                    }

                    await new TaskCompletionSource().Task;
                },
                Clear = (_, _, _) =>
                {
                    events.Add("clear");
                    return Task.CompletedTask;
                },
            }
        );
        var rig = await StartAsync(provider, MobilePlatform.Ios, "run-slow", deviceId: "r-slow", open: false);
        var h = rig.H;
        var closedSessions = 0;
        h.Fake.Respond(DeviceMethods.SessionsClose, _ =>
        {
            closedSessions++;
            return new JsonObject { ["closed"] = true };
        });

        await h.OpenAsync();
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Rejection(h.SetStorageAsync(BlobState(new JsonObject()), StateCall(20)))).Code
        );
        var ending = h.EndAttemptAsync();
        await Task.Delay(25);
        Assert.Empty(events);
        releaseLateRestore?.SetResult();
        await ending;
        Assert.Equal(["restore-late-mutate", "clear"], events);

        await h.OpenAsync();
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Rejection(h.SetStorageAsync(BlobState(new JsonObject()), StateCall(20)))).Code
        );
        using var reuse = new CancellationTokenSource();
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Rejection(h.DisposeWorkerAsync(timeoutMs: 30, reuse: reuse.Token))).Code
        );
        Assert.Equal(1, closedSessions);
        var undrained = await Rejection(RestartAsync(rig));
        Assert.Equal("ENGINE_FAILURE", undrained.Code);
        Assert.Contains("undrained", undrained.Message, StringComparison.Ordinal);
        Assert.Equal(["restore-late-mutate", "clear"], events);
    }

    [Fact]
    public async Task Drains_in_flight_device_commands_before_clearing_and_clears_every_app_touched_on_a_handle()
    {
        var events = new List<string>();
        TaskCompletionSource? releaseOpen = null;
        var provider = new StorageTestProvider(
            "multi-app-farm",
            "lease-multi",
            storage: new StorageHooks
            {
                Get = (_, context, _) => Task.FromResult(BlobState(new JsonObject { ["appId"] = context.AppId })),
                Set = (_, _, context, _) =>
                {
                    context.OnMutate?.Invoke();
                    return Task.CompletedTask;
                },
                Clear = (_, context, _) =>
                {
                    events.Add($"clear:{context.AppId}");
                    return Task.CompletedTask;
                },
            }
        );
        var rig = await StartAsync(
            provider,
            MobilePlatform.Ios,
            "run-multi",
            bundleId: null,
            appPath: "/builds/app.app",
            deviceId: "r-multi",
            pinned: false,
            open: false
        );
        var h = rig.H;
        var installCount = 0;
        h.Fake.Respond(DeviceMethods.AppsInstall, _ =>
        {
            installCount++;
            var id = installCount == 1 ? "com.example.a" : "com.example.b";
            return new JsonObject { ["package"] = id, ["bundleId"] = id };
        });
        h.Fake.RespondAsync(DeviceMethods.AppsOpen, async (_, _) =>
        {
            var gate = new TaskCompletionSource();
            releaseOpen = gate;
            await gate.Task;
            events.Add("open-settled");
            return new JsonObject { ["appName"] = "A", ["bundleId"] = "com.example.a" };
        });
        await h.OpenAsync();

        await h.Surface.InstallAppAsync("/builds/app.app", new InstallAppOptions(), CancellationToken.None);
        await h.SetStorageAsync(BlobState(new JsonObject()), StateCall());
        await h.Surface.InstallAppAsync("/builds/app.app", new InstallAppOptions(), CancellationToken.None);
        await h.GetStorageAsync(StateCall());

        using var openAbort = new CancellationTokenSource();
        var pendingOpen = h.Surface.OpenAppAsync("com.example.b", new OpenAppOptions(), openAbort.Token);
        await Eventually(() => h.Fake.Methods().Contains("apps.open"));
        await openAbort.CancelAsync();
        Assert.Equal("CANCELLED", (await Rejection(pendingOpen)).Code);

        var ending = h.EndAttemptAsync();
        await Task.Delay(25);
        Assert.Empty(events);
        releaseOpen?.SetResult();
        await ending;
        Assert.Equal(["open-settled", "clear:com.example.a", "clear:com.example.b"], events);
    }

    [Fact]
    public async Task Keeps_raw_third_party_provider_error_text_in_cause_only_and_never_echoes_it_into_EngineError_message()
    {
        var provider = new StorageTestProvider(
            "leaky-error-farm",
            "lease-secret",
            storage: new StorageHooks
            {
                Get = (_, _, _) => Task.FromResult(BlobState(new JsonObject())),
                Set = (_, _, _, _) => throw new InvalidOperationException("token=abc123"),
            }
        );
        var h = (await StartAsync(provider, MobilePlatform.Ios, "run-secret", deviceId: "r-secret")).H;

        var err = await Rejection(h.SetStorageAsync(BlobState(new JsonObject()), StateCall()));
        Assert.Equal("ENGINE_FAILURE", err.Code);
        Assert.DoesNotContain("abc123", err.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<Exception>(err.InnerException);
        Assert.Contains("abc123", err.InnerException!.Message, StringComparison.Ordinal);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition never held");
            await Task.Delay(5);
        }
    }
}
