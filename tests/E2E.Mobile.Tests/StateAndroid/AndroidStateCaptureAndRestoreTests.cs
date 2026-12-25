// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Mobile.State;
using static E2E.Mobile.Tests.StateFixtures;
using static E2E.Mobile.Tests.StateRunners;

namespace E2E.Mobile.Tests.StateAndroid;

/// <summary>Upstream's <c>describe('Android state capture and restore')</c> of <c>state-android.test.ts</c>.</summary>
public sealed class AndroidStateCaptureAndRestoreTests : StateTestBase
{
    private static bool Contains(byte[]? bytes, string text) =>
        bytes is not null && bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;

    private static EngineStorageData Pack(string appId, params SnapshotFile[] files) =>
        StateCodec.PackMobileStateBlob(MobilePlatform.Android, appId, files);

    private static async Task<EngineException> Rejection(Task pending)
    {
        var cause = await Assert.ThrowsAnyAsync<EngineException>(() => pending);
        return cause;
    }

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
        var h = await Boot(MobilePlatform.Android, "com.example.app", runner: mock.Runner);

        await h.OpenAppAsync(StateCall());
        var state = await h.GetStorageAsync(StateCall());
        Assert.Equal("INVALID_STATE", (await Rejection(h.ObserveAsync(StateCall()))).Code);
        await h.Handle.OpenApp!(
            new MobileAppOpenOptions
            {
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?> { ["restored"] = true },
            },
            StateHarness.Of(StateCall())
        );
        Assert.True(h.Fake.LastArgs("apps.open")!["relaunch"]!.GetValue<bool>());
        // The blob is gzip: the port's EngineStorageData carries bytes, with no media type of its own.
        Assert.True(state.Data[0] == 0x1f && state.Data[1] == 0x8b);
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
        await h.SetStorageAsync(state, StateCall());
        var restoreCalls = mock.Calls.Skip(callsBeforeRestore).ToList();
        Assert.False(Contains(mock.GetRestoredTar(), "ext-link"));
        Assert.True(Contains(mock.GetRestoredTar(), "shared_prefs/auth.xml"));
        var restoreStopIdx = restoreCalls.FindIndex(c =>
            c.Contains("am force-stop --user 0 com.example.app", StringComparison.Ordinal)
        );
        var restoreClearIdx = restoreCalls.FindIndex(c => c.Contains("rm -rf", StringComparison.Ordinal));
        var restoreExtractIdx = restoreCalls.FindIndex(c =>
            c.Contains("shell -T run-as com.example.app tar -xof -", StringComparison.Ordinal)
        );
        Assert.True(restoreStopIdx >= 0);
        Assert.True(restoreClearIdx > restoreStopIdx);
        Assert.True(restoreExtractIdx > restoreClearIdx);
        Assert.DoesNotContain(mock.Calls, c => c.Contains("pm clear", StringComparison.Ordinal));

        var clearsBeforeEnd = mock.Calls.Count(c => c.Contains("rm -rf", StringComparison.Ordinal));
        await h.EndAttemptAsync();
        Assert.Equal(clearsBeforeEnd + 1, mock.Calls.Count(c => c.Contains("rm -rf", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Clears_partial_app_data_at_close_when_extraction_fails_after_the_initial_wipe()
    {
        var mock = CreateAndroidRunner();
        var appId = "com.example.app";
        var target = await Boot(
            MobilePlatform.Android,
            appId,
            runner: mock.Runner with
            {
                ExecWithStdin = (_, _, _, _) => Task.FromResult(new CommandTextResult(1, "", "extraction failed")),
            }
        );
        var data = MakeTar([TestTarEntry.File("files/token", "credentials")]);
        var state = Pack(appId, new SnapshotFile("data.tar", data));
        var failure = await Rejection(target.SetStorageAsync(state, StateCall()));
        Assert.Contains("could not restore Android app data", failure.Message, StringComparison.Ordinal);
        Assert.Single(mock.Calls, call => call.Contains("rm -rf", StringComparison.Ordinal));
        await target.EndAttemptAsync();
        Assert.Equal(2, mock.Calls.Count(call => call.Contains("rm -rf", StringComparison.Ordinal)));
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
        var appId = "com.example.app";
        var h = await Boot(MobilePlatform.Android, appId, runner: runner);
        var data = MakeTar([TestTarEntry.File("files/token", "credentials")]);
        await h.SetStorageAsync(Pack(appId, new SnapshotFile("data.tar", data)), StateCall());
        var clearsBefore = mock.Calls.Count(c => c.Contains("rm -rf", StringComparison.Ordinal));
        pmPathOverride = new CommandTextResult(exitCode, stdout, stderr);
        var ending = h.EndAttemptAsync();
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

        Assert.Equal(clearsBefore, mock.Calls.Count(c => c.Contains("rm -rf", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Supports_direct_root_and_su_0_with_cd_exit_1_guards_chown_and_restorecon()
    {
        var sampleTar = MakeTar([TestTarEntry.File("files/session.json", "{\"ok\":true}")]);
        foreach (var access in new[] { "root", "su-root" })
        {
            var mock = CreateAndroidRunner(access: access, captureStdout: sampleTar);
            var h = await Boot(MobilePlatform.Android, "com.example.release", runner: mock.Runner);

            var state = await h.GetStorageAsync(StateCall());
            await h.SetStorageAsync(state, StateCall());

            var extractCall = mock.Calls.Find(c => c.Contains("tar -xof -", StringComparison.Ordinal));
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
        var h = await Boot(MobilePlatform.Android, "com.example.app", runner: mock.Runner);
        var state = Pack("com.example.app");
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(h.GetStorageAsync(StateCall()))).Code);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(h.SetStorageAsync(state, StateCall()))).Code);
        Assert.DoesNotContain(mock.Calls, command =>
            command.Contains("run-as", StringComparison.Ordinal)
            || command.Contains("force-stop", StringComparison.Ordinal)
            || command.Contains("rm -rf", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Handles_empty_data_resolves_ANDROID_SDK_ROOT_and_distinguishes_offline_missing_unrooted_and_corrupted_tar_errors()
    {
        var fakeSdk = MakeTempDir("e2e-android-sdk-");
        var adbPath = Path.Combine(fakeSdk, "platform-tools", "adb");
        Directory.CreateDirectory(Path.GetDirectoryName(adbPath)!);
        File.WriteAllText(adbPath, "");

        var emptyMock = CreateAndroidRunner(captureStdout: []);
        var hEmpty = await Boot(
            MobilePlatform.Android,
            "com.example.app",
            runner: emptyMock.Runner,
            stateEnvironment: () => new Dictionary<string, string?> { ["ANDROID_SDK_ROOT"] = fakeSdk }
        );
        var emptyState = await hEmpty.GetStorageAsync(StateCall());
        await hEmpty.SetStorageAsync(emptyState, StateCall());
        Assert.All(emptyMock.Executables, file => Assert.Equal(adbPath, file));
        Assert.Null(emptyMock.GetRestoredTar());

        var hOffline = await Boot(
            MobilePlatform.Android,
            "com.example.app",
            runner: CreateAndroidRunner(offline: true).Runner
        );
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hOffline.GetStorageAsync(StateCall()))).Code);

        var hMissing = await Boot(
            MobilePlatform.Android,
            "com.example.missing",
            runner: CreateAndroidRunner(installed: false).Runner
        );
        Assert.Equal("INVALID_STATE", (await Rejection(hMissing.GetStorageAsync(StateCall()))).Code);

        var hNoAccess = await Boot(
            MobilePlatform.Android,
            "com.example.release",
            runner: CreateAndroidRunner(access: "none").Runner
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(hNoAccess.GetStorageAsync(StateCall()))).Code);

        var secret = "SUPER_SECRET_SESSION_TOKEN_999";
        var corrupt = CreateAndroidRunner(captureStdout: Encoding.UTF8.GetBytes($"not-a-tar {secret}"));
        var hCorrupt = await Boot(MobilePlatform.Android, "com.example.app", runner: corrupt.Runner);
        var corrupted = await Rejection(hCorrupt.GetStorageAsync(StateCall()));
        Assert.Equal("ENGINE_FAILURE", corrupted.Code);
        Assert.DoesNotContain(secret, corrupted.Message, StringComparison.Ordinal);

        var badRestore = Pack("com.example.app", new SnapshotFile("data.tar", Encoding.UTF8.GetBytes(secret)));
        var refused = await Rejection(hCorrupt.SetStorageAsync(badRestore, StateCall()));
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Equal("session state archive is invalid", refused.Message);
        await hCorrupt.EndAttemptAsync();
        Assert.Single(corrupt.Calls, call => call.Contains("rm -rf", StringComparison.Ordinal));
    }
}
