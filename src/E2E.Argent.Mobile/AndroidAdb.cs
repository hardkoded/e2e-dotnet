// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.Argent.Mobile;

/// <summary>The adb binary of an Android lease, as <c>findAdb</c> found it (upstream's <c>Adb</c>).</summary>
/// <param name="Bin">The adb executable.</param>
/// <param name="Env">Environment the adb calls run with.</param>
internal sealed record AdbTool(string Bin, IReadOnlyDictionary<string, string?> Env);

/// <summary>An adb bound to one emulator serial (upstream's <c>Adb &amp; { readonly serial: string }</c>).</summary>
/// <param name="Tool">The adb tool.</param>
/// <param name="Serial">The emulator's serial.</param>
internal sealed record AdbBound(AdbTool Tool, string Serial);

/// <summary>
/// The adb of the machine, as upstream's <c>android.ts</c>: <c>findAdb</c>, <c>startServer</c>, <c>connect</c>, <c>disconnect</c>,
/// <c>touch</c>, <c>install</c>, and <c>reversePort</c>.
/// </summary>
internal static class AndroidAdb
{
    /// <summary>Where <paramref name="env"/> looks for adb: its PATH and the Android SDK's platform-tools.</summary>
    private static IEnumerable<string> SearchDirectories(IReadOnlyDictionary<string, string?> env)
    {
        var path = env.GetValueOrDefault("PATH") ?? "";
        foreach (var directory in path.Split(Path.PathSeparator))
        {
            if (directory.Length > 0)
            {
                yield return directory;
            }
        }

        var home = env.GetValueOrDefault("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sdkDirectories = new[]
        {
            env.GetValueOrDefault("ANDROID_SDK_ROOT"),
            env.GetValueOrDefault("ANDROID_HOME"),
            OperatingSystem.IsMacOS()
                ? Path.Combine(home, "Library", "Android", "sdk")
                : Path.Combine(home, "Android", "Sdk"),
        };
        foreach (var sdk in sdkDirectories)
        {
            if (!string.IsNullOrWhiteSpace(sdk))
            {
                yield return Path.Combine(sdk.Trim(), "platform-tools");
            }
        }
    }

    /// <summary>Finds adb in the run's PATH or the Android SDK's platform-tools; null when it is not there.</summary>
    public static Task<string?> FindAdbAsync(
        IReadOnlyDictionary<string, string?> env,
        CancellationToken cancellationToken
    ) =>
        Task.Run(
            () =>
            {
                foreach (var directory in SearchDirectories(env))
                {
                    var bin = Path.Combine(directory, "adb");
                    if (File.Exists(bin) && IsExecutable(bin))
                    {
                        return bin;
                    }
                }

                return (string?)null;
            },
            cancellationToken
        );

    /// <summary>Starts the adb server; a failure is an error (upstream's <c>adb start-server</c>).</summary>
    public static Task StartServerAsync(AdbTool tool, CancellationToken cancellationToken) =>
        RunAsync(tool, ["start-server"], cancellationToken);

    /// <summary>Connects the serial and waits for the device; a timeout is an error (upstream's <c>connect</c>).</summary>
    public static async Task ConnectAsync(AdbTool tool, string serial, CancellationToken cancellationToken)
    {
        await DisconnectAsync(tool, serial).ConfigureAwait(false);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (
                (await RunAsync(tool, ["-s", serial, "get-state"], cancellationToken).ConfigureAwait(false)).Trim()
                == "device"
            )
            {
                return;
            }

            await Task.Delay(500, cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"adb cannot reach the Android emulator at {serial}: the device never came up"
        );
    }

    /// <summary>Forgets the serial; a failure is ignored (upstream's <c>disconnect</c> catches).</summary>
    public static Task DisconnectAsync(AdbTool tool, string serial) =>
        RunAsync(tool, ["disconnect", serial], CancellationToken.None)
            .ContinueWith(static task => task.IsFaulted ? Task.CompletedTask : task, CancellationToken.None);

    /// <summary>Runs a shell command on the emulator; a failure is an error (upstream's <c>shell</c>).</summary>
    public static Task TouchAsync(AdbTool tool, string serial, CancellationToken cancellationToken) =>
        RunAsync(tool, ["-s", serial, "shell", "true"], cancellationToken);

    /// <summary>Reverse a TCP port on the emulator (upstream's <c>reverse</c>).</summary>
    public static Task ReversePortAsync(AdbTool tool, string serial, int port, CancellationToken cancellationToken) =>
        RunAsync(tool, ["-s", serial, "reverse", $"tcp:{port}", $"tcp:{port}"], cancellationToken);

    /// <summary>Runs adb with <paramref name="arguments"/> and returns what it printed.</summary>
    private static async Task<string> RunAsync(
        AdbTool tool,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var start = new ProcessStartInfo(tool.Bin)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        foreach (var (key, value) in tool.Env)
        {
            if (value is not null)
            {
                start.Environment[key] = value;
            }
        }

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException($"adb did not start: {tool.Bin}");
        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        var stderr = await process.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"adb {string.Join(' ', arguments)} failed: {(string.Concat(stdout, stderr)).Trim()}"
            );
        }

        return (stdout + stderr).Trim();
    }

    private static bool IsExecutable(string path)
    {
        try
        {
            var mode = File.GetUnixFileMode(path);
            return mode.HasFlag(UnixFileMode.UserExecute)
                || mode.HasFlag(UnixFileMode.GroupExecute)
                || mode.HasFlag(UnixFileMode.OtherExecute);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
