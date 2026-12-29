// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.StateRunners;

namespace E2E.MobileExperimental.Tests.StateReceipt;

/// <summary>Sets the process's <c>TMPDIR</c>, so nothing else runs beside these tests. Upstream's <c>vi.stubEnv</c>.</summary>
[CollectionDefinition("ProcessEnvironment", DisableParallelization = true)]
public sealed class ProcessEnvironmentCollection;

/// <summary>Upstream's <c>describe('storage receipts')</c> of <c>state-receipt.test.ts</c>.</summary>
[Collection("ProcessEnvironment")]
public sealed class StorageReceiptsTests : StateTestBase
{
    private static readonly EngineStorageData Snapshot = new(Blob.FromBytes("session"u8.ToArray()));

    /// <summary>Upstream's mocked <c>createLocalStorageBackend</c>.</summary>
    private sealed class Backend : IStorageBackend
    {
        public required Func<EngineStorageData, StateBackendCall, Task> Set { get; init; }

        public required Func<StateBackendCall, Task<EngineStorageData>> Get { get; init; }

        public Func<StateBackendCall, Task> Clear { get; set; } = _ => Task.CompletedTask;

        public int ClearCalls;

        public Task<EngineStorageData> GetAsync(StateBackendCall call) => Get(call);

        public Task SetAsync(EngineStorageData storage, StateBackendCall call) => Set(storage, call);

        public Task ClearAsync(StateBackendCall call)
        {
            Interlocked.Increment(ref ClearCalls);
            return Clear(call);
        }
    }

    private sealed record Slot(
        Harness Original,
        EngineSessionHandle Handle,
        Backend Backend,
        MobileResource Resource,
        Func<Task> Replace,
        Func<Harness> WithoutStorage
    )
    {
        public string ReceiptDir => Resource.ReceiptDir!;
    }

    private static EngineCall Call(int timeoutMs = 5_000) => StateFixtures.StateCall(timeoutMs);

    private async Task<Slot> SlotAsync(
        Func<EngineStorageData, StateBackendCall, Task>? set = null,
        Func<StateBackendCall, Task<EngineStorageData>>? get = null,
        HarnessOptions? options = null
    )
    {
        var backend = new Backend
        {
            Set = set ?? ((_, _) => Task.CompletedTask),
            Get = get ?? (_ => Task.FromResult(Snapshot)),
        };
        var declared = options ?? new HarnessOptions { BundleId = "com.example.app" };
        Harness On(string hostPlatform) =>
            NewHarness(
                declared,
                declared.BundleId is not null,
                CreateIosRunner(
                    new Dictionary<string, FakeSimConfig>(),
                    new IosRunnerOptions { HostPlatform = hostPlatform }
                ).Runner,
                () => backend
            );

        var original = On("darwin");
        var prepared = await original.PrepareAsync();
        var resource = prepared.Resources![0];
        await original.StartAsync(resource);
        var handle = await original.OpenAsync();
        return new Slot(
            original,
            handle,
            backend,
            resource,
            () => On("darwin").StartAsync(resource),
            () => On("linux")
        );
    }

    private static async Task<EngineException> RejectsAsync(Func<Task> action, string code)
    {
        var refused = await Assert.ThrowsAsync<EngineException>(action);
        Assert.Equal(code, refused.Code);
        return refused;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(5, budget.Token);
        }
    }

    private static EngineException CleanupFailure(string message) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false);

    [Fact]
    public async Task Clears_a_failed_capture_before_a_replacement_worker_can_reuse_the_signed_in_app()
    {
        var slot = await SlotAsync(get: call =>
        {
            call.OnMutate?.Invoke();
            throw CleanupFailure("capture failed");
        });
        await RejectsAsync(() => slot.Handle.Storage!.Get!(Call()), EngineErrorCodes.EngineFailure);
        await slot.Replace();
        Assert.Equal(1, slot.Backend.ClearCalls);
    }

    [Fact]
    public async Task Revokes_a_restore_queued_behind_launch_before_worker_cleanup_and_device_reuse()
    {
        var restores = 0;
        var slot = await SlotAsync(
            (_, _) =>
            {
                restores++;
                return Task.CompletedTask;
            }
        );
        await slot.Handle.Storage!.Get!(Call());
        var launch = new Deferred<object?>();
        slot.Original.Fake.RespondAsync("openApp", () => launch.Promise);
        var opening = slot.Handle.OpenApp!(null, Call());
        await WaitForAsync(() => slot.Original.Fake.Methods().Contains("openApp"));
        var restoring = slot.Handle.Storage!.Set!(Snapshot, Call());
        var disposal = slot.Original.Worker.Dispose(Harness.Cleanup(reuse: true));
        launch.Resolve(new ForegroundAppInfo { BundleId = "com.example.app" });
        await disposal;
        await opening.ConfigureAwait(
            ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext
        );
        await RejectsAsync(() => restoring, EngineErrorCodes.InvalidState);
        Assert.Equal(0, restores);
        Assert.Equal(1, slot.Backend.ClearCalls);
        await slot.Replace();
        Assert.Equal(1, slot.Backend.ClearCalls);
    }

    [Fact]
    public async Task Deducts_time_spent_waiting_for_a_launch_from_the_restore_budget()
    {
        var clock = new FrozenDate();
        TimeSpan? budget = null;
        var slot = await SlotAsync(
            (_, call) =>
            {
                budget = call.Timeout;
                return Task.CompletedTask;
            },
            options: new HarnessOptions { BundleId = "com.example.app", Time = clock }
        );
        var launch = new Deferred<object?>();
        slot.Original.Fake.RespondAsync("openApp", () => launch.Promise);
        var opening = slot.Handle.OpenApp!(null, Call());
        await WaitForAsync(() => slot.Original.Fake.Methods().Contains("openApp"));
        clock.Freeze();
        try
        {
            var restoring = slot.Handle.Storage!.Set!(Snapshot, Call());
            clock.Advance(TimeSpan.FromSeconds(4));
            launch.Resolve(new ForegroundAppInfo { BundleId = "com.example.app" });
            await Task.WhenAll(opening, restoring);
            Assert.Equal(TimeSpan.FromMilliseconds(1_000), budget);
        }
        finally
        {
            clock.Thaw();
            await slot.Handle.Dispose!(Budget(5_000));
        }
    }

    [Fact]
    public async Task Starts_the_pinned_app_fresh_after_restoring_storage_into_an_open_handle()
    {
        var slot = await SlotAsync();
        await slot.Handle.OpenApp!(null, Call());
        await slot.Handle.Storage!.Set!(Snapshot, Call());
        await RejectsAsync(() => slot.Handle.Observe!(new ObserveOptions(), Call()), EngineErrorCodes.InvalidState);
        await slot.Handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = ["--restored"] }, Call());
        var opened = (AppOpenParams)slot.Original.Fake.LastArgs("openApp")![0]!;
        Assert.True(opened.Relaunch);
        Assert.Equal(["--restored"], opened.Arguments);
        await slot.Handle.Dispose!(Budget(5_000));
    }

    [Fact]
    public async Task Blocks_replacements_before_the_first_mutation_and_recovers_after_a_late_restore_settles()
    {
        var started = new Deferred();
        var finish = new Deferred();
        var slot = await SlotAsync(
            async (_, _) =>
            {
                started.Resolve();
                await finish.Promise;
            }
        );
        var pending = slot.Handle.Storage!.Set!(Snapshot, Call());
        try
        {
            // Bounded, and a restore that fails before it reaches the backend fails the test with its own error.
            await await Task.WhenAny(started.Promise, pending).WaitAsync(TimeSpan.FromSeconds(10));
            var replaced = await RejectsAsync(slot.Replace, EngineErrorCodes.EngineFailure);
            Assert.Contains("undrained", replaced.Message, StringComparison.Ordinal);
            var stateless = await RejectsAsync(
                () => slot.WithoutStorage().StartAsync(slot.Resource),
                EngineErrorCodes.EngineFailure
            );
            Assert.Contains("undrained", stateless.Message, StringComparison.Ordinal);
            await RejectsAsync(() => slot.Handle.Dispose!(Budget(10)), EngineErrorCodes.OperationTimeout);
            Assert.Equal(0, slot.Backend.ClearCalls);
        }
        finally
        {
            finish.Resolve();
            await pending;
        }

        await slot.Original.OpenAsync();
        Assert.Equal(1, slot.Backend.ClearCalls);
        await slot.Replace();
        Assert.Equal(1, slot.Backend.ClearCalls);
    }

    [Fact]
    public async Task Closes_the_device_within_the_cleanup_budget_when_a_restore_never_settles_and_keeps_it_from_the_next_worker()
    {
        var never = new Deferred();
        var slot = await SlotAsync((_, _) => never.Promise);
        await RejectsAsync(() => slot.Handle.Storage!.Set!(Snapshot, Call(20)), EngineErrorCodes.OperationTimeout);
        var before = slot.Original.Fake.Calls.Count;
        await RejectsAsync(() => slot.Original.Worker.Dispose(Budget(30)), EngineErrorCodes.OperationTimeout);
        Assert.Equal(["close"], slot.Original.Fake.Methods(before));
        var replaced = await RejectsAsync(slot.Replace, EngineErrorCodes.EngineFailure);
        Assert.Contains("undrained", replaced.Message, StringComparison.Ordinal);
        Assert.Equal(0, slot.Backend.ClearCalls);
    }

    [Fact]
    public async Task Drains_a_device_command_under_way_before_it_clears_every_app_the_handle_touched()
    {
        var build = Path.Combine(MakeTempDir("mobile-receipt-"), "app.app");
        File.WriteAllText(build, "");
        var slot = await SlotAsync(options: new HarnessOptions { AppPath = build });
        var events = new List<string>();
        slot.Backend.Clear = call =>
        {
            events.Add($"clear {call.AppId}");
            return Task.CompletedTask;
        };
        var opened = new Deferred<object?>();
        slot.Original.Fake.RespondAsync("openApp", async () =>
        {
            var app = await opened.Promise;
            events.Add("opened");
            return app;
        });
        foreach (var bundleId in new[] { "com.example.a", "com.example.b" })
        {
            slot.Original.Fake.Respond("installApp", new InstalledAppInfo { BundleId = bundleId, System = false });
            await slot.Original.Surface.InstallApp(build, new InstallAppOptions(), Call());
            await slot.Handle.Storage!.Set!(Snapshot, Call());
        }

        using var aborted = new CancellationTokenSource();
        var opening = slot.Original.Surface.OpenApp(
            "com.example.b",
            relaunch: false,
            StateFixtures.StateCall(5_000, aborted.Token)
        );
        await WaitForAsync(() => slot.Original.Fake.Methods().Contains("openApp"));
        await aborted.CancelAsync();
        await RejectsAsync(() => opening, EngineErrorCodes.Cancelled);
        var ending = slot.Handle.Dispose!(Budget(5_000));
        await Task.Delay(20);
        opened.Resolve(new ForegroundAppInfo { BundleId = "com.example.b" });
        await ending;
        Assert.Equal(["opened", "clear com.example.a", "clear com.example.b"], events);
    }

    [Fact]
    public async Task Refuses_a_worker_without_storage_on_a_dirty_device_and_closes_the_device_it_opened_until_one_clears_it()
    {
        var slot = await SlotAsync();
        await slot.Handle.Storage!.Set!(Snapshot, Call());
        slot.Backend.Clear = _ =>
        {
            slot.Backend.Clear = _ => Task.CompletedTask;
            throw CleanupFailure("cleanup failed");
        };
        await RejectsAsync(() => slot.Handle.Dispose!(Budget(5_000)), EngineErrorCodes.EngineFailure);
        var refused = slot.WithoutStorage();
        var failure = await RejectsAsync(() => refused.StartAsync(slot.Resource), EngineErrorCodes.EngineFailure);
        Assert.False(failure.Retryable);
        Assert.Single(refused.Fake.Of("close"));
        await slot.Replace();
        Assert.Equal(2, slot.Backend.ClearCalls);
        await slot.WithoutStorage().StartAsync(slot.Resource);
    }

    [Fact]
    public async Task Invalidates_observed_nodes_when_a_restore_mutates_but_has_not_settled_by_its_deadline()
    {
        var finish = new Deferred();
        var slot = await SlotAsync(
            async (_, call) =>
            {
                call.OnMutate?.Invoke();
                await finish.Promise;
            }
        );
        await slot.Handle.OpenApp!(null, Call());
        var about = await EngineHelpers.Observed(slot.Original, "About");
        try
        {
            await RejectsAsync(() => slot.Handle.Storage!.Set!(Snapshot, Call(25)), EngineErrorCodes.OperationTimeout);
            await RejectsAsync(
                () => slot.Handle.Perform!(about.Ref, new LocatorAction.Tap(), Call()),
                EngineErrorCodes.NodeStale
            );
        }
        finally
        {
            finish.Resolve();
            await slot.Handle.Dispose!(Budget(5_000));
        }
    }

    [Fact]
    public async Task Pins_receipts_directly_under_the_original_temp_root_and_preserves_write_and_read_failures()
    {
        var root = MakeTempDir("mobile-receipt-");
        var variable = OperatingSystem.IsWindows() ? "TEMP" : "TMPDIR";
        var before = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, root);
        try
        {
            var sets = 0;
            var slot = await SlotAsync(
                (_, _) =>
                {
                    sets++;
                    return Task.CompletedTask;
                }
            );
            var receiptDir = slot.ReceiptDir;
            Assert.Equal(Path.GetFullPath(root), Path.GetDirectoryName(receiptDir));
            Environment.SetEnvironmentVariable(variable, Path.Combine(root, "other"));
            File.WriteAllText(receiptDir, "not a directory");
            var unwritable = await RejectsAsync(
                () => slot.Handle.Storage!.Set!(Snapshot, Call()),
                EngineErrorCodes.EngineFailure
            );
            Assert.NotNull(unwritable.InnerException);
            Assert.Equal(0, sets);
            File.Delete(receiptDir);
            await slot.Handle.Storage!.Set!(Snapshot, Call());
            var file = Assert.Single(Directory.GetFiles(receiptDir));
            foreach (var corrupt in new[] { "{", "{\"undrained\":false,\"appIds\":[123]}" })
            {
                File.WriteAllText(file, corrupt);
                var unreadable = await RejectsAsync(slot.Replace, EngineErrorCodes.EngineFailure);
                Assert.NotNull(unreadable.InnerException);
            }

            await slot.Handle.Dispose!(Budget(5_000));
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, before);
        }
    }

    /// <summary>Upstream's <c>vi.useFakeTimers({ toFake: ['Date'] })</c>: the wall clock stands still while timers keep running.</summary>
    private sealed class FrozenDate : TimeProvider
    {
        private DateTimeOffset? _now;

        public override DateTimeOffset GetUtcNow() => _now ?? base.GetUtcNow();

        public void Freeze() => _now = base.GetUtcNow();

        public void Advance(TimeSpan by) => _now = _now!.Value + by;

        public void Thaw() => _now = null;
    }
}
