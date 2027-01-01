// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Cli.Session.Daemon;

/// <summary>The scope a session daemon serves: its config file path, or its working directory when configless (upstream's <c>SessionScope</c>).</summary>
internal sealed record SessionScope(string Scope, string? ConfigPath);

/// <summary>Files for one daemon scope, deterministic per scope so concurrent starters serialize on <c>Lock</c> (upstream's <c>SessionAddress</c>).</summary>
internal sealed record SessionAddress(string Id, string Dir, string Lock, string Meta, string Log);

/// <summary>The metadata a running session daemon writes for its clients (upstream's <c>DaemonMeta</c>).</summary>
internal sealed class DaemonMeta
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("pid")]
    public required int Pid { get; init; }

    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("socket")]
    public required string Socket { get; init; }

    [JsonPropertyName("token")]
    public required string Token { get; init; }

    [JsonPropertyName("cwd")]
    public required string Cwd { get; init; }

    [JsonPropertyName("scope")]
    public required string Scope { get; init; }

    [JsonPropertyName("log")]
    public required string Log { get; init; }

    [JsonPropertyName("startedAt")]
    public required string StartedAt { get; init; }
}

/// <summary>One daemon's metadata file, the scope lock beside it, and what it holds (upstream's <c>DaemonMetaEntry</c>).</summary>
internal sealed record DaemonMetaEntry(string Path, string Lock, DaemonMeta Meta);

/// <summary>Session daemon addressing and immutable connection metadata (upstream's <c>session/daemon/socket.ts</c>).</summary>
internal static partial class DaemonSocket
{
    private const string MetaSuffix = ".meta.json";

    private const string WindowsPipePrefix = @"\\.\pipe\e2e-session-";

    // Upstream's MAX_SOCKET_PATH_BYTES (108 on Linux, 104 elsewhere), less the NUL terminator .NET's UnixDomainSocketEndPoint keeps room for.
    private static readonly int MaxSocketPathBytes = OperatingSystem.IsLinux() ? 107 : 103;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Resolves the daemon scope from <paramref name="cwd"/> and optional <paramref name="configPath"/>: config file path when one exists, else <paramref name="cwd"/>.</summary>
    public static SessionScope ResolveSessionScope(string cwd, string? configPath = null)
    {
        var (discovered, _) = Config.DiscoverConfig(cwd, configPath);
        if (discovered is not null)
        {
            var resolved = CanonicalPath(discovered);
            return new SessionScope(resolved, resolved);
        }

        return new SessionScope(CanonicalPath(cwd), null);
    }

    /// <summary><paramref name="target"/> with symlinks resolved, so every alias of one config or folder names one daemon scope.</summary>
    [SlopwatchSuppress("SW003", "If the native resolver is unavailable, fall back to the managed normalized path")]
    internal static string CanonicalPath(string target)
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.GetFullPath(target);
        }

        try
        {
            var resolved = RealPath(target, IntPtr.Zero);
            if (resolved != IntPtr.Zero)
            {
                try
                {
                    return Marshal.PtrToStringUTF8(resolved) ?? Path.GetFullPath(target);
                }
                finally
                {
                    Free(resolved);
                }
            }
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            // Fall back to the normalized path.
        }

        return Path.GetFullPath(target);
    }

    internal static string? Env(IReadOnlyDictionary<string, string?>? env, string name)
    {
        if (env is not null)
        {
            return env.TryGetValue(name, out var value) ? value : null;
        }

        return Environment.GetEnvironmentVariable(name);
    }

    /// <summary>Returns the user-private directory holding session sockets, metadata, and logs.</summary>
    public static string EnsureSessionDir(IReadOnlyDictionary<string, string?>? env = null)
    {
        var overrideDir = Env(env, "E2E_SESSION_DIR");
        string dir;
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            dir = Path.GetFullPath(overrideDir);
        }
        else if (OperatingSystem.IsWindows())
        {
            dir = Path.Combine(Env(env, "LOCALAPPDATA") ?? Path.GetTempPath(), "e2e", "sessions");
        }
        else
        {
            var uid = GetUid();
            dir = Path.Combine(
                Path.GetTempPath(),
                uid is null
                    ? "e2e-session"
                    : "e2e-session-" + uid.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }

        return LocalSocket.EnsurePrivateDir(dir, "E2E_SESSION_DIR");
    }

    /// <summary>Computes the lock, metadata, and log paths for <paramref name="scope"/>.</summary>
    public static SessionAddress SessionAddressFor(string scope, IReadOnlyDictionary<string, string?>? env = null)
    {
        var dir = EnsureSessionDir(env);
        var id = Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(scope))))
            .ToLowerInvariant()[..16];
        return new SessionAddress(
            id,
            dir,
            Path.Combine(dir, id + ".lock"),
            Path.Combine(dir, id + MetaSuffix),
            Path.Combine(
                dir,
                id + "-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".log"
            )
        );
    }

    /// <summary>
    /// The socket one daemon listens on, which clients read from its metadata. On POSIX it sits inside the private directory.
    /// On Windows each daemon picks an unguessable pipe name in the global pipe namespace.
    /// </summary>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> when the POSIX path is too long for a Unix socket.</exception>
    public static string DaemonSocketPath(SessionAddress address)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsPipePrefix + address.Id + "-" + RandomHex(16);
        }

        var socket = Path.Combine(address.Dir, address.Id + ".sock");
        var bytes = Encoding.UTF8.GetByteCount(socket);
        if (bytes > MaxSocketPathBytes)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                string.Create(
                    System.Globalization.CultureInfo.InvariantCulture,
                    $"session socket path {socket} is {bytes} bytes, over the {MaxSocketPathBytes}-byte Unix socket path limit; set E2E_SESSION_DIR to a shorter directory"
                )
            );
        }

        return socket;
    }

    /// <summary>Generates a 256-bit hex bearer token for daemon IPC authentication.</summary>
    public static string GenerateDaemonToken() => RandomHex(32);

    internal static string RandomHex(int bytes)
    {
        var buffer = RandomNumberGenerator.GetBytes(bytes);
        return Convert.ToHexString(buffer).ToLowerInvariant();
    }

    /// <summary>Writes daemon metadata atomically with mode 0600 so readers never see a half-written JSON file.</summary>
    public static void WriteDaemonMeta(
        string metaPath,
        DaemonMeta meta,
        IReadOnlyDictionary<string, string?>? env = null
    )
    {
        var tmp =
            metaPath
            + "."
            + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "."
            + RandomHex(4)
            + ".tmp";
        var text = JsonSerializer.Serialize(meta, Json) + "\n";
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            using (var stream = new FileStream(tmp, options))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(text);
                writer.Flush();
            }

            File.Move(tmp, metaPath, overwrite: true);
        }
        finally
        {
            LocalSocket.TryDelete(tmp);
        }
    }

    /// <summary>Reads and validates one daemon metadata file; returns null when absent, unreadable, or malformed.</summary>
    public static DaemonMeta? ReadDaemonMeta(string metaPath)
    {
        try
        {
            var attributes = File.GetAttributes(metaPath);
            if ((attributes & FileAttributes.Directory) != 0 || (attributes & FileAttributes.ReparsePoint) != 0)
            {
                return null;
            }

            var text = File.ReadAllText(metaPath);
            var meta = JsonSerializer.Deserialize<DaemonMeta>(text, WireJson);
            if (meta is null)
            {
                return null;
            }

            if (
                !ScopeId().IsMatch(meta.Id)
                || meta.Pid <= 0
                || string.IsNullOrEmpty(meta.Version)
                || string.IsNullOrEmpty(meta.Socket)
                || string.IsNullOrEmpty(meta.Token)
                || string.IsNullOrEmpty(meta.Cwd)
                || string.IsNullOrEmpty(meta.Scope)
                || string.IsNullOrEmpty(meta.Log)
                || string.IsNullOrEmpty(meta.StartedAt)
            )
            {
                return null;
            }

            return meta;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Lists every valid daemon metadata entry in <paramref name="dir"/>.</summary>
    public static IReadOnlyList<DaemonMetaEntry> ListDaemonMetas(string dir)
    {
        string[] entries;
        try
        {
            entries = [.. Directory.EnumerateFiles(dir).Order(StringComparer.Ordinal)];
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return [];
        }

        var metas = new List<DaemonMetaEntry>();
        foreach (var full in entries)
        {
            var name = Path.GetFileName(full);
            if (!name.EndsWith(MetaSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            var meta = ReadDaemonMeta(full);
            if (meta is not null)
            {
                metas.Add(new DaemonMetaEntry(full, Path.Combine(dir, name[..^MetaSuffix.Length] + ".lock"), meta));
            }
        }

        return metas;
    }

    /// <summary>Removes older crash logs for <paramref name="id"/> inside <paramref name="dir"/>, keeping <paramref name="keepLog"/> if given.</summary>
    [SlopwatchSuppress("SW003", "Best-effort cleanup racing another daemon deleting its own log")]
    public static void PruneScopeLogs(string dir, string id, string? keepLog = null)
    {
        var keep = keepLog is null ? null : Path.GetFullPath(keepLog);
        string[] files;
        try
        {
            files = [.. Directory.EnumerateFiles(dir)];
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return;
        }

        foreach (var full in files)
        {
            var name = Path.GetFileName(full);
            if (
                !name.StartsWith(id + "-", StringComparison.Ordinal) || !name.EndsWith(".log", StringComparison.Ordinal)
            )
            {
                continue;
            }

            if (keep is not null && Path.GetFullPath(full) == keep)
            {
                continue;
            }

            try
            {
                var attributes = File.GetAttributes(full);
                if ((attributes & FileAttributes.Directory) == 0 && (attributes & FileAttributes.ReparsePoint) == 0)
                {
                    File.Delete(full);
                }
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // Ignore races with another daemon cleaning up its own log.
            }
        }
    }

    /// <summary>
    /// Removes a dead daemon's metadata and log under the scope lock when its socket is confirmed absent, matching by the unique
    /// 256-bit bearer token so a replacement daemon's record is never deleted.
    /// </summary>
    public static void PruneStaleMeta(string metaPath, string lockPath, DaemonMeta expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        FileStream held;
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            held = new FileStream(lockPath, options);
        }
        catch (IOException cause) when (File.Exists(lockPath))
        {
            _ = cause;
            return;
        }

        try
        {
            var current = ReadDaemonMeta(metaPath);
            if (current is null || current.Token != expected.Token)
            {
                return;
            }

            LocalSocket.TryDelete(metaPath);
            LocalSocket.TryDelete(current.Log);
        }
        finally
        {
            held.Dispose();
            LocalSocket.TryDelete(lockPath);
        }
    }

    private static uint? GetUid()
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return GetEffectiveUserId();
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^[0-9a-f]{16}\z")]
    private static partial Regex ScopeId();

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "realpath", SetLastError = true)]
    private static extern IntPtr RealPath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr resolved);

    [DllImport("libc", EntryPoint = "free")]
    private static extern void Free(IntPtr pointer);
}
