// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.State;
using static E2E.Mobile.Tests.StateFixtures;
using static E2E.Mobile.Tests.StateRunners;

namespace E2E.Mobile.Tests.StateIos;

/// <summary>Upstream's <c>describe('context.storage.clear()')</c> of <c>state-ios.test.ts</c>.</summary>
public sealed class ContextStorageClearTests : StateTestBase
{
    private const string GroupId = "group.com.example.shared";

    private sealed record Clearing(
        StateHarness H,
        Task Reset,
        List<string> Calls,
        Dictionary<string, string> Defaults,
        string Token,
        string Metadata,
        string Set
    );

    private async Task<Clearing> ClearOn(
        Func<string, string?> containerPath,
        IosRunnerOptions? options = null,
        MobilePlatform platform = MobilePlatform.Ios
    )
    {
        var sim = MakeSimulatorLayout("UDID-A", "APP-A", GroupId);
        var token = Path.Combine(sim.GroupDir!, "token");
        File.WriteAllText(token, "secret");
        Directory.CreateDirectory(Path.Combine(sim.GroupDir!, "Library", "Preferences"));
        File.WriteAllText(Path.Combine(sim.GroupDir!, "Library", "Preferences", $"{GroupId}.plist"), "user");
        var defaults = new Dictionary<string, string>
        {
            [$"{GroupId}.plist"] = "user",
            ["com.example.app.plist"] = "user",
        };
        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig>
            {
                ["UDID-A"] = new()
                {
                    DataDir = sim.DataDir,
                    KeychainPath = sim.KeychainPath,
                    Groups = new() { [GroupId] = sim.GroupDir! },
                    Defaults = defaults,
                },
            },
            options
        );
        var h = await Boot(platform, "Example App", deviceId: "UDID-A", runner: ios.Runner);
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
            args?["setting"]?.GetValue<string>() == "clear-app-state"
                ? new JsonObject { ["bundleId"] = "com.example.app", ["containerPath"] = containerPath(sim.DataDir) }
                : new JsonObject()
        );
        await h.OpenAppAsync(StateCall());
        var reset = h.Handle.Reset!(StateHarness.Of(StateCall()));
        return new Clearing(
            h,
            reset,
            ios.Calls,
            defaults,
            token,
            Path.Combine(sim.GroupDir!, ".com.apple.mobile_container_manager.metadata.plist"),
            Path.GetFullPath(Path.Combine(sim.SimDataRoot, "..", ".."))
        );
    }

    [Fact]
    public async Task Empties_the_apps_preferences_and_App_Groups_in_the_simulator_set_agent_device_cleared()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // The simulator paths are POSIX.
        }

        var cleared = await ClearOn(dataDir => dataDir);
        await cleared.Reset;
        Assert.False(File.Exists(cleared.Token));
        Assert.Empty(cleared.Defaults);
        Assert.True(File.Exists(cleared.Metadata));
        Assert.Contains(
            $"xcrun simctl --set {cleared.Set} get_app_container UDID-A com.example.app groups",
            cleared.Calls
        );
        Assert.All(cleared.Calls, call =>
            Assert.StartsWith($"xcrun simctl --set {cleared.Set} ", call, StringComparison.Ordinal)
        );
        var last = cleared.H.Fake.LastArgs(DeviceMethods.SettingsUpdate)!;
        Assert.Equal("all", last["permission"]!.GetValue<string>());
        Assert.Equal("reset", last["state"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("is on another host")]
    [InlineData("is not reported")]
    [InlineData("is not an app data container")]
    public async Task Runs_no_simctl_command_when_the_container(string container)
    {
        var cleared = await ClearOn(dataDir =>
            container switch
            {
                "is on another host" => "/Users/remote/Devices/UDID-A/data/Containers/Data/Application/APP-A",
                "is not reported" => null,
                _ => Path.GetDirectoryName(dataDir),
            }
        );
        await cleared.Reset;
        Assert.Empty(cleared.Calls);
        Assert.True(File.Exists(cleared.Token));
    }

    [Fact]
    public async Task Runs_no_simctl_command_on_Android()
    {
        var cleared = await ClearOn(dataDir => dataDir, platform: MobilePlatform.Android);
        await cleared.Reset;
        Assert.Empty(cleared.Calls);
    }

    [Fact]
    public async Task Cancels_while_a_simctl_command_is_still_running_and_the_next_attempt_waits_for_it()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // The simulator paths are POSIX.
        }

        var sim = MakeSimulatorLayout("UDID-A", "APP-A", GroupId);
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new ScriptedRunner
        {
            HostPlatform = "darwin",
            ExecText = async (_, _, options) =>
            {
                started.TrySetResult(options.Signal);
                await finish.Task;
                throw new OperationCanceledException(options.Signal);
            },
            ExecBuffer = (_, _, _) => Task.FromResult(new CommandBufferResult(1, [], "")),
            ExecWithStdin = (_, _, _, _) => Task.FromResult(new CommandTextResult(1, "", "")),
            BackupSqlite = (_, _) => Task.FromResult<byte[]?>(null),
        };
        var h = await Boot(MobilePlatform.Ios, "com.example.app", deviceId: "UDID-A", runner: slow);
        h.Fake.Respond(DeviceMethods.SettingsUpdate, _ => new JsonObject
        {
            ["bundleId"] = "com.example.app",
            ["containerPath"] = sim.DataDir,
        });
        using var abort = new CancellationTokenSource();
        var reset = h.Handle.Reset!(StateHarness.Of(StateCall(10_000, abort.Token)));
        var passed = await started.Task;
        await abort.CancelAsync();
        Assert.Equal("CANCELLED", (await Assert.ThrowsAnyAsync<EngineException>(() => reset)).Code);
        Assert.True(passed.IsCancellationRequested);
        await h.EndAttemptAsync();
        var next = h.OpenAsync();
        // A negative wait: the next attempt must not open yet.
        await Task.Delay(50);
        Assert.False(next.IsCompleted);
        finish.SetResult();
        await next;
        await h.EndAttemptAsync();
    }

    [Fact]
    public async Task Fails_when_an_App_Group_cannot_be_emptied_and_leaves_the_app_closed()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // The simulator paths are POSIX.
        }

        var cleared = await ClearOn(
            dataDir => dataDir,
            new IosRunnerOptions { FailPreferenceDeleteOnce = $"{GroupId}.plist" }
        );
        Assert.Equal("ENGINE_FAILURE", (await Assert.ThrowsAnyAsync<EngineException>(() => cleared.Reset)).Code);
        var last = cleared.H.Fake.LastArgs(DeviceMethods.SettingsUpdate)!;
        Assert.Equal("all", last["permission"]!.GetValue<string>());
        Assert.Equal("reset", last["state"]!.GetValue<string>());
        var observe = await Assert.ThrowsAnyAsync<EngineException>(() => cleared.H.ObserveAsync(StateCall()));
        Assert.Equal("INVALID_STATE", observe.Code);
    }
}
