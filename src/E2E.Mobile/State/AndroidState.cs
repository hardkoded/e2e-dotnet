// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>An Android app's data as a saved session holds it. Upstream's <c>AndroidAppStateData</c>.</summary>
internal sealed record AndroidAppStateData(string AppId, byte[] DataTar);

/// <summary>Saves, restores, and clears an Android app's data over <c>adb</c>. Upstream's <c>state/android.ts</c>.</summary>
internal static partial class AndroidState
{
    private enum AccessMode
    {
        RunAs,
        Root,
        SuRoot,
    }

    private const string AndroidCaptureBody =
        "set --; for e in * .[!.]* ..?*; do [ -e \"$e\" ] || [ -L \"$e\" ] || continue; case \"$e\" in cache|code_cache|lib) continue;; esac; set -- \"$@\" \"./$e\"; done; if [ $# -gt 0 ]; then tar -cf - --exclude=\"*-shm\" -- \"$@\"; fi";

    private const string AndroidClearBody =
        "for e in * .[!.]* ..?*; do [ -e \"$e\" ] || [ -L \"$e\" ] || continue; case \"$e\" in lib) continue;; esac; [ -L \"./$e\" ] || find \"./$e\" -type d -exec chmod u+rwx {} \\; 2>/dev/null || true; rm -rf -- \"./$e\" || exit $?; done";

    [GeneratedRegex(
        @"device.*not found|device offline|unauthorized|no devices|protocol fault|closed|cannot connect|more than one",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AdbTransportFailure();

    [GeneratedRegex(
        @"^package:\S+",
        RegexOptions.Multiline | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PackagePath();

    [GeneratedRegex(
        @"unknown package|not found",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex UnknownPackage();

    [GeneratedRegex(
        @"not debuggable|is unknown|permission denied",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex RunAsRefused();

    [GeneratedRegex(@"^\d+:\d+\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Owner();

    private static string ResolveAdbBinary(IReadOnlyDictionary<string, string?> env, string hostPlatform)
    {
        var name = hostPlatform == "win32" ? "adb.exe" : "adb";
        var candidates = new List<string>();
        foreach (var key in new[] { "ANDROID_SDK_ROOT", "ANDROID_HOME" })
        {
            if (env.GetValueOrDefault(key) is { } sdk && sdk.Trim().Length > 0)
            {
                candidates.Add(Path.Combine(sdk, "platform-tools", name));
            }
        }

        var home =
            env.GetValueOrDefault("HOME") is { } set && set.Trim().Length > 0
                ? set
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (hostPlatform == "darwin")
        {
            candidates.Add(Path.Combine(home, "Library", "Android", "sdk", "platform-tools", name));
        }
        else if (hostPlatform == "win32")
        {
            if (env.GetValueOrDefault("LOCALAPPDATA") is { } local && local.Trim().Length > 0)
            {
                candidates.Add(Path.Combine(local, "Android", "Sdk", "platform-tools", name));
            }
        }
        else
        {
            candidates.Add(Path.Combine(home, "Android", "Sdk", "platform-tools", name));
        }

        return candidates.FirstOrDefault(File.Exists) ?? name;
    }

    private static async Task AssertAndroidInstalledAsync(
        string adb,
        string serial,
        string appId,
        IStateCommandRunner runner,
        CommandExecOptions options,
        bool? hasAppPath
    )
    {
        var result = await runner
            .ExecTextAsync(adb, ["-s", serial, "shell", "pm", "path", appId], options)
            .ConfigureAwait(false);
        if (result.ExitCode == 0 && PackagePath().IsMatch(result.Stdout))
        {
            return;
        }

        var detail = result.Stderr.Trim();
        var confirmedAbsent =
            result.ExitCode != 0
            && result.Stdout.Trim().Length == 0
            && (detail.Length == 0 || UnknownPackage().IsMatch(detail))
            && !AdbTransportFailure().IsMatch(detail);
        if (confirmedAbsent)
        {
            throw DeviceSupport.InvalidState(
                $"app \"{appId}\" is not installed on Android device {serial}{StateRunner.InstallBeforeRestoreHint(hasAppPath)}"
            );
        }

        var output = detail.Length == 0 ? result.Stdout.Trim() : detail;
        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"could not confirm whether \"{appId}\" is installed on Android device {serial} (pm path exited {result.ExitCode}){(output.Length == 0 ? "" : ": " + output)}",
            retryable: false
        );
    }

    private static async Task<AccessMode> ProbeAndroidAccessAsync(
        string adb,
        string serial,
        string appId,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var user = await runner
            .ExecTextAsync(adb, ["-s", serial, "shell", "am", "get-current-user"], options)
            .ConfigureAwait(false);
        if (user.ExitCode != 0 || user.Stdout.Trim() != "0")
        {
            throw DeviceSupport.Unsupported("Android session storage requires user 0 to be active");
        }

        var runAs = await runner
            .ExecTextAsync(adb, ["-s", serial, "shell", "run-as", appId, "pwd"], options)
            .ConfigureAwait(false);
        if (runAs.ExitCode == 0 && !RunAsRefused().IsMatch($"{runAs.Stdout}\n{runAs.Stderr}"))
        {
            return AccessMode.RunAs;
        }

        var directRoot = await runner
            .ExecTextAsync(adb, ["-s", serial, "shell", "id", "-u"], options)
            .ConfigureAwait(false);
        if (directRoot.ExitCode == 0 && directRoot.Stdout.Trim() == "0")
        {
            return AccessMode.Root;
        }

        var suRoot = await runner
            .ExecTextAsync(adb, ["-s", serial, "shell", "su", "0", "id", "-u"], options)
            .ConfigureAwait(false);
        if (suRoot.ExitCode == 0 && suRoot.Stdout.Trim() == "0")
        {
            return AccessMode.SuRoot;
        }

        throw DeviceSupport.Unsupported(
            $"cannot access app data for \"{appId}\" on Android device {serial}: the app is not debuggable and the device does not grant root shell access; use a debuggable build or a rooted/Google APIs emulator"
        );
    }

    private static string AndroidRootDirPrefix(string appId) =>
        $"DIR=/data/user/0/{appId}; [ -d \"$DIR\" ] || DIR=/data/data/{appId}; cd \"$DIR\"";

    private static string WrapAndroidCommand(AccessMode mode, string appId, string body)
    {
        if (mode == AccessMode.RunAs)
        {
            return $"run-as {appId} sh -c '{body}'";
        }

        var full = $"{AndroidRootDirPrefix(appId)} || exit 1; {body}";
        return mode == AccessMode.Root ? $"sh -c '{full}'" : $"su 0 sh -c '{full}'";
    }

    private static EngineException StateFailure(MobileStateContext context, string action, string stderr)
    {
        var detail = stderr.Trim();
        return new EngineException(
            EngineErrorCodes.EngineFailure,
            $"could not {action} for \"{context.AppId}\" on device {context.DeviceId}{(detail.Length == 0 ? "" : ": " + detail)}",
            retryable: false
        );
    }

    /// <summary>Reads the app's data directory as a saved session. Upstream's <c>captureAndroidState</c>.</summary>
    public static async Task<EngineStorageData> CaptureAndroidStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    )
    {
        var adb = ResolveAdbBinary(context.Env, runner.HostPlatform);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        await AssertAndroidInstalledAsync(adb, context.DeviceId, context.AppId, runner, execOpts, false)
            .ConfigureAwait(false);
        var mode = await ProbeAndroidAccessAsync(adb, context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);
        context.OnMutate?.Invoke();
        await ForceStopAndroidAppAsync(adb, context.DeviceId, context.AppId, "before session capture", runner, execOpts)
            .ConfigureAwait(false);
        context.OnAppStopped?.Invoke(context.AppId);

        var cmd = WrapAndroidCommand(mode, context.AppId, AndroidCaptureBody);
        var result = await runner
            .ExecBufferAsync(
                adb,
                ["-s", context.DeviceId, "shell", "-T", cmd],
                execOpts with
                {
                    MaxBytes = StateCodec.MaxStateUncompressedBytes,
                }
            )
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw StateFailure(context, "capture Android app data", result.Stderr);
        }

        byte[] canonicalTar = [];
        if (result.Stdout.Length > 0)
        {
            try
            {
                canonicalTar = await StateArchive.CanonicalizeAndroidTar(result.Stdout);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                var reason = cause is EngineException or InvalidDataException or EndOfStreamException
                    ? $": {cause.Message}"
                    : "";
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"captured Android app data for \"{context.AppId}\" on device {context.DeviceId} was not a valid tar archive{reason}",
                    retryable: false
                );
            }
        }

        IReadOnlyList<SnapshotFile> files =
            canonicalTar.Length == 0 ? [] : [new SnapshotFile("data.tar", canonicalTar)];
        return StateCodec.PackMobileStateBlob(MobilePlatform.Android, context.AppId, files);
    }

    /// <summary>Replaces the app's data directory with a saved session's. Upstream's <c>restoreAndroidState</c>.</summary>
    public static async Task RestoreAndroidStateAsync(
        AndroidAppStateData data,
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    )
    {
        var tarBuffer = await StateArchive.ValidateAndroidTar(data.DataTar);
        var adb = ResolveAdbBinary(context.Env, runner.HostPlatform);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        await AssertAndroidInstalledAsync(adb, context.DeviceId, context.AppId, runner, execOpts, context.HasAppPath)
            .ConfigureAwait(false);
        var mode = await ProbeAndroidAccessAsync(adb, context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);

        await ForceStopAndroidAppAsync(adb, context.DeviceId, context.AppId, "before session restore", runner, execOpts)
            .ConfigureAwait(false);
        context.OnAppStopped?.Invoke(context.AppId);

        string? owner = null;
        if (mode != AccessMode.RunAs)
        {
            var statCmd = WrapAndroidCommand(mode, context.AppId, "stat -c \"%u:%g\" .");
            var statResult = await runner
                .ExecTextAsync(adb, ["-s", context.DeviceId, "shell", statCmd], execOpts)
                .ConfigureAwait(false);
            var parsedOwner = statResult.Stdout.Trim();
            if (statResult.ExitCode != 0 || !Owner().IsMatch(parsedOwner))
            {
                throw StateFailure(context, "determine app data owner", statResult.Stderr);
            }

            owner = parsedOwner;
        }

        context.OnMutate?.Invoke();

        var clearCmd = WrapAndroidCommand(mode, context.AppId, AndroidClearBody);
        var cleared = await runner
            .ExecTextAsync(adb, ["-s", context.DeviceId, "shell", clearCmd], execOpts)
            .ConfigureAwait(false);
        if (cleared.ExitCode != 0)
        {
            throw StateFailure(context, "clear existing Android app data", cleared.Stderr);
        }

        if (tarBuffer.Length == 0)
        {
            return;
        }

        var extractCmd =
            mode == AccessMode.RunAs
                ? $"run-as {context.AppId} tar -xof -"
                : WrapAndroidCommand(mode, context.AppId, "tar -xof -");
        var extracted = await runner
            .ExecWithStdinAsync(adb, ["-s", context.DeviceId, "shell", "-T", extractCmd], tarBuffer, execOpts)
            .ConfigureAwait(false);
        if (extracted.ExitCode != 0)
        {
            throw StateFailure(context, "restore Android app data", extracted.Stderr);
        }

        if (owner is not null)
        {
            var fixPermsCmd = WrapAndroidCommand(
                mode,
                context.AppId,
                $"for e in * .[!.]* ..?*; do [ -e \"$e\" ] || [ -L \"$e\" ] || continue; case \"$e\" in lib) continue;; esac; chown -hR {owner} -- \"./$e\" || exit $?; done; restorecon -RD ."
            );
            var fixedOwner = await runner
                .ExecTextAsync(adb, ["-s", context.DeviceId, "shell", fixPermsCmd], execOpts)
                .ConfigureAwait(false);
            if (fixedOwner.ExitCode != 0)
            {
                throw StateFailure(context, "restore file ownership", fixedOwner.Stderr);
            }
        }
    }

    /// <summary>Wipes the app's data directory so the next handle starts clean. Upstream's <c>clearAndroidState</c>.</summary>
    public static async Task ClearAndroidStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    )
    {
        var adb = ResolveAdbBinary(context.Env, runner.HostPlatform);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        try
        {
            await AssertAndroidInstalledAsync(adb, context.DeviceId, context.AppId, runner, execOpts, false)
                .ConfigureAwait(false);
        }
        catch (EngineException cause) when (cause.Code == EngineErrorCodes.InvalidState)
        {
            return;
        }

        var mode = await ProbeAndroidAccessAsync(adb, context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);
        await ForceStopAndroidAppAsync(adb, context.DeviceId, context.AppId, "during session cleanup", runner, execOpts)
            .ConfigureAwait(false);
        var clearCmd = WrapAndroidCommand(mode, context.AppId, AndroidClearBody);
        var cleared = await runner
            .ExecTextAsync(adb, ["-s", context.DeviceId, "shell", clearCmd], execOpts)
            .ConfigureAwait(false);
        if (cleared.ExitCode != 0)
        {
            throw StateFailure(context, "clear restored Android app data", cleared.Stderr);
        }
    }

    private static async Task ForceStopAndroidAppAsync(
        string adb,
        string deviceId,
        string appId,
        string phase,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var stop = await runner
            .ExecTextAsync(adb, ["-s", deviceId, "shell", "am", "force-stop", "--user", "0", appId], options)
            .ConfigureAwait(false);
        if (stop.ExitCode != 0)
        {
            var detail = stop.Stderr.Trim();
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not stop Android app \"{appId}\" on device {deviceId} {phase}{(detail.Length == 0 ? "" : ": " + detail)}",
                retryable: false
            );
        }
    }
}
