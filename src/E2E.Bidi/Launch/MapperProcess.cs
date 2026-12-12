// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using E2E.Bidi.Install;
using WebDriverBiDi;
using WebDriverBiDi.Protocol;

namespace E2E.Bidi.Launch;

/// <summary>
/// The <c>chromium-bidi</c> mapper in a process of its own. Port of upstream's <c>packages/bidi/src/launch/mapper-process.ts</c>: the
/// process (<c>mapper-process.mjs</c>) connects to the CDP WebSocket URL named on its command line and speaks BiDi over stdio, one JSON
/// message per line; <see cref="MapperConnection"/> is the engine's end of that pipe. The mapper is Node code, so a host with Chromium needs
/// <c>node</c> on its path. .NET-only: <see cref="EnsureInstalledAsync"/> installs the pinned <c>chromium-bidi</c> package beside the script
/// once, into the browser cache, where upstream's <c>package.json</c> dependency resolves it.
/// </summary>
internal static class MapperProcess
{
    /// <summary>First line on stdout once the mapper serves, so the parent knows it can send. Upstream's <c>MAPPER_READY</c>.</summary>
    public const string MapperReady = "{\"e2e\":\"ready\"}";

    /// <summary>The <c>chromium-bidi</c> version upstream pins (<c>packages/bidi/package.json</c>).</summary>
    internal const string ChromiumBidiVersion = "159.0.8154-102";

    private static readonly SemaphoreSlim s_installing = new(1, 1);

    /// <summary>The path of <c>node</c> on this host's search path, or null. .NET-only: upstream runs under <c>process.execPath</c>.</summary>
    internal static string? FindNode()
    {
        var name = OperatingSystem.IsWindows() ? "node.exe" : "node";
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (directory.Length == 0)
            {
                continue;
            }

            var candidate = Path.Combine(directory, name);
            if (Executable.IsExecutableFile(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>The path of the embedded script <paramref name="name"/>, written once into the browser cache. .NET-only: upstream's scripts are files beside the module.</summary>
    internal static string ScriptPath(string name)
    {
        var assembly = typeof(MapperProcess).Assembly;
        using var resource = assembly.GetManifestResourceStream($"E2E.Bidi.Launch.{name}")
            ?? throw new InvalidOperationException($"the embedded script {name} is missing");
        using var memory = new MemoryStream();
        resource.CopyTo(memory);
        var bytes = memory.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes))[..12].ToLowerInvariant();
        var directory = Path.Combine(CacheRoot(), "launch", hash);
        var file = Path.Combine(directory, name);
        if (File.Exists(file))
        {
            return file;
        }

        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $".{name}.{Guid.NewGuid():N}.tmp");
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, file, true);
        return file;
    }

    /// <summary>
    /// The path of the mapper script, with <c>chromium-bidi</c> installed beside it. Concurrent callers (processes too) share one install
    /// through a lock file. .NET-only.
    /// </summary>
    public static async Task<string> EnsureInstalledAsync(CancellationToken cancellationToken)
    {
        var root = CacheRoot();
        var script = ScriptPath("mapper-process.mjs");
        var directory = Path.Combine(
            root,
            $"chromium-bidi-{ChromiumBidiVersion}-{Path.GetFileName(Path.GetDirectoryName(script))}"
        );
        var entry = Path.Combine(directory, "mapper-process.mjs");
        var package = Path.Combine(directory, "node_modules", "chromium-bidi", "package.json");
        if (FindNode() is null)
        {
            throw LaunchFailed("the chromium-bidi mapper needs Node.js (node on the path), and none was found");
        }

        if (File.Exists(package) && File.Exists(entry))
        {
            return entry;
        }

        var npm = FindOnPath(OperatingSystem.IsWindows() ? "npm.cmd" : "npm")
            ?? throw LaunchFailed("installing the chromium-bidi mapper needs npm on the path, and none was found");
        await s_installing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(root);
            var release = await InstallLock
                .HoldInstallLockAsync(
                    Path.Combine(root, $".chromium-bidi-{ChromiumBidiVersion}.lock"),
                    static () => { },
                    cancellationToken
                )
                .ConfigureAwait(false);
            try
            {
                if (File.Exists(package) && File.Exists(entry))
                {
                    return entry;
                }

                var work = Path.Combine(root, $".chromium-bidi-{ChromiumBidiVersion}.{Guid.NewGuid():N}");
                Directory.CreateDirectory(work);
                try
                {
                    File.WriteAllText(
                        Path.Combine(work, "package.json"),
                        $"{{\"private\":true,\"type\":\"module\",\"dependencies\":{{\"chromium-bidi\":\"{ChromiumBidiVersion}\"}}}}"
                    );
                    File.Copy(script, Path.Combine(work, "mapper-process.mjs"), true);
                    var info = new ProcessStartInfo(npm)
                    {
                        WorkingDirectory = work,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    };
                    foreach (
                        var argument in new[]
                        {
                            "install",
                            "--no-audit",
                            "--no-fund",
                            "--ignore-scripts",
                            "--loglevel=error",
                        }
                    )
                    {
                        info.ArgumentList.Add(argument);
                    }

                    using var process = Process.Start(info) ?? throw LaunchFailed("npm could not start");
                    var output = new StringBuilder();
                    process.OutputDataReceived += (_, e) =>
                    {
                        if (e.Data is not null)
                        {
                            lock (output)
                            {
                                output.AppendLine(e.Data);
                            }
                        }
                    };
                    process.ErrorDataReceived += (_, e) =>
                    {
                        if (e.Data is not null)
                        {
                            lock (output)
                            {
                                output.AppendLine(e.Data);
                            }
                        }
                    };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    limit.CancelAfter(TimeSpan.FromMinutes(5));
                    try
                    {
                        await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        process.Kill(true);
                        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                        cancellationToken.ThrowIfCancellationRequested();
                        throw LaunchFailed("installing the chromium-bidi mapper took more than 5 minutes");
                    }

                    if (process.ExitCode != 0)
                    {
                        throw LaunchFailed(
                            $"installing the chromium-bidi mapper failed (npm exit code {process.ExitCode}):\n{output}".Trim()
                        );
                    }

                    if (Directory.Exists(directory))
                    {
                        Directory.Delete(directory, true);
                    }

                    Directory.Move(work, directory);
                    return entry;
                }
                finally
                {
                    if (Directory.Exists(work))
                    {
                        Directory.Delete(work, true);
                    }
                }
            }
            finally
            {
                release();
            }
        }
        finally
        {
            _ = s_installing.Release();
        }
    }

    private static string CacheRoot() => BrowserInstall.RootFor(EnvironmentVariables());

    private static Dictionary<string, string?> EnvironmentVariables()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    private static string? FindOnPath(string name)
    {
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (directory.Length > 0 && Executable.IsExecutableFile(Path.Combine(directory, name)))
            {
                return Path.Combine(directory, name);
            }
        }

        return null;
    }

    private static InfrastructureException LaunchFailed(string message) => new("BROWSER_LAUNCH_FAILED", message);
}

/// <summary>
/// The mapper's stdio as a BiDi transport: one JSON message per line on its stdin and stdout. .NET-only: upstream's <c>BidiTransport</c> over
/// the child's pipes; the protocol client is the library's, so the pipe is a subclass of its <see cref="Connection"/> (as COMPATIBILITY.md,
/// "BiDi engine", says).
/// </summary>
internal sealed class MapperConnection(Process child, StreamReader output) : Connection
{
    private readonly Process _child = child;
    private readonly StreamReader _output = output;
    private bool _started;

    /// <inheritdoc />
    public override ConnectionKind ConnectionKind => ConnectionKind.Pipes;

    /// <inheritdoc />
    protected override bool IsConnectionOpen => Volatile.Read(ref _started) && !_child.HasExited;

    /// <inheritdoc />
    protected override Task StartConnectionAsync(CancellationToken cancellationToken)
    {
        // The process is already running and said it is ready: starting the connection starts reading it.
        Volatile.Write(ref _started, true);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task StopConnectionAsync(CancellationToken cancellationToken)
    {
        // The mapper exits when its stdin closes.
        Volatile.Write(ref _started, false);
        try
        {
            _child.StandardInput.Close();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // Gone already.
            Debug.WriteLine(e.Message);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task SendConnectionDataAsync(
        ReadOnlyMemory<byte> messageBuffer,
        CancellationToken cancellationToken
    )
    {
        var stream = _child.StandardInput.BaseStream;
        var line = new byte[messageBuffer.Length + 1];
        messageBuffer.CopyTo(line);
        line[^1] = (byte)'\n';
        await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task ReceiveDataAsync()
    {
        try
        {
            while (await _output.ReadLineAsync(ConnectionCancellationToken).ConfigureAwait(false) is { } line)
            {
                var length = Encoding.UTF8.GetByteCount(line);
                var owner = MemoryPool<byte>.Shared.Rent(length);
                _ = Encoding.UTF8.GetBytes(line, owner.Memory.Span);
                await NotifyDataReceivedObserverAsync(owner, length).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
            await NotifyConnectionErrorObserversAsync("the mapper's stdout failed", e).ConfigureAwait(false);
            return;
        }

        await NotifyRemoteDisconnectedObserversAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;
}
