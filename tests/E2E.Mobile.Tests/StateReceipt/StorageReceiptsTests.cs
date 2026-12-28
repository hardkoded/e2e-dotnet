// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.StateFixtures;

namespace E2E.Mobile.Tests.StateReceipt;

/// <summary>Upstream's <c>describe('storage receipts')</c> of <c>state-receipt.test.ts</c>.</summary>
public sealed class StorageReceiptsTests : StateTestBase
{
    private static readonly EngineStorageData Snapshot = new(Blob.FromBytes("session"u8.ToArray()));

    private sealed class Slot
    {
        public required StateHarness Original { get; init; }

        public required string ReceiptDir { get; init; }

        public required MobilePrepareResult Prepared { get; init; }

        public required Func<Task> Replace { get; init; }

        public required Func<Task> ReplaceWithoutStorage { get; init; }

        public int ClearCalls;

        public int FailClears;

        public Func<Task<EngineStorageData>> Get { get; init; } = default!;
    }

    private static async Task<Slot> SlotAsync(
        Func<DeviceLease, EngineStorageData, DeviceStorageContext, CancellationToken, Task> set,
        Func<DeviceLease, DeviceStorageContext, CancellationToken, Task<EngineStorageData>>? get = null,
        Action<Dictionary<string, string?>>? environment = null
    )
    {
        Slot? slot = null;
        var hooks = new StorageHooks
        {
            Get = get ?? ((_, _, _) => Task.FromResult(Snapshot)),
            Set = set,
            Clear = (_, _, _) =>
            {
                Interlocked.Increment(ref slot!.ClearCalls);
                if (Interlocked.Decrement(ref slot.FailClears) >= 0)
                {
                    throw new InvalidOperationException("cleanup failed");
                }

                Interlocked.Exchange(ref slot.FailClears, 0);
                return Task.CompletedTask;
            },
        };
        var provider = new StorageTestProvider("receipt-test", storage: hooks);
        var statelessProvider = new StorageTestProvider("receipt-test");
        StateHarness Make(IDeviceProvider device) =>
            StateHarness.Create(
                options => options with { Provider = device },
                app: app => app with { BundleId = "com.example.app" },
                runId: "storage-receipt"
            );

        var original = Make(provider);
        environment?.Invoke(original.H.Environment);
        var prepared = await original.H.Engine.PrepareAsync(
            original.H.PrepareInfo(slots: 1) with
            {
                RunId = "storage-receipt",
            },
            CancellationToken.None
        );
        await original.StartAsync(prepared);
        await original.OpenAsync();
        slot = new Slot
        {
            Original = original,
            ReceiptDir = prepared.ReceiptDir!,
            Prepared = prepared,
            Replace = async () =>
            {
                var replacement = Make(provider);
                await replacement.StartAsync(prepared);
                await replacement.OpenAsync();
            },
            ReplaceWithoutStorage = async () =>
            {
                var replacement = Make(statelessProvider);
                await replacement.StartAsync(prepared);
                await replacement.OpenAsync();
            },
            Get = () => original.GetStorageAsync(StateCall(5_000)),
        };
        return slot;
    }

    private static OperationContext Call(int timeoutMs = 5_000) => StateCall(timeoutMs);

    private static async Task<EngineException> Rejection(Task pending) =>
        await Assert.ThrowsAnyAsync<EngineException>(() => pending);

    private static async Task<EngineException> Rejection(Func<Task> call) =>
        await Assert.ThrowsAnyAsync<EngineException>(call);

    [Fact]
    public async Task Clears_a_failed_capture_before_a_replacement_worker_can_reuse_the_signed_in_app()
    {
        var slot = await SlotAsync(
            (_, _, _, _) => Task.CompletedTask,
            (_, _, _) => throw new InvalidOperationException("capture failed")
        );
        Assert.Equal("ENGINE_FAILURE", (await Rejection(slot.Original.GetStorageAsync(Call()))).Code);
        await slot.Replace();
        Assert.Equal(1, slot.ClearCalls);
    }

    [Fact]
    public async Task Clears_a_partial_restore_even_when_the_provider_never_calls_onMutate()
    {
        var slot = await SlotAsync((_, _, _, _) => throw new InvalidOperationException("failed after writing"));
        Assert.Equal("ENGINE_FAILURE", (await Rejection(slot.Original.SetStorageAsync(Snapshot, Call()))).Code);
        await slot.Original.EndAttemptAsync();
        Assert.Equal(1, slot.ClearCalls);
    }

    [Fact]
    public async Task Preserves_SESSION_INVALID_without_exposing_the_rejected_session()
    {
        var slot = await SlotAsync((_, _, _, _) => throw new ConfigurationException("SESSION_INVALID", "token=secret"));
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            slot.Original.SetStorageAsync(Snapshot, Call())
        );
        Assert.Equal("SESSION_INVALID", refused.Code);
        Assert.DoesNotContain("token=secret", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Revokes_a_restore_queued_behind_launch_before_worker_cleanup_and_lease_reuse()
    {
        var restored = 0;
        var slot = await SlotAsync(
            (_, _, _, _) =>
            {
                Interlocked.Increment(ref restored);
                return Task.CompletedTask;
            }
        );
        var original = slot.Original;
        await slot.Get();
        var launch = new TaskCompletionSource<JsonNode?>();
        original.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => launch.Task);
        var opening = original.OpenAppAsync(Call());
        await Eventually(() => original.Fake.Methods().Contains("apps.open"));
        var restoring = original.SetStorageAsync(Snapshot, Call());
        var disposal = original.DisposeWorkerAsync(reuse: new CancellationTokenSource().Token);
        launch.SetResult(new JsonObject { ["appBundleId"] = "com.example.app" });
        await disposal;
        await Task.WhenAny(Task.WhenAll(opening.ContinueWith(_ => { }), restoring.ContinueWith(_ => { })));
        Assert.Equal("INVALID_STATE", (await Rejection(restoring)).Code);
        Assert.Equal(0, restored);
        Assert.Equal(1, slot.ClearCalls);
        await slot.Replace();
        Assert.Equal(1, slot.ClearCalls);
    }

    [Fact]
    public async Task Deducts_time_spent_waiting_for_a_launch_from_the_provider_restore_budget()
    {
        TimeSpan? budget = null;
        var slot = await SlotAsync(
            (_, _, context, _) =>
            {
                budget ??= context.Timeout;
                return Task.CompletedTask;
            }
        );
        var original = slot.Original;
        var launch = new TaskCompletionSource<JsonNode?>();
        original.Fake.RespondAsync(DeviceMethods.AppsOpen, (_, _) => launch.Task);
        var opening = original.OpenAppAsync(Call());
        await Eventually(() => original.Fake.Methods().Contains("apps.open"));
        try
        {
            var restoring = original.SetStorageAsync(Snapshot, Call());
            original.H.Clock.Advance(TimeSpan.FromSeconds(4));
            launch.SetResult(new JsonObject { ["appBundleId"] = "com.example.app" });
            await Task.WhenAll(opening, restoring);
            Assert.Equal(TimeSpan.FromMilliseconds(1_000), budget);
        }
        finally
        {
            await original.EndAttemptAsync();
        }
    }

    [Fact]
    public async Task Starts_the_pinned_app_fresh_after_restoring_storage_into_an_open_handle()
    {
        var slot = await SlotAsync((_, _, _, _) => Task.CompletedTask);
        var original = slot.Original;
        await original.OpenAppAsync(Call());
        await original.SetStorageAsync(Snapshot, Call());
        Assert.Equal("INVALID_STATE", (await Rejection(original.ObserveAsync(Call()))).Code);
        await original.Handle.OpenApp!(
            new MobileAppOpenOptions { LaunchArguments = ["--restored"] },
            StateHarness.Of(Call())
        );
        var args = original.Fake.LastArgs("apps.open")!;
        Assert.True(args["relaunch"]!.GetValue<bool>());
        Assert.Equal(["--restored"], args["launchArgs"]!.AsArray().Select(arg => arg!.GetValue<string>()));
        await original.EndAttemptAsync();
    }

    [Fact]
    public async Task Blocks_replacements_before_the_first_mutation_and_recovers_after_a_late_restore_settles()
    {
        var started = new TaskCompletionSource();
        var finish = new TaskCompletionSource();
        var slot = await SlotAsync(
            async (_, _, _, _) =>
            {
                started.SetResult();
                await finish.Task;
            }
        );
        var original = slot.Original;
        var pending = original.SetStorageAsync(Snapshot, Call());
        await started.Task;
        try
        {
            var replaced = await Rejection(slot.Replace());
            Assert.Equal("ENGINE_FAILURE", replaced.Code);
            Assert.Contains("undrained", replaced.Message, StringComparison.Ordinal);
            var stateless = await Rejection(slot.ReplaceWithoutStorage());
            Assert.Equal("ENGINE_FAILURE", stateless.Code);
            Assert.Contains("undrained", stateless.Message, StringComparison.Ordinal);
            Assert.Equal("OPERATION_TIMEOUT", (await Rejection(original.EndAttemptAsync(10))).Code);
        }
        finally
        {
            finish.SetResult();
            await pending;
        }

        await original.OpenAsync();
        Assert.Equal(1, slot.ClearCalls);
        await slot.Replace();
        Assert.Equal(1, slot.ClearCalls);
    }

    [Fact]
    public async Task Refuses_a_replacement_without_storage_until_a_worker_clears_the_dirty_lease()
    {
        var slot = await SlotAsync((_, _, _, _) => Task.CompletedTask);
        await slot.Original.SetStorageAsync(Snapshot, Call());
        slot.FailClears = 1;
        Assert.Equal("ENGINE_FAILURE", (await Rejection(slot.Original.EndAttemptAsync())).Code);
        var refused = await Rejection(slot.ReplaceWithoutStorage());
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.False(refused.Retryable);
        await slot.Replace();
        Assert.Equal(2, slot.ClearCalls);
        await slot.ReplaceWithoutStorage();
    }

    [Fact]
    public async Task Invalidates_observed_nodes_when_a_restore_mutates_but_has_not_settled_by_its_deadline()
    {
        var finish = new TaskCompletionSource();
        var slot = await SlotAsync(
            async (_, _, context, _) =>
            {
                context.OnMutate?.Invoke();
                await finish.Task;
            }
        );
        var original = slot.Original;
        await original.OpenAppAsync(Call());
        var snapshot = await original.Handle.Observe!(null, StateHarness.Of(Call()));
        var about = Walk(snapshot.Root).First(node => node.Name == "About" && node.Ref.Id != "root");
        try
        {
            Assert.Equal("OPERATION_TIMEOUT", (await Rejection(original.SetStorageAsync(Snapshot, Call(25)))).Code);
            Assert.Equal(
                "NODE_STALE",
                (
                    await Rejection(async () =>
                        await original.Handle.Perform!(about.Ref, new LocatorAction.Tap(), StateHarness.Of(Call()))
                    )
                ).Code
            );
        }
        finally
        {
            finish.SetResult();
            await original.EndAttemptAsync();
        }
    }

    [Fact]
    public async Task Pins_receipts_directly_under_the_original_temp_root_and_preserves_write_and_read_failures()
    {
        var root = MakeTempDir("mobile-receipt-");
        var variable = OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR";
        var set = 0;
        var slot = await SlotAsync(
            (_, _, _, _) =>
            {
                Interlocked.Increment(ref set);
                return Task.CompletedTask;
            },
            environment: environment => environment[variable] = root
        );
        var original = slot.Original;
        var receiptDir = slot.ReceiptDir;
        Assert.Equal(root, Path.GetDirectoryName(receiptDir));
        original.H.Environment[variable] = Path.Combine(root, "other");
        File.WriteAllText(receiptDir, "not a directory");
        var failed = await Rejection(original.SetStorageAsync(Snapshot, Call()));
        Assert.Equal("ENGINE_FAILURE", failed.Code);
        Assert.NotNull(failed.InnerException);
        Assert.Equal(0, set);
        File.Delete(receiptDir);
        await original.SetStorageAsync(Snapshot, Call());
        var files = Directory.GetFiles(receiptDir);
        Assert.Single(files);
        foreach (var corrupt in new[] { "{", "{\"undrained\":false,\"appIds\":[123]}" })
        {
            File.WriteAllText(files[0], corrupt);
            var unreadable = await Rejection(slot.Replace());
            Assert.Equal("ENGINE_FAILURE", unreadable.Code);
            Assert.NotNull(unreadable.InnerException);
        }

        await original.EndAttemptAsync();
    }

    private static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        yield return root;
        foreach (var child in root.Children ?? [])
        {
            foreach (var inner in Walk(child))
            {
                yield return inner;
            }
        }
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
