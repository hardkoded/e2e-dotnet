// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Tar;
using System.Text;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>Takes a consistent copy of a SQLite file. Upstream's <c>SqliteSnapshotter</c>.</summary>
internal delegate Task<byte[]?> SqliteSnapshotter(string filePath, long remainingBytes);

internal sealed record PackDirectoryOptions
{
    public IReadOnlySet<string>? Exclude { get; init; }

    public SqliteSnapshotter? SnapshotSqlite { get; init; }

    public long? MaxUncompressedBytes { get; init; }

    public Action<long>? OnUncompressedBytes { get; init; }
}

internal enum TarExtractor
{
    NodeTar,
    Toybox,
}

internal sealed record ValidateTarOptions
{
    public IReadOnlySet<string>? ProtectedPaths { get; init; }

    public IReadOnlySet<string>? RequireDirs { get; init; }

    public TarExtractor Extractor { get; init; } = TarExtractor.NodeTar;

    public long? MaxUncompressedBytes { get; init; }
}

internal sealed record UnpackDirectoryOptions
{
    public IReadOnlySet<string>? Preserve { get; init; }

    public IReadOnlyList<string>? ClearDirs { get; init; }

    public IReadOnlyList<string>? EnsureDirs { get; init; }
}

/// <summary>Packs, validates, and unpacks the tar archives of an app's data. Upstream's <c>state/archive.ts</c>.</summary>
internal static class StateArchive
{
    private static readonly IReadOnlySet<string> AndroidProtectedPaths = new HashSet<string>(StringComparer.Ordinal)
    {
        "lib",
    };
    private const int ToyboxUstarMaxBytes = 100;
    private const long UstarMaxMtimeSeconds = 0x1FFFFFFFFL;

    private static EngineException Failure(string message) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false);

    private static string NormalizeKey(string relPath, bool caseInsensitive) =>
        caseInsensitive ? relPath.Normalize(NormalizationForm.FormKD).ToLowerInvariant() : relPath;

    private static HashSet<string> BuildKeySet(IEnumerable<string>? paths, bool caseInsensitive)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (paths is null)
        {
            return keys;
        }

        foreach (var item in paths)
        {
            keys.Add(NormalizeKey(item, caseInsensitive));
        }

        return keys;
    }

    private static bool MatchesPrefix(string relPath, HashSet<string> keySet, bool caseInsensitive)
    {
        if (keySet.Count == 0)
        {
            return false;
        }

        var parts = relPath.Split('/');
        var prefix = "";
        for (var i = 0; i < parts.Length; i++)
        {
            prefix = i == 0 ? parts[0] : $"{prefix}/{parts[i]}";
            if (keySet.Contains(NormalizeKey(prefix, caseInsensitive)))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizeEntryPath(string rawPath)
    {
        var stripped = StateCodec.NormalizeEntryPath(rawPath);
        return stripped == "." ? "" : stripped;
    }

    private static bool IsSafeRelativePath(string relPath) => StateCodec.IsCleanSnapshotPath(relPath);

    // ---- posix path helpers (node's path.posix) ----

    private static string PosixNormalize(string path)
    {
        if (path.Length == 0)
        {
            return ".";
        }

        var absolute = path.StartsWith('/');
        var trailing = path.EndsWith('/');
        var stack = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part is "" or ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (stack.Count > 0 && stack[^1] != "..")
                {
                    stack.RemoveAt(stack.Count - 1);
                }
                else if (!absolute)
                {
                    stack.Add("..");
                }

                continue;
            }

            stack.Add(part);
        }

        var joined = string.Join('/', stack);
        if (joined.Length == 0)
        {
            return absolute ? "/"
                : trailing ? "./"
                : ".";
        }

        return (absolute ? "/" : "") + joined + (trailing ? "/" : "");
    }

    private static string PosixDirname(string path)
    {
        var trimmed = path.Length > 1 ? path.TrimEnd('/') : path;
        var slash = trimmed.LastIndexOf('/');
        return slash < 0 ? "."
            : slash == 0 ? "/"
            : trimmed[..slash];
    }

    private static string PosixJoin(string left, string right) => PosixNormalize(left + "/" + right);

    // ---- node-tar's check(), strict ----

    private static string Win32Root(string path)
    {
        static bool IsSep(char c) => c is '/' or '\\';
        var len = path.Length;
        var end = 0;
        if (len > 0 && IsSep(path[0]))
        {
            end = 1;
            if (len > 1 && IsSep(path[1]))
            {
                var j = 2;
                var last = j;
                while (j < len && !IsSep(path[j]))
                {
                    j++;
                }

                if (j < len && j != last)
                {
                    last = j;
                    while (j < len && IsSep(path[j]))
                    {
                        j++;
                    }

                    if (j < len && j != last)
                    {
                        last = j;
                        while (j < len && !IsSep(path[j]))
                        {
                            j++;
                        }

                        if (j == len)
                        {
                            end = j;
                        }
                        else if (j != last)
                        {
                            end = j + 1;
                        }
                    }
                }
            }
        }
        else if (len > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            end = len > 2 && IsSep(path[2]) ? 3 : 2;
        }

        return path[..end];
    }

    private static (string Root, string Stripped) StripAbsolutePath(string path)
    {
        var roots = "";
        string root;
        while ((root = Win32Root(path)).Length > 0)
        {
            if (path[0] == '/' && !path.StartsWith("//?/", StringComparison.Ordinal))
            {
                root = "/";
            }

            path = path[root.Length..];
            roots += root;
        }

        return (roots, path);
    }

    /// <summary>Whether the <c>tar</c> package's strict extraction would take the entry: no root, no <c>..</c> that can leave the directory, no device. Upstream's <c>canExtract</c> over <c>UnpackBase.check</c>.</summary>
    private static bool CanExtract(string path, string linkPath, TarItemType type, string typeName)
    {
        const int maxDepth = 1024;
        const int maxPathLength = 32768;
        if (path.Split('/').Length > maxDepth)
        {
            return false;
        }

        if (linkPath.Length > 0 && linkPath.Split('/').Length > maxDepth)
        {
            return false;
        }

        if (path.Length > maxPathLength || linkPath.Length > maxPathLength)
        {
            return false;
        }

        if (
            !StripAbsoluteField(path, path, type, isPath: true)
            || !StripAbsoluteField(linkPath, path, type, isPath: false)
        )
        {
            return false;
        }

        var absolute = PosixNormalize("/container/" + path);
        if (absolute.Length > 1)
        {
            absolute = absolute.TrimEnd('/');
        }

        if (absolute != "/container" && !absolute.StartsWith("/container/", StringComparison.Ordinal))
        {
            return false;
        }

        if (absolute == "/container" && type != TarItemType.Directory)
        {
            return false;
        }

        return type is TarItemType.File or TarItemType.Directory or TarItemType.SymbolicLink or TarItemType.Link
            || typeName is "OldFile" or "ContiguousFile";
    }

    private static bool StripAbsoluteField(string value, string entryPath, TarItemType type, bool isPath)
    {
        if (value.Length == 0)
        {
            return true;
        }

        var (root, stripped) = StripAbsolutePath(value);
        var parts = stripped.Replace('\\', '/').Split('/');
        if (parts.Contains(".."))
        {
            if (isPath || type == TarItemType.Link)
            {
                return false;
            }

            var firstName = Array.FindIndex(parts, static part => part is not ("" or "." or ".."));
            if (firstName != -1 && Array.IndexOf(parts, "..", firstName) >= 0)
            {
                return false;
            }

            var entryDir = PosixDirname(PosixNormalize(entryPath));
            var resolved = PosixNormalize(PosixJoin(entryDir, string.Join('/', parts)));
            if (resolved.StartsWith("../", StringComparison.Ordinal) || resolved == "..")
            {
                return false;
            }
        }

        return root.Length == 0;
    }

    private static bool CanExtract(TarItem entry) => CanExtract(entry.Path, entry.LinkPath, entry.Type, entry.TypeName);

    private static string? InternalSymlinkTarget(
        string entryRelPath,
        string target,
        HashSet<string> protectedKeys,
        bool caseInsensitive
    )
    {
        if (
            target.Length == 0
            || target.Contains('\0', StringComparison.Ordinal)
            || target.Contains('\\', StringComparison.Ordinal)
            || target.StartsWith('/')
        )
        {
            return null;
        }

        var parts = target.Split('/');
        var firstName = Array.FindIndex(parts, static part => part is not ("" or "." or ".."));
        if (firstName != -1 && Array.IndexOf(parts, "..", firstName) >= 0)
        {
            return null;
        }

        var resolved = PosixJoin(PosixDirname(entryRelPath), target);
        if (resolved is "." or ".." || resolved.StartsWith("../", StringComparison.Ordinal) || resolved.StartsWith('/'))
        {
            return null;
        }

        return MatchesPrefix(resolved, protectedKeys, caseInsensitive) ? null : resolved;
    }

    // ---- file system ----

    private sealed record Lstat(
        bool IsSymlink,
        bool IsDirectory,
        bool IsFile,
        int Mode,
        long Size,
        DateTimeOffset Mtime
    );

    [SlopwatchSuppress("SW003", "The entry vanished between the two reads, so the mode is left unset")]
    private static Lstat? LstatOrNull(string path)
    {
        FileSystemInfo info = Directory.Exists(path) && !IsLink(path) ? new DirectoryInfo(path) : new FileInfo(path);
        if (!info.Exists && info.LinkTarget is null)
        {
            return null;
        }

        var link = info.LinkTarget is not null;
        var isDirectory = !link && info is DirectoryInfo;
        var mode = isDirectory ? 0x1ed : 0x1a4;
        if (!OperatingSystem.IsWindows() && !link)
        {
            try
            {
                mode = (int)File.GetUnixFileMode(path) & 0xfff;
            }
            catch (IOException)
            {
                // The entry vanished between the two reads.
            }
        }

        var size = info is FileInfo { Exists: true } file && !link ? file.Length : 0;
        return new Lstat(
            link,
            isDirectory,
            !link && !isDirectory && (size > 0 || IsRegularFile(path)),
            mode,
            size,
            info.LastWriteTimeUtc
        );
    }

    /// <summary>
    /// .NET-only: whether an empty entry is a file, not a FIFO, socket, or device, which upstream's <c>lstat().isFile()</c> tells apart
    /// and <see cref="FileInfo"/> does not. Opening a FIFO blocks, so the type is read from the header <see cref="TarWriter"/> writes,
    /// which it takes from <c>lstat</c>; a socket is one it refuses.
    /// </summary>
    [SlopwatchSuppress("SW003", "An entry the writer refuses is not a regular file")]
    internal static bool IsRegularFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            using var stream = new MemoryStream();
            using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
            {
                writer.WriteEntry(path, "entry");
            }

            stream.Position = 0;
            using var reader = new TarReader(stream);
            return reader.GetNextEntry()?.EntryType == TarEntryType.RegularFile;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // Only a regular file is opened, so reading it later fails as upstream's read does.
            return true;
        }
    }

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null;

    private static bool IsSqliteFile(string path)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            var header = new byte[StateCodec.SqliteHeader.Length];
            return stream.Read(header, 0, header.Length) == header.Length
                && header.AsSpan().SequenceEqual(StateCodec.SqliteHeader);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The path with every symbolic link resolved. Upstream's <c>realpathSync.native</c>.</summary>
    public static string RealPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "/";
        var current = root;
        var pending = new Queue<string>(
            full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
        );
        var hops = 0;
        while (pending.Count > 0)
        {
            var part = pending.Dequeue();
            var next = Path.Combine(current, part);
            var target = new FileInfo(next).LinkTarget;
            if (target is null)
            {
                current = next;
                continue;
            }

            if (++hops > 40)
            {
                throw new IOException("too many symbolic links");
            }

            var resolved = Path.IsPathRooted(target) ? target : Path.Combine(current, target);
            var rest = pending.ToArray();
            pending.Clear();
            var resolvedRoot = Path.GetPathRoot(resolved) ?? root;
            current = resolvedRoot;
            foreach (
                var piece in resolved[resolvedRoot.Length..]
                    .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
                    .Concat(rest)
            )
            {
                pending.Enqueue(piece);
            }
        }

        return Path.GetFullPath(current);
    }

    [SlopwatchSuppress("SW003", "The file is already gone, which is the state the removal wants")]
    private static void RemoveTreeSafe(string targetAbs)
    {
        var stat = LstatOrNull(targetAbs);
        if (stat is null)
        {
            return;
        }

        if (stat.IsDirectory)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(targetAbs, (UnixFileMode)0x1c0);
            }

            foreach (var child in Directory.EnumerateFileSystemEntries(targetAbs))
            {
                RemoveTreeSafe(child);
            }

            Directory.Delete(targetAbs, recursive: true);
            return;
        }

        try
        {
            File.Delete(targetAbs);
        }
        catch (FileNotFoundException)
        {
            // Gone already.
        }
    }

    private static bool IsUnder(string root, string child) =>
        child == root || child.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    /// <summary>Packs the directory into a raw tar, leaving out what is excluded, every symlink strict extraction cannot restore, and each SQLite file's live bytes in favor of its snapshot. Upstream's <c>packDirectory</c>.</summary>
    public static async Task<byte[]> PackDirectoryAsync(string rootDir, PackDirectoryOptions? options = null)
    {
        options ??= new PackDirectoryOptions();
        var canonicalRoot = RealPath(rootDir);
        var excludeKeys = BuildKeySet(options.Exclude, true);
        var maxUncompressed = options.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        var items = new List<TarItem>();
        var links = new List<(string Rel, string Target, Lstat Stat)>();
        var skipDiskPaths = new HashSet<string>(StringComparer.Ordinal);
        var symlinkKeys = new HashSet<string>(StringComparer.Ordinal);
        long accounted = 0;

        async Task Visit(string dirAbs, string relPrefix)
        {
            IEnumerable<string> names;
            try
            {
                names = Directory
                    .EnumerateFileSystemEntries(dirAbs)
                    .Select(Path.GetFileName)
                    .Order(StringComparer.Ordinal)
                    .ToList()!;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }

            foreach (var name in names)
            {
                var rel = relPrefix.Length == 0 ? name : $"{relPrefix}/{name}";
                if (MatchesPrefix(rel, excludeKeys, true) || skipDiskPaths.Contains(rel))
                {
                    continue;
                }

                var abs = Path.Combine(dirAbs, name);
                var stat = LstatOrNull(abs);
                if (stat is null)
                {
                    continue;
                }

                if (stat.IsSymlink)
                {
                    symlinkKeys.Add(NormalizeKey(rel, true));
                    links.Add((rel, new FileInfo(abs).LinkTarget ?? "", stat));
                    continue;
                }

                if (stat.IsDirectory)
                {
                    try
                    {
                        if (!IsUnder(canonicalRoot, RealPath(abs)))
                        {
                            continue;
                        }
                    }
                    catch (IOException)
                    {
                        continue;
                    }

                    items.Add(
                        new TarItem
                        {
                            Path = rel,
                            Type = TarItemType.Directory,
                            Mode = stat.Mode & 0x1ff,
                            Mtime = stat.Mtime,
                        }
                    );
                    await Visit(abs, rel).ConfigureAwait(false);
                    continue;
                }

                if (!stat.IsFile)
                {
                    continue;
                }

                if (options.SnapshotSqlite is not null && IsSqliteFile(abs))
                {
                    var backup = await options
                        .SnapshotSqlite(abs, Math.Max(0, maxUncompressed - accounted))
                        .ConfigureAwait(false);
                    if (backup is not null)
                    {
                        accounted += backup.Length;
                        if (accounted > maxUncompressed)
                        {
                            throw Failure("app data container exceeds the session state limit");
                        }

                        var current = LstatOrNull(abs);
                        items.Add(
                            new TarItem
                            {
                                Path = rel,
                                Type = TarItemType.File,
                                Mode = (current?.Mode ?? 0x1a4) & 0x1ff,
                                Mtime = current?.Mtime,
                                Data = backup,
                            }
                        );
                        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
                        {
                            skipDiskPaths.Add(rel + suffix);
                        }
                    }

                    continue;
                }

                accounted += stat.Size;
                if (accounted > maxUncompressed)
                {
                    throw Failure("app data container exceeds the session state limit");
                }

                byte[] data;
                try
                {
                    data = await File.ReadAllBytesAsync(abs).ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is FileNotFoundException or DirectoryNotFoundException)
                {
                    accounted -= stat.Size;
                    continue;
                }

                items.Add(
                    new TarItem
                    {
                        Path = rel,
                        Type = TarItemType.File,
                        Mode = stat.Mode & 0x1ff,
                        Mtime = stat.Mtime,
                        Data = data,
                    }
                );
            }
        }

        await Visit(rootDir, "").ConfigureAwait(false);
        foreach (var (rel, target, stat) in links)
        {
            if (!CanExtract(rel, target, TarItemType.SymbolicLink, ""))
            {
                continue;
            }

            var resolved = InternalSymlinkTarget(rel, target, excludeKeys, true);
            if (resolved is null || MatchesPrefix(resolved, symlinkKeys, true))
            {
                continue;
            }

            items.Add(
                new TarItem
                {
                    Path = rel,
                    Type = TarItemType.SymbolicLink,
                    Mode = 0x1ff,
                    Mtime = stat.Mtime,
                    LinkPath = target,
                }
            );
        }

        if (items.Count == 0)
        {
            options.OnUncompressedBytes?.Invoke(0);
            return [];
        }

        var tar = TarItems.Write(items);
        if (tar.LongLength > maxUncompressed + 4L * 1024 * 1024)
        {
            throw Failure($"app data container exceeds the {maxUncompressed / (1024 * 1024)} MiB session state limit");
        }

        options.OnUncompressedBytes?.Invoke(accounted);
        return tar;
    }

    /// <summary>Checks a raw tar before anything restores it, and returns the bytes to restore: unchanged, or for the Toybox extractor rewritten as clean ustar. Upstream's <c>validateTarBuffer</c>.</summary>
    public static Task<byte[]> ValidateTarBuffer(byte[] tarBuffer, ValidateTarOptions? options = null)
    {
        options ??= new ValidateTarOptions();
        if (tarBuffer.Length == 0)
        {
            return Task.FromResult<byte[]>(tarBuffer);
        }

        StateCodec.AssertRawTar(tarBuffer);
        var toybox = options.Extractor == TarExtractor.Toybox;
        var caseInsensitive = !toybox;
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var parentDirs = new List<string>();
        var symlinkKeys = new HashSet<string>(StringComparer.Ordinal);
        var symlinkTargets = new List<string>();
        var androidEntries = toybox ? new List<TarItem>() : null;
        var protectedKeys = BuildKeySet(options.ProtectedPaths, caseInsensitive);
        var requireDirKeys = BuildKeySet(options.RequireDirs, caseInsensitive);
        var maxUncompressed = options.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        long totalBytes = 0;

        try
        {
            foreach (var entry in TarItems.Read(tarBuffer))
            {
                var rel = NormalizeEntryPath(entry.Path);
                if (entry.Type is not (TarItemType.File or TarItemType.Directory or TarItemType.SymbolicLink))
                {
                    throw DeviceSupport.InvalidState(
                        $"session state archive contains unsupported entry type \"{entry.Name}\""
                    );
                }

                if (!toybox && !CanExtract(entry))
                {
                    throw DeviceSupport.InvalidState(
                        entry.Type == TarItemType.SymbolicLink
                            ? "session state archive contains an unsafe symlink"
                            : "session state archive contains an invalid path"
                    );
                }

                if (rel.Length == 0 && entry.Type == TarItemType.Directory)
                {
                    continue;
                }

                if (!IsSafeRelativePath(rel))
                {
                    throw DeviceSupport.InvalidState("session state archive contains an invalid path");
                }

                var key = NormalizeKey(rel, caseInsensitive);
                if (MatchesPrefix(rel, protectedKeys, caseInsensitive))
                {
                    throw DeviceSupport.InvalidState(
                        "session state archive attempts to write a protected container path"
                    );
                }

                if (requireDirKeys.Contains(key) && entry.Type != TarItemType.Directory)
                {
                    throw DeviceSupport.InvalidState("session state archive must not replace required directory");
                }

                if (toybox && entry.Type == TarItemType.Directory && (entry.Mode & 0xc0) != 0xc0)
                {
                    // 0o300: writable and searchable by the owner.
                    throw DeviceSupport.InvalidState(
                        "Android session state directories must be writable and searchable by the app"
                    );
                }

                if (entry.Type == TarItemType.SymbolicLink)
                {
                    var target = entry.LinkPath;
                    var resolved = InternalSymlinkTarget(rel, target, protectedKeys, caseInsensitive);
                    if (resolved is null)
                    {
                        throw DeviceSupport.InvalidState("session state archive contains an unsafe symlink");
                    }

                    if (seenKeys.Contains(key))
                    {
                        throw DeviceSupport.InvalidState("session state archive conflicts with a symlink");
                    }

                    symlinkKeys.Add(key);
                    symlinkTargets.Add(resolved);
                    if (
                        toybox
                        && (
                            Encoding.UTF8.GetByteCount(rel) > ToyboxUstarMaxBytes
                            || Encoding.UTF8.GetByteCount(target) > ToyboxUstarMaxBytes
                        )
                    )
                    {
                        throw DeviceSupport.InvalidState(
                            "session state archive symlink exceeds Android ustar length limit"
                        );
                    }
                }
                else if (symlinkKeys.Contains(key))
                {
                    throw DeviceSupport.InvalidState("session state archive conflicts with a symlink");
                }

                seenKeys.Add(key);
                var slash = rel.LastIndexOf('/');
                if (slash != -1)
                {
                    parentDirs.Add(rel[..slash]);
                }

                totalBytes += entry.Size;
                if (totalBytes > maxUncompressed)
                {
                    throw DeviceSupport.InvalidState("session state archive exceeds the session state limit");
                }

                androidEntries?.Add(AndroidTarEntry(rel, entry));
            }
        }
        catch (Exception cause) when (cause is not EngineException)
        {
            throw DeviceSupport.InvalidState("session state archive is invalid");
        }

        if (parentDirs.Any(parent => MatchesPrefix(parent, symlinkKeys, caseInsensitive)))
        {
            throw DeviceSupport.InvalidState("session state archive traverses a symlink");
        }

        if (symlinkTargets.Any(target => MatchesPrefix(target, symlinkKeys, caseInsensitive)))
        {
            throw DeviceSupport.InvalidState("session state archive contains a symlink chain");
        }

        return Task.FromResult(androidEntries is null ? tarBuffer : PackAndroidTar(androidEntries));
    }

    /// <summary>Replaces the directory's contents with the tar's, keeping what <c>Preserve</c> names. Upstream's <c>unpackDirectory</c>.</summary>
    public static Task UnpackDirectory(string destDir, byte[]? tarBuffer, UnpackDirectoryOptions? options = null)
    {
        options ??= new UnpackDirectoryOptions();
        var canonicalRoot = RealPath(destDir);
        var preserveKeys = BuildKeySet(options.Preserve, true);
        var clearKeys = BuildKeySet(options.ClearDirs, true);
        foreach (var path in Directory.EnumerateFileSystemEntries(canonicalRoot).ToList())
        {
            var name = Path.GetFileName(path);
            var key = NormalizeKey(name, true);
            if (preserveKeys.Contains(key))
            {
                continue;
            }

            if (clearKeys.Contains(key) && LstatOrNull(path) is { IsDirectory: true })
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(path, (UnixFileMode)0x1c0);
                }

                foreach (var grand in Directory.EnumerateFileSystemEntries(path).ToList())
                {
                    RemoveTreeSafe(grand);
                }

                continue;
            }

            RemoveTreeSafe(path);
        }

        if (tarBuffer is { Length: > 0 })
        {
            try
            {
                Extract(tarBuffer, canonicalRoot);
            }
            catch (Exception cause) when (cause is not EngineException)
            {
                throw DeviceSupport.InvalidState("could not unpack session state archive");
            }
        }

        foreach (var rel in options.EnsureDirs ?? [])
        {
            Directory.CreateDirectory(Path.Combine(canonicalRoot, rel));
        }

        return Task.CompletedTask;
    }

    /// <summary>Extracts the validated tar into the root: replacing what is in the way, never writing through a symlink, with each entry's mode exact. Stands for the <c>tar</c> package's <c>extract</c> with <c>unlink</c> and <c>chmod</c>.</summary>
    private static void Extract(byte[] tar, string root)
    {
        foreach (var entry in TarItems.Read(tar))
        {
            var rel = NormalizeEntryPath(entry.Path);
            if (!CanExtract(entry) || (rel.Length == 0 && entry.Type != TarItemType.Directory))
            {
                throw DeviceSupport.InvalidState("could not unpack session state archive");
            }

            if (rel.Length == 0)
            {
                continue;
            }

            var target = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            EnsureParents(root, target);
            var mode = entry.Mode & 0x1ff;
            switch (entry.Type)
            {
                case TarItemType.Directory:
                    if (LstatOrNull(target) is { IsDirectory: false })
                    {
                        RemoveTreeSafe(target);
                    }

                    Directory.CreateDirectory(target);
                    SetMode(target, mode | 0x1c0);
                    break;
                case TarItemType.File:
                    RemoveTreeSafe(target);
                    File.WriteAllBytes(target, entry.Data);
                    SetMode(target, mode);
                    if (entry.Mtime is { } mtime)
                    {
                        File.SetLastWriteTimeUtc(target, mtime.UtcDateTime);
                    }

                    break;
                case TarItemType.SymbolicLink:
                    RemoveTreeSafe(target);
                    File.CreateSymbolicLink(target, entry.LinkPath);
                    break;
                default:
                    throw DeviceSupport.InvalidState("could not unpack session state archive");
            }
        }
    }

    private static void SetMode(string path, int mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, (UnixFileMode)mode);
        }
    }

    private static void EnsureParents(string root, string target)
    {
        var parent = Path.GetDirectoryName(target)!;
        var relative = Path.GetRelativePath(root, parent);
        var current = root;
        if (relative == ".")
        {
            return;
        }

        foreach (var part in relative.Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            var stat = LstatOrNull(current);
            if (stat is null)
            {
                Directory.CreateDirectory(current);
            }
            else if (stat.IsSymlink || !stat.IsDirectory)
            {
                throw DeviceSupport.InvalidState("could not unpack session state archive");
            }
        }
    }

    private static TarItem AndroidTarEntry(string rel, TarItem entry)
    {
        var mode = entry.Mode & 0x1ff;
        if (entry.Type == TarItemType.Directory)
        {
            return new TarItem
            {
                Path = rel,
                Type = TarItemType.Directory,
                Mode = (mode & 0x2d) | 0x1c0,
            };
        }

        if (entry.Type == TarItemType.SymbolicLink)
        {
            return new TarItem
            {
                Path = rel,
                Type = TarItemType.SymbolicLink,
                Mode = mode,
                LinkPath = entry.LinkPath,
            };
        }

        var file = new TarItem
        {
            Path = rel,
            Type = TarItemType.File,
            Mode = mode,
            Data = entry.Data,
        };
        if (entry.Mtime is { } mtime)
        {
            var seconds = mtime.ToUnixTimeSeconds();
            if (seconds is >= 0 and <= UstarMaxMtimeSeconds)
            {
                file = file with { Mtime = mtime };
            }
        }

        return file;
    }

    private static byte[] PackAndroidTar(List<TarItem> cleanEntries)
    {
        if (cleanEntries.Count == 0)
        {
            return [];
        }

        foreach (var entry in cleanEntries)
        {
            if (!TarItems.FitsUstar(entry.Path))
            {
                throw DeviceSupport.InvalidState("session state archive path exceeds Android ustar length limit");
            }
        }

        var tar = TarItems.Write(cleanEntries, ustarOnly: true);
        if (tar.LongLength > StateCodec.MaxStateUncompressedBytes)
        {
            throw Failure(
                $"Android app data exceeds the {StateCodec.MaxStateUncompressedBytes / (1024 * 1024)} MiB session state limit"
            );
        }

        return tar;
    }

    /// <summary>Rewrites the tar a device's <c>tar</c> printed as the clean ustar Android restores: hard links become files, links that cannot be restored are dropped. Upstream's <c>canonicalizeAndroidTar</c>.</summary>
    public static Task<byte[]> CanonicalizeAndroidTar(byte[] rawTar)
    {
        if (rawTar.Length == 0)
        {
            return Task.FromResult<byte[]>([]);
        }

        StateCodec.AssertRawTar(rawTar);
        var protectedKeys = BuildKeySet(AndroidProtectedPaths, false);
        var cleanEntries = new List<TarItem>();
        var regularFiles = new Dictionary<string, TarItem>(StringComparer.Ordinal);
        var symlinkKeys = new HashSet<string>(StringComparer.Ordinal);
        var symlinkTargets = new Dictionary<TarItem, string>(ReferenceEqualityComparer.Instance);
        long totalBytes = 0;

        foreach (var entry in TarItems.Read(rawTar))
        {
            var rel = NormalizeEntryPath(entry.Path);
            if (rel.Length == 0 && entry.Type == TarItemType.Directory)
            {
                continue;
            }

            var type = entry.Type == TarItemType.Link ? TarItemType.File : entry.Type;
            if (
                type is not (TarItemType.File or TarItemType.Directory or TarItemType.SymbolicLink)
                || !IsSafeRelativePath(rel)
                || MatchesPrefix(rel, protectedKeys, false)
            )
            {
                throw DeviceSupport.InvalidState("Android tar contains an invalid entry");
            }

            TarItem clean;
            if (entry.Type == TarItemType.Link)
            {
                if (!regularFiles.TryGetValue(NormalizeEntryPath(entry.LinkPath), out var original))
                {
                    throw DeviceSupport.InvalidState("Android tar hard link must point to an earlier regular file");
                }

                clean = original with { Path = rel };
            }
            else
            {
                clean = AndroidTarEntry(rel, entry);
                if (entry.Type == TarItemType.File)
                {
                    regularFiles[rel] = clean;
                }
            }

            if (entry.Type == TarItemType.SymbolicLink)
            {
                symlinkKeys.Add(rel);
                var target = entry.LinkPath;
                var resolved = InternalSymlinkTarget(rel, target, protectedKeys, false);
                if (
                    resolved is null
                    || Encoding.UTF8.GetByteCount(rel) > ToyboxUstarMaxBytes
                    || Encoding.UTF8.GetByteCount(target) > ToyboxUstarMaxBytes
                )
                {
                    continue;
                }

                symlinkTargets[clean] = resolved;
            }

            totalBytes += clean.Size;
            if (totalBytes > StateCodec.MaxStateUncompressedBytes)
            {
                throw DeviceSupport.InvalidState("Android app data exceeds the session state limit");
            }

            cleanEntries.Add(clean);
        }

        return Task.FromResult(
            PackAndroidTar([
                .. cleanEntries.Where(entry =>
                    !symlinkTargets.TryGetValue(entry, out var target) || !MatchesPrefix(target, symlinkKeys, false)
                ),
            ])
        );
    }

    /// <summary>Validates a tar for restore on Android: no protected <c>lib</c>, ustar-sized names, writable directories. Upstream's <c>validateAndroidTar</c>.</summary>
    public static Task<byte[]> ValidateAndroidTar(byte[] tarBuffer)
    {
        if (tarBuffer.Length == 0)
        {
            return Task.FromResult<byte[]>([]);
        }

        return ValidateTarBuffer(
            tarBuffer,
            new ValidateTarOptions { ProtectedPaths = AndroidProtectedPaths, Extractor = TarExtractor.Toybox }
        );
    }
}
