// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.State;

internal sealed record CommandTextResult(int ExitCode, string Stdout, string Stderr);

internal sealed record CommandBufferResult(int ExitCode, byte[] Stdout, string Stderr);

/// <summary>What one command of the state code runs under. Upstream's <c>CommandExecOptions</c>; <see cref="Signal"/> is its <c>signal</c>.</summary>
internal sealed record CommandExecOptions
{
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    public CancellationToken Signal { get; init; }

    public string? Cwd { get; init; }

    public long? MaxBytes { get; init; }
}

/// <summary>Runs the host commands a local session save needs (<c>adb</c>, <c>xcrun</c>, <c>plutil</c>, <c>sqlite3</c>). Upstream's <c>StateCommandRunner</c>; a test replaces it.</summary>
internal interface IStateCommandRunner
{
    /// <summary>The host's platform as Node names it: <c>darwin</c>, <c>linux</c>, or <c>win32</c>.</summary>
    string HostPlatform { get; }

    Task<CommandTextResult> ExecTextAsync(string file, IReadOnlyList<string> args, CommandExecOptions options);

    Task<CommandBufferResult> ExecBufferAsync(string file, IReadOnlyList<string> args, CommandExecOptions options);

    Task<CommandTextResult> ExecWithStdinAsync(
        string file,
        IReadOnlyList<string> args,
        byte[] stdin,
        CommandExecOptions options
    );

    Task<byte[]?> BackupSqliteAsync(string dbPath, CommandExecOptions options);
}

/// <summary>What a state operation runs against. Upstream's <c>MobileStateContext</c>.</summary>
internal sealed record MobileStateContext
{
    public required Platform Platform { get; init; }

    public required string DeviceId { get; init; }

    public string? DeviceKind { get; init; }

    public required string AppId { get; init; }

    public bool? HasAppPath { get; init; }

    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    public IStateCommandRunner? Runner { get; init; }

    public Action<string>? OnAppStopped { get; init; }

    public Action? OnMutate { get; init; }
}

/// <summary>The real host commands. Upstream's <c>defaultStateCommandRunner</c>.</summary>
internal sealed class DefaultStateCommandRunner : IStateCommandRunner
{
    public static readonly DefaultStateCommandRunner Instance = new();

    private const int MaxStderrBytes = 64 * 1024;

    public string HostPlatform { get; } =
        OperatingSystem.IsMacOS() ? "darwin"
        : OperatingSystem.IsWindows() ? "win32"
        : "linux";

    public async Task<CommandTextResult> ExecTextAsync(
        string file,
        IReadOnlyList<string> args,
        CommandExecOptions options
    )
    {
        var result = await SpawnCollectAsync(file, args, null, options).ConfigureAwait(false);
        return new CommandTextResult(result.ExitCode, Encoding.UTF8.GetString(result.Stdout), result.Stderr);
    }

    public Task<CommandBufferResult> ExecBufferAsync(
        string file,
        IReadOnlyList<string> args,
        CommandExecOptions options
    ) => SpawnCollectAsync(file, args, null, options);

    public async Task<CommandTextResult> ExecWithStdinAsync(
        string file,
        IReadOnlyList<string> args,
        byte[] stdin,
        CommandExecOptions options
    )
    {
        var result = await SpawnCollectAsync(file, args, stdin, options).ConfigureAwait(false);
        return new CommandTextResult(result.ExitCode, Encoding.UTF8.GetString(result.Stdout), result.Stderr);
    }

    public async Task<byte[]?> BackupSqliteAsync(string dbPath, CommandExecOptions options)
    {
        if (!File.Exists(dbPath))
        {
            return null;
        }

        var devNull = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        var stagingDir = Directory.CreateTempSubdirectory("e2e-sqlite-").FullName;
        var backupPath = Path.Combine(stagingDir, "backup.db");
        try
        {
            using (new FileStream(backupPath, FileMode.CreateNew, FileAccess.Write)) { }

            var result = await SpawnCollectAsync(
                    "sqlite3",
                    ["-init", devNull, "-cmd", ".timeout 5000", Path.GetFullPath(dbPath), ".backup backup.db"],
                    null,
                    options with
                    {
                        Cwd = stagingDir,
                    }
                )
                .ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                if (!File.Exists(dbPath))
                {
                    return null;
                }

                throw StateRunner.CommandFailure(
                    $"sqlite3 backup failed for \"{Path.GetFileName(dbPath)}\"",
                    result.Stderr
                );
            }

            if (!File.Exists(backupPath))
            {
                throw Failure($"sqlite3 backup produced no output for \"{Path.GetFileName(dbPath)}\"");
            }

            var maxBytes = options.MaxBytes ?? StateCodec.MaxStateUncompressedBytes;
            if (new FileInfo(backupPath).Length > maxBytes)
            {
                throw Failure($"SQLite database \"{Path.GetFileName(dbPath)}\" exceeds the session state size limit");
            }

            var data = await File.ReadAllBytesAsync(backupPath, options.Signal).ConfigureAwait(false);
            if (!StateCodec.IsValidSqliteDatabase(data))
            {
                throw Failure($"sqlite3 backup for \"{Path.GetFileName(dbPath)}\" was not a valid SQLite database");
            }

            if (data.Length >= 20 && (data[18] == 2 || data[19] == 2))
            {
                var mode = await SpawnCollectAsync(
                        "sqlite3",
                        ["-init", devNull, backupPath, "PRAGMA journal_mode=DELETE;"],
                        null,
                        options with
                        {
                            Cwd = stagingDir,
                        }
                    )
                    .ConfigureAwait(false);
                if (
                    mode.ExitCode != 0
                    || !string.Equals(
                        Encoding.UTF8.GetString(mode.Stdout).Trim(),
                        "delete",
                        StringComparison.OrdinalIgnoreCase
                    )
                    || new FileInfo(backupPath).Length > maxBytes
                )
                {
                    throw Failure(
                        $"could not switch SQLite backup for \"{Path.GetFileName(dbPath)}\" to DELETE journal mode"
                    );
                }

                data = await File.ReadAllBytesAsync(backupPath, options.Signal).ConfigureAwait(false);
                if (!StateCodec.IsValidSqliteDatabase(data) || data[18] != 1 || data[19] != 1)
                {
                    throw Failure($"invalid rollback journal backup for \"{Path.GetFileName(dbPath)}\"");
                }
            }

            return data;
        }
        finally
        {
            Directory.Delete(stagingDir, recursive: true);
        }
    }

    private static EngineException Failure(string message) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false);

    private static string ResolveExecutable(string file, IReadOnlyDictionary<string, string?> env)
    {
        if (
            file.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || file.Contains('/', StringComparison.Ordinal)
        )
        {
            return file;
        }

        var path = env.TryGetValue("PATH", out var value) ? value : null;
        if (string.IsNullOrEmpty(path))
        {
            return file;
        }

        var names = OperatingSystem.IsWindows() ? new[] { file, file + ".exe", file + ".cmd" } : new[] { file };
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return file;
    }

    [SlopwatchSuppress("SW003", "The command stopped reading, so its exit code says why it failed")]
    private static async Task<CommandBufferResult> SpawnCollectAsync(
        string file,
        IReadOnlyList<string> args,
        byte[]? stdin,
        CommandExecOptions options
    )
    {
        options.Signal.ThrowIfCancellationRequested();
        var maxBytes = options.MaxBytes ?? StateCodec.MaxStateUncompressedBytes;
        var info = new ProcessStartInfo(ResolveExecutable(file, options.Env))
        {
            WorkingDirectory = options.Cwd ?? "",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdin is not null,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        info.Environment.Clear();
        foreach (var (key, value) in options.Env)
        {
            if (value is not null)
            {
                info.Environment[key] = value;
            }
        }

        using var process = new Process { StartInfo = info };
        try
        {
            process.Start();
        }
        catch (Exception cause) when (cause is Win32Exception or InvalidOperationException or IOException)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"failed to launch \"{file}\": {cause.Message}",
                retryable: false,
                cause
            );
        }

        using var overflow = CancellationTokenSource.CreateLinkedTokenSource(options.Signal);
        using var kill = overflow.Token.Register(() => Kill(process));
        var stdout = new MemoryStream();
        var stderr = new MemoryStream();
        var exceeded = false;

        async Task ReadStdout()
        {
            var buffer = new byte[81920];
            int read;
            while (
                (
                    read = await process
                        .StandardOutput.BaseStream.ReadAsync(buffer, CancellationToken.None)
                        .ConfigureAwait(false)
                ) > 0
            )
            {
                if (stdout.Length + read > maxBytes)
                {
                    exceeded = true;
                    await overflow.CancelAsync().ConfigureAwait(false);
                    return;
                }

                stdout.Write(buffer, 0, read);
            }
        }

        async Task ReadStderr()
        {
            var buffer = new byte[8192];
            int read;
            while (
                (
                    read = await process
                        .StandardError.BaseStream.ReadAsync(buffer, CancellationToken.None)
                        .ConfigureAwait(false)
                ) > 0
            )
            {
                if (stderr.Length < MaxStderrBytes)
                {
                    stderr.Write(buffer, 0, read);
                }
            }
        }

        async Task WriteStdin()
        {
            if (stdin is null)
            {
                return;
            }

            try
            {
                await process.StandardInput.BaseStream.WriteAsync(stdin, CancellationToken.None).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The command stopped reading: its exit says why.
            }
        }

        var io = Task.WhenAll(ReadStdout(), ReadStderr(), WriteStdin());
        try
        {
            await process.WaitForExitAsync(options.Signal).ConfigureAwait(false);
            await io.WaitAsync(options.Signal).ConfigureAwait(false);
        }
        catch (Exception) when (options.Signal.IsCancellationRequested)
        {
            Kill(process);
            throw new OperationCanceledException(options.Signal);
        }
        catch
        {
            Kill(process);
            throw;
        }

        if (exceeded)
        {
            throw Failure($"command \"{file}\" output exceeded the {maxBytes / (1024 * 1024)} MiB session state limit");
        }

        options.Signal.ThrowIfCancellationRequested();
        return new CommandBufferResult(process.ExitCode, stdout.ToArray(), Encoding.UTF8.GetString(stderr.ToArray()));
    }

    [SlopwatchSuppress("SW003", "The process already exited, so there is nothing left to kill")]
    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception cause) when (cause is InvalidOperationException or Win32Exception)
        {
            // Already gone.
        }
    }
}

/// <summary>Hints the state code adds to a message. Upstream's <c>installBeforeRestoreHint</c>.</summary>
internal static class StateRunner
{
    /// <summary>A failed host command, with what it wrote to stderr. Upstream's <c>commandFailure</c>.</summary>
    public static EngineException CommandFailure(string text, string stderr)
    {
        var detail = stderr.Trim();
        return new EngineException(
            EngineErrorCodes.EngineFailure,
            detail.Length == 0 ? text : $"{text}: {detail}",
            retryable: false
        );
    }

    public static string InstallBeforeRestoreHint(bool? hasAppPath) =>
        hasAppPath == true
            ? "; session restore runs before fixtures that call app.install(), so install the app on each worker device beforehand"
            : "";
}
