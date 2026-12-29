// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.StateFixtures;
using static E2E.MobileExperimental.Tests.StateRunners;

namespace E2E.MobileExperimental.Tests.StateAndroid;

/// <summary>Upstream's <c>describe('Android state capture and restore')</c> of <c>state-android.test.ts</c>.</summary>
[Collection("ProcessEnvironment")]
public sealed class AndroidStateCaptureAndRestoreTests : StateTestBase
{
    private const string Serial = "emulator-5554";

    private static bool Contains(byte[]? bytes, string text) =>
        bytes is not null && bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    private static EngineStorageData Pack(string appId, params SnapshotFile[] files) =>
        StateCodec.PackMobileStateBlob(Platform.Android, appId, files);

    private static Task<EngineException> Rejection(Task pending) =>
        Assert.ThrowsAnyAsync<EngineException>(() => pending);

    private static Task SetAsync(Harness h, EngineStorageData state) => h.Handle.Storage!.Set!(state, StateCall());

    private static async Task Rejects(Task pending, string code) => Assert.Equal(code, (await Rejection(pending)).Code);

    private static bool Clears(string call) => call.Contains("rm -rf", StringComparison.Ordinal);

    private Task<Harness> Boot(string appId, IStateCommandRunner runner) =>
        BootStateHarnessAsync(runner, Platform.Android, appId);

    [Fact]
    public async Task Captures_via_adb_shell_T_with_safe_prefixes_drops_external_symlinks_and_restores_via_run_as_without_pm_clear()
    {
        var sampleTar = MakeTar([
            new TestTarEntry("./shared_prefs", "directory", 0x1ed),
            new TestTarEntry(
                "./shared_prefs/auth.xml",
                "file",
                Convert.ToInt32("4644", 8),
                Encoding.UTF8.GetBytes("<map><string name=\"token\">abc</string></map>")
            ),
            new TestTarEntry("./files/ext-link", "symlink", null, null, "/system/etc/hosts"),
        ]);
        var mock = CreateAndroidRunner(captureStdout: sampleTar);
        var h = await Boot("com.example.app", mock.Runner);

        await h.Handle.OpenApp!(null, StateCall());
        var state = await h.Handle.Storage!.Get!(StateCall());
        await Rejects(h.Handle.Observe!(new ObserveOptions(), StateCall()), EngineErrorCodes.InvalidState);
        await h.Handle.OpenApp!(
            new MobileAppOpenOptions
            {
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>(StringComparer.Ordinal)
                {
                    ["restored"] = true,
                },
            },
            StateCall()
        );
        Assert.True(((AppOpenParams)h.Fake.LastArgs("openApp")![0]!).Relaunch);
        Assert.Equal("application/gzip", state.Data.Type);
        var stopIdx = mock.Calls.FindIndex(c =>
            c.Contains("am force-stop --user 0 com.example.app", StringComparison.Ordinal)
        );
        var captureIdx = mock.Calls.FindIndex(c => c.Contains("tar -cf -", StringComparison.Ordinal));
        Assert.True(stopIdx >= 0);
        Assert.True(captureIdx > stopIdx);
        var captureCall = mock.Calls[captureIdx];
        Assert.Contains("shell -T", captureCall, StringComparison.Ordinal);
        Assert.Contains("./$e", captureCall, StringComparison.Ordinal);
        Assert.Contains("--exclude=\"*-shm\"", captureCall, StringComparison.Ordinal);

        var callsBeforeRestore = mock.Calls.Count;
        await SetAsync(h, state);
        var restoreCalls = mock.Calls.Skip(callsBeforeRestore).ToList();
        Assert.False(Contains(mock.GetRestoredTar(), "ext-link"));
        Assert.True(Contains(mock.GetRestoredTar(), "shared_prefs/auth.xml"));
        var restoreStopIdx = restoreCalls.FindIndex(c =>
            c.Contains("am force-stop --user 0 com.example.app", StringComparison.Ordinal)
        );
        var restoreClearIdx = restoreCalls.FindIndex(Clears);
        var restoreExtractIdx = restoreCalls.FindIndex(c =>
            c.Contains("shell -T run-as com.example.app tar -xof -", StringComparison.Ordinal)
        );
        Assert.True(restoreStopIdx >= 0);
        Assert.True(restoreClearIdx > restoreStopIdx);
        Assert.True(restoreExtractIdx > restoreClearIdx);
        Assert.DoesNotContain(mock.Calls, c => c.Contains("pm clear", StringComparison.Ordinal));

        var clearsBeforeEnd = mock.Calls.Count(Clears);
        await EndAttemptAsync(h);
        Assert.Equal(clearsBeforeEnd + 1, mock.Calls.Count(Clears));
    }

    [Fact]
    public async Task Clears_partial_app_data_at_close_when_extraction_fails_after_the_initial_wipe()
    {
        var mock = CreateAndroidRunner();
        const string AppId = "com.example.app";
        var target = await Boot(
            AppId,
            mock.Runner with
            {
                ExecWithStdin = (_, _, _, _) => Task.FromResult(new CommandTextResult(1, "", "extraction failed")),
            }
        );
        var data = MakeTar([TestTarEntry.File("files/token", "credentials")]);
        var state = Pack(AppId, new SnapshotFile("data.tar", data));
        var failure = await Rejection(SetAsync(target, state));
        Assert.Contains("could not restore Android app data", failure.Message, StringComparison.Ordinal);
        Assert.Single(mock.Calls, Clears);
        await EndAttemptAsync(target);
        Assert.Equal(2, mock.Calls.Count(Clears));
    }

    [Theory]
    [InlineData("a Package Manager error on stdout", 1, "Error: Could not access the Package Manager\n", "", false)]
    [InlineData("unexpected stdout with exit 0", 0, "unexpected\n", "", false)]
    [InlineData("a confirmed absent package", 1, "", "", true)]
    public async Task Cleanup_after_restore_with_pm_path_reporting(
        string output,
        int exitCode,
        string stdout,
        string stderr,
        bool cleared
    )
    {
        Assert.NotEmpty(output);
        var mock = CreateAndroidRunner();
        CommandTextResult? pmPathOverride = null;
        var runner = mock.Runner with
        {
            ExecText = (file, args, options) =>
                pmPathOverride is not null && args.Contains("pm") && args.Contains("path")
                    ? Task.FromResult(pmPathOverride)
                    : mock.Runner.ExecText(file, args, options),
        };
        const string AppId = "com.example.app";
        var h = await Boot(AppId, runner);
        var data = MakeTar([TestTarEntry.File("files/token", "credentials")]);
        await SetAsync(h, Pack(AppId, new SnapshotFile("data.tar", data)));
        var clearsBefore = mock.Calls.Count(Clears);
        pmPathOverride = new CommandTextResult(exitCode, stdout, stderr);
        var ending = EndAttemptAsync(h);
        if (cleared)
        {
            await ending;
        }
        else
        {
            var unconfirmed = await Rejection(ending);
            Assert.Equal("ENGINE_FAILURE", unconfirmed.Code);
            Assert.Contains("could not confirm", unconfirmed.Message, StringComparison.Ordinal);
        }

        Assert.Equal(clearsBefore, mock.Calls.Count(Clears));
    }

    [Fact]
    public async Task Supports_direct_root_and_su_0_with_cd_exit_1_guards_chown_and_restorecon()
    {
        var sampleTar = MakeTar([TestTarEntry.File("files/session.json", "{\"ok\":true}")]);
        foreach (var access in new[] { "root", "su-root" })
        {
            var mock = CreateAndroidRunner(access: access, captureStdout: sampleTar);
            var h = await Boot("com.example.release", mock.Runner);

            var state = await h.Handle.Storage!.Get!(StateCall());
            await SetAsync(h, state);

            var extractCall = mock.Calls.Find(c => c.Contains("tar -xof -", StringComparison.Ordinal));
            Assert.NotNull(extractCall);
            Assert.Contains(access == "root" ? "sh -c '" : "su 0 sh -c '", extractCall, StringComparison.Ordinal);
            Assert.Contains("cd \"$DIR\" || exit 1;", extractCall, StringComparison.Ordinal);
            Assert.Contains(mock.Calls, c =>
                c.Contains("chown -hR 10214:10214 -- \"./$e\" || exit $?", StringComparison.Ordinal)
                && c.Contains("restorecon -RD .", StringComparison.Ordinal)
            );
        }
    }

    [Theory]
    [InlineData("10")]
    [InlineData("")]
    public async Task Refuses_to_access_user_0_when_the_active_Android_user_is(string currentUser)
    {
        var mock = CreateAndroidRunner(currentUser: currentUser);
        const string AppId = "com.example.app";
        var h = await Boot(AppId, mock.Runner);
        var state = Pack(AppId);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(h.Handle.Storage!.Get!(StateCall()))).Code);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(SetAsync(h, state))).Code);
        Assert.DoesNotContain(mock.Calls, command =>
            command.Contains("run-as", StringComparison.Ordinal)
            || command.Contains("force-stop", StringComparison.Ordinal)
            || Clears(command)
        );
    }

    [Fact]
    public async Task Offers_no_state_for_an_apksim_instance_whose_id_is_no_adb_serial()
    {
        var mock = CreateAndroidRunner();
        var h = await BootStateHarnessAsync(
            mock.Runner,
            Platform.Android,
            deviceId: "apksim:demo",
            deviceKind: DeviceKind.Simulator
        );
        Assert.Null(h.Handle.Storage);
        Assert.Empty(mock.Calls);
    }

    [Fact]
    public async Task Handles_empty_data_resolves_ANDROID_SDK_ROOT_and_distinguishes_offline_missing_unrooted_and_corrupted_tar_errors()
    {
        var fakeSdk = MakeTempDir("e2e-android-sdk-");
        var adbPath = Path.Combine(fakeSdk, "platform-tools", "adb");
        Directory.CreateDirectory(Path.GetDirectoryName(adbPath)!);
        File.WriteAllText(adbPath, "");

        var emptyMock = CreateAndroidRunner(captureStdout: []);
        var before = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
        Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", fakeSdk);
        try
        {
            var hEmpty = await Boot("com.example.app", emptyMock.Runner);
            var emptyState = await hEmpty.Handle.Storage!.Get!(StateCall());
            await SetAsync(hEmpty, emptyState);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANDROID_SDK_ROOT", before);
        }

        Assert.All(emptyMock.Executables, file => Assert.Equal(adbPath, file));
        Assert.Null(emptyMock.GetRestoredTar());

        var hOffline = await Boot("com.example.app", CreateAndroidRunner(offline: true).Runner);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hOffline.Handle.Storage!.Get!(StateCall()))).Code);

        var hMissing = await Boot("com.example.missing", CreateAndroidRunner(installed: false).Runner);
        Assert.Equal("INVALID_STATE", (await Rejection(hMissing.Handle.Storage!.Get!(StateCall()))).Code);

        var hNoAccess = await Boot("com.example.release", CreateAndroidRunner(access: "none").Runner);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(hNoAccess.Handle.Storage!.Get!(StateCall()))).Code);

        const string Secret = "SUPER_SECRET_SESSION_TOKEN_999";
        var corrupt = CreateAndroidRunner(captureStdout: Encoding.UTF8.GetBytes($"not-a-tar {Secret}"));
        var hCorrupt = await Boot("com.example.app", corrupt.Runner);
        var captured = await Rejection(hCorrupt.Handle.Storage!.Get!(StateCall()));
        Assert.Equal("ENGINE_FAILURE", captured.Code);
        Assert.DoesNotContain(Secret, captured.Message, StringComparison.Ordinal);

        var badRestore = Pack("com.example.app", new SnapshotFile("data.tar", Encoding.UTF8.GetBytes(Secret)));
        var restored = await Rejection(SetAsync(hCorrupt, badRestore));
        Assert.Equal("INVALID_STATE", restored.Code);
        Assert.Equal("session state archive is invalid", restored.Message);
        await EndAttemptAsync(hCorrupt);
        Assert.Single(corrupt.Calls, Clears);
    }
}
