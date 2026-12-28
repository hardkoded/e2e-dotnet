// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>What one <see cref="IStepCache.Read"/> found (upstream's <c>CacheReadResult</c>).</summary>
public sealed class CacheLookup
{
    public CacheEntry? Entry { get; init; }

    /// <summary><c>no-entry</c> or <c>invalid-entry</c> (an unreadable or oversized entry, or a key that is not a SHA-256 digest) when <see cref="Entry"/> is null.</summary>
    public string? Reason { get; init; }

    /// <summary>Upstream's <c>reason</c> of an invalid entry: what is wrong with it, naming the file and field. Null otherwise.</summary>
    public string? Detail { get; init; }

    /// <summary>The size of the stored entry, when it was read.</summary>
    public long? Bytes { get; init; }

    /// <summary>Set when a person changed the recording after it was written; a file store never overwrites or evicts it.</summary>
    public bool Edited { get; init; }

    /// <summary>Set when a writer lock is left on the entry's key, which blocks writes until it is removed.</summary>
    public bool Locked { get; init; }
}

/// <summary>
/// Where the replay cache keeps its entries: the file store by default, or a host's own through <c>cache.store</c> (upstream's <c>CacheStore</c>,
/// <c>cache/store.ts</c>).
/// </summary>
public interface IStepCache
{
    /// <summary>Upstream's <c>CacheStore.writable</c>: false when the store never writes or deletes. Its digest in the config is this flag.</summary>
    bool Writable { get; }

    CacheLookup Read(string key);

    /// <summary>Persists one trace, returning its size in bytes, or null when not written (upstream's <c>write</c> returns <c>{ bytes } | undefined</c>).</summary>
    int? Write(string key, CacheEntry entry);

    /// <summary>Returns when the entry is absent; throws when deletion fails, so the best-effort caller can avoid reporting a successful eviction.</summary>
    void Delete(string key);
}

/// <summary>Upstream's <c>StoredRecording</c>: one recording file of the store, and what reading it gave.</summary>
internal sealed record StoredRecording(string Name, string? KeyHash, CacheLookup Read);

/// <summary>Upstream's kinds of <c>storeFileKind</c>: the files the store writes.</summary>
internal enum FileKind
{
    Recording,
    Legacy,
    Temporary,
    Replacing,
    Backup,
}

/// <summary>
/// Upstream's <c>FileCacheStore</c>: one editable <c>*.replay.yaml</c> file per cache key in a directory, named for its test and the first
/// 16 characters of the key. A recording a person edited is replayed, and never overwritten or evicted. A writer holds a hard-link lock
/// while it replaces a file, so the directory must be on a filesystem that supports hard links. An entry over the byte cap is ignored on
/// read and not written.
/// </summary>
public sealed partial class FileStepCache : IStepCache
{
    public const int SchemaVersion = 2;

    /// <summary>Hard wire ceiling on one entry, on both the read and the write path (upstream's <c>MAX_CACHE_WIRE_BYTES</c>).</summary>
    public const int MaxCacheWireBytes = 1_048_576;

    private const string PreviousSuffix = ".previous";
    private const string ReplacingSuffix = ".replacing";
    private const UnixFileMode RecordingMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly string _directory;
    private readonly int _maxBytes;
    private readonly Lock _indexGate = new();

    // Upstream's `index`: the listing of the directory, kept while its modification time stands.
    private (DateTime Stamp, Index Listing)? _index;

    // Upstream's `StoredRecordings.listing`: key hashes by the step each entry was recorded for, read once on the first strict miss that asks.
    private Dictionary<string, List<string>>? _recordings;

    // The file operations upstream's tests intercept in `node:fs`.
    internal Func<string, IEnumerable<string>> EnumerateEntryFiles { get; set; } =
        directory => Directory.EnumerateFileSystemEntries(directory);

    internal Action<string, string> Rename { get; set; } = (source, destination) => File.Move(source, destination);

    internal Action<string, string> Link { get; set; } = CreateHardLink;

    // Runs between the size check and the content read of one file.
    internal Action<string>? SizeRead { get; set; }

    public FileStepCache(string directory)
        : this(directory, MaxCacheWireBytes, true) { }

    /// <summary>
    /// Upstream's <c>FileCacheStoreOptions</c> as arguments: <paramref name="maxBytes"/> is the entry size cap for tests (production passes
    /// the wire ceiling, which clamps it); a store that is not <paramref name="writable"/> never writes and never deletes.
    /// </summary>
    public FileStepCache(string directory, int maxBytes, bool writable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
        _maxBytes = Math.Min(maxBytes, MaxCacheWireBytes);
        Writable = writable;
    }

    /// <summary>False when the store never writes or deletes (upstream's <c>FileCacheStore.writable</c>).</summary>
    public bool Writable { get; }

    /// <summary>The directory the entry files are in, where a trace page names a step's entry.</summary>
    internal string CacheDirectory => _directory;

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*\.([a-f0-9]{16})\.replay\.yaml\z", RegexOptions.CultureInvariant)]
    private static partial Regex RecordingFile();

    [GeneratedRegex(@"^[a-f0-9]{64}\.json(?:\.[a-f0-9]{16}\.tmp)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyFile();

    [GeneratedRegex(
        @"^[a-z0-9]+(?:-[a-z0-9]+)*\.[a-f0-9]{16}\.replay\.yaml\.[a-f0-9]{16}\.tmp\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex TemporaryFile();

    [GeneratedRegex(
        @"^[a-z0-9]+(?:-[a-z0-9]+)*\.[a-f0-9]{16}\.replay\.yaml\.[a-f0-9]{16}\.bak\z",
        RegexOptions.CultureInvariant
    )]
    private static partial Regex BackupFile();

    [GeneratedRegex(@"\.[a-f0-9]{16}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionSuffix();

    /// <summary>Upstream's <c>storeFileKind</c>: what kind of store file a name is, or null for a file the store never wrote.</summary>
    internal static FileKind? StoreFileKind(string name)
    {
        if (RecordingFile().IsMatch(name))
        {
            return FileKind.Recording;
        }

        if (LegacyFile().IsMatch(name))
        {
            return FileKind.Legacy;
        }

        if (TemporaryFile().IsMatch(name))
        {
            return FileKind.Temporary;
        }

        if (BackupFile().IsMatch(name))
        {
            return FileKind.Backup;
        }

        if (IsHidden(name, ReplacingSuffix) && RecordingFile().IsMatch(name[1..^ReplacingSuffix.Length]))
        {
            return FileKind.Replacing;
        }

        if (
            IsHidden(name, PreviousSuffix)
            && RecordingFile().IsMatch(VersionSuffix().Replace(name[1..^PreviousSuffix.Length], ""))
        )
        {
            return FileKind.Temporary;
        }

        return null;
    }

    private static bool IsHidden(string name, string suffix) =>
        name.Length > suffix.Length && name[0] == '.' && name.EndsWith(suffix, StringComparison.Ordinal);

    /// <summary>Upstream's <c>lockNotice</c>.</summary>
    internal static string LockNotice(string key) =>
        "Found a writer lock ."
        + key[..Math.Min(RecordingYaml.RecordingNameHashChars, key.Length)]
        + ".lock. After all writers exit, recover any edits and remove the leftover lock to resume writes.";

    public CacheLookup Read(string key)
    {
        if (!IsKeyHash(key))
        {
            return Invalid("key hash is not a SHA-256 digest");
        }

        var index = ReadIndex();
        var head = key[..RecordingYaml.RecordingNameHashChars];
        var names = index.Files.GetValueOrDefault(head) ?? [];
        var locked = Writable && index.Locks.Contains("." + head + ".lock");
        if (names.Count > 1)
        {
            return Invalid(DuplicateReason(names));
        }

        var file = names.Count == 0 ? null : ReadRecording(names[0]);
        if (file is null)
        {
            return new CacheLookup { Reason = "no-entry", Locked = locked };
        }

        if (file.Read.Entry is not null && !string.Equals(file.KeyHash, key, StringComparison.Ordinal))
        {
            return new CacheLookup
            {
                Reason = "invalid-entry",
                Detail = file.Name + " records another key",
                Bytes = file.Read.Bytes,
            };
        }

        return new CacheLookup
        {
            Entry = file.Read.Entry,
            Reason = file.Read.Reason,
            Detail = file.Read.Detail,
            Bytes = file.Read.Bytes,
            Edited = file.Read.Edited,
            Locked = locked,
        };
    }

    /// <summary>
    /// Persists one entry, returning its size in bytes, or null when not written: the store is not writable, the entry is over the byte cap,
    /// or the recording on disk was edited by hand or is being written.
    /// </summary>
    public int? Write(string key, CacheEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!Writable || !IsKeyHash(key))
        {
            return null;
        }

        var existing = NamesFor(key);
        if (existing.Count > 1)
        {
            return null;
        }

        var name =
            existing.Count == 1
                ? existing[0]
                : RecordingYaml.RecordingSlug(entry)
                    + "."
                    + key[..RecordingYaml.RecordingNameHashChars]
                    + RecordingYaml.RecordingSuffix;
        var recorded = entry.Copy();
        recorded.CreatedAt ??= Ids.Timestamp(DateTimeOffset.UtcNow);
        var serialized = RecordingYaml.SerializeRecording(key, recorded, recorded.Instruction);
        if (serialized is null)
        {
            return null;
        }

        var bytes = Utf8.GetByteCount(serialized);
        if (bytes > _maxBytes)
        {
            return null;
        }

        Directory.CreateDirectory(_directory);
        var pending = Path.Combine(_directory, name) + "." + RandomVersion() + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = RecordingMode;
            }

            using (var stream = new FileStream(pending, options))
            {
                stream.Write(Utf8.GetBytes(serialized));
            }

            return Commit(name, key, pending, existing.Count == 0) ? bytes : null;
        }
        finally
        {
            Discard(pending);
        }
    }

    public void Delete(string key)
    {
        if (!Writable || !IsKeyHash(key))
        {
            return;
        }

        var names = NamesFor(key);
        if (names.Count > 1)
        {
            throw new IOException(
                names.Count.ToString(CultureInfo.InvariantCulture)
                    + " recordings share key "
                    + key
                    + "; none was evicted"
            );
        }

        if (names.Count == 0)
        {
            return;
        }

        if (!Commit(names[0], key, pending: null, create: false) || NamesFor(key).Count > 0)
        {
            throw new IOException(names[0] + " was edited or cannot be read, so it is kept");
        }
    }

    // Upstream's `commit`: publishes or evicts one recording under the writer lock of its key.
    private bool Commit(string name, string key, string? pending, bool create)
    {
        var file = Path.Combine(_directory, name);
        var writerLock = Path.Combine(_directory, "." + key[..RecordingYaml.RecordingNameHashChars] + ".lock");
        if (!Publish(pending ?? file, writerLock))
        {
            return pending is null ? throw new IOException(LockNotice(key)) : false;
        }

        try
        {
            if (Names().Contains("." + name + ReplacingSuffix, StringComparer.Ordinal))
            {
                return false;
            }

            return create && pending is not null ? Publish(pending, file) : Replace(name, key, pending);
        }
        finally
        {
            File.Delete(writerLock);
        }
    }

    // Upstream's `replace`: moves the recording aside, checks it is still unedited, and publishes the new one in its place.
    private bool Replace(string name, string key, string? pending)
    {
        if (!Replaceable(name, key))
        {
            return false;
        }

        var file = Path.Combine(_directory, name);
        var version = name + "." + RandomVersion();
        var recovery = Path.Combine(_directory, "." + version + PreviousSuffix);
        var conflict = version + ".bak";
        var backup = pending is null ? conflict : "." + name + ReplacingSuffix;
        var claimed = Path.Combine(_directory, backup);
        try
        {
            Rename(file, claimed);
        }
        catch (FileNotFoundException)
        {
            return pending is null;
        }

        var restore = true;
        try
        {
            if (!Replaceable(backup, key))
            {
                return false;
            }

            var published = pending is null || Publish(pending, file);
            restore = false;
            return published;
        }
        finally
        {
            if (Publish(claimed, restore ? file : recovery))
            {
                File.Delete(claimed);
            }
            else if (pending is not null)
            {
                Rename(claimed, Path.Combine(_directory, conflict));
            }
        }
    }

    // Upstream's `publish`: a hard link, which never replaces a file that is already there. False when the destination exists.
    private bool Publish(string source, string destination)
    {
        try
        {
            Link(source, destination);
            return true;
        }
        catch (HardLinkException cause) when (cause.Code == "EEXIST")
        {
            return false;
        }
        catch (HardLinkException cause)
        {
            var hint = cause.Code is "ENOTSUP" or "EOPNOTSUPP" or "EPERM"
                ? " Set E2E_CACHE_DIR to a local filesystem that supports hard links."
                : "";
            throw new IOException($"Could not create a cache hard link ({cause.Code}).{hint}", cause);
        }
    }

    private static void CreateHardLink(string source, string destination)
    {
        var linked = OperatingSystem.IsWindows()
            ? CreateHardLinkW(destination, source, IntPtr.Zero)
            : LinkFile(source, destination) == 0;
        if (linked)
        {
            return;
        }

        var error = Marshal.GetLastPInvokeError();
        var code = OperatingSystem.IsWindows()
            ? error switch
            {
                80 or 183 => "EEXIST",
                1 or 50 => "ENOTSUP",
                5 => "EPERM",
                _ => "error " + error.ToString(CultureInfo.InvariantCulture),
            }
            : error switch
            {
                17 => "EEXIST",
                1 => "EPERM",
                13 => "EACCES",
                18 => "EXDEV",
                45 or 95 => "ENOTSUP",
                _ => "errno " + error.ToString(CultureInfo.InvariantCulture),
            };
        throw new HardLinkException(code);
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int LinkFile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string existing,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string created
    );

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string created, string existing, IntPtr securityAttributes);

    private Index ReadIndex()
    {
        if (!Directory.Exists(_directory))
        {
            return new Index(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        }

        // A directory changed within the last second may change again under the same modification time.
        var modified = Directory.GetLastWriteTimeUtc(_directory);
        DateTime? stamp = DateTime.UtcNow - modified > TimeSpan.FromSeconds(1) ? modified : null;
        lock (_indexGate)
        {
            if (stamp is { } unchanged && _index is { } cached && cached.Stamp == unchanged)
            {
                return cached.Listing;
            }

            var index = new Index(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
            foreach (var name in ActiveNames(Names()))
            {
                if (name.EndsWith(".lock", StringComparison.Ordinal))
                {
                    index.Locks.Add(name);
                }

                if (RecordingFile().Match(name) is not { Success: true } match)
                {
                    continue;
                }

                if (!index.Files.TryGetValue(match.Groups[1].Value, out var matches))
                {
                    index.Files[match.Groups[1].Value] = matches = [];
                }

                matches.Add(name);
            }

            if (stamp is { } kept)
            {
                _index = (kept, index);
            }

            return index;
        }
    }

    // A recording a writer moved aside still counts under its own name.
    private static IEnumerable<string> ActiveNames(IEnumerable<string> names) =>
        names
            .Select(name => IsHidden(name, ReplacingSuffix) ? name[1..^ReplacingSuffix.Length] : name)
            .Distinct(StringComparer.Ordinal);

    private List<string> Names()
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(_directory).Select(path => Path.GetFileName(path))];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    private List<string> NamesFor(string key)
    {
        var head = key[..RecordingYaml.RecordingNameHashChars];
        return
        [
            .. ActiveNames(Names())
                .Where(name => RecordingFile().Match(name) is { Success: true } match && match.Groups[1].Value == head)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Upstream's <c>recordings</c>: every recording of the store, sorted by file name.</summary>
    internal List<StoredRecording> Recordings()
    {
        var recordings = new List<StoredRecording>();
        foreach (var names in ReadIndex().Files.Values)
        {
            if (names.Count > 1)
            {
                var reason = DuplicateReason(names);
                recordings.AddRange(names.Select(name => new StoredRecording(name, null, Invalid(reason))));
                continue;
            }

            if (ReadRecording(names[0]) is { } recording)
            {
                recordings.Add(recording);
            }
        }

        return [.. recordings.OrderBy(recording => recording.Name, StringComparer.Ordinal)];
    }

    private StoredRecording? ReadRecording(string name)
    {
        var loaded = Load(name) ?? Load("." + name + ReplacingSuffix) ?? Load(name);
        if (loaded is null)
        {
            return null;
        }

        var (filename, text, reason, bytes) = loaded;
        if (text is null)
        {
            return new StoredRecording(filename, null, Invalid(reason!, bytes));
        }

        var parsed = RecordingYaml.ParseRecording(text);
        if (parsed.Reason is { } problem)
        {
            return new StoredRecording(filename, null, Invalid(filename + ": " + problem, bytes, edited: true));
        }

        var head = RecordingFile().Match(name).Groups[1].Value;
        var key =
            parsed.KeyHash is { } stored && IsKeyHash(stored) && stored.StartsWith(head, StringComparison.Ordinal)
                ? stored
                : null;
        var (entry, field) = RecordingYaml.ReadEntry(parsed);
        if (key is null || entry is null)
        {
            return new StoredRecording(
                filename,
                key,
                Invalid(
                    filename + ": invalid " + (key is null ? "metadata.key" : field ?? "metadata.context"),
                    bytes,
                    parsed.Edited
                )
            );
        }

        return new StoredRecording(
            filename,
            key,
            new CacheLookup
            {
                Entry = entry,
                Bytes = bytes,
                Edited = parsed.Edited,
            }
        );
    }

    private bool Replaceable(string name, string key)
    {
        if (Load(name) is not { Text: { } text })
        {
            return false;
        }

        var parsed = RecordingYaml.ParseRecording(text);
        return parsed.Reason is null && !parsed.Edited && string.Equals(parsed.KeyHash, key, StringComparison.Ordinal);
    }

    private sealed record Loaded(string Name, string? Text, string? Reason, long? Bytes);

    // Upstream's `load`: null when the file is absent. The size is read from the handle the content is read from.
    private Loaded? Load(string name)
    {
        var path = Path.Combine(_directory, name);
        long? bytes = null;
        try
        {
            using var file = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            bytes = file.Length;
            SizeRead?.Invoke(path);
            if (bytes > _maxBytes)
            {
                return new Loaded(
                    name,
                    null,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{name} is {bytes} bytes, over the {_maxBytes}-byte limit"
                    ),
                    bytes
                );
            }

            using var reader = new StreamReader(file, Utf8);
            return new Loaded(name, reader.ReadToEnd(), null, bytes);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Loaded(name, null, name + " is unreadable: " + ex.Message, bytes);
        }
    }

    /// <summary>
    /// The key of an entry recorded for the same step as <paramref name="step"/> under a key other
    /// than <paramref name="key"/>, with that entry, or null (upstream's <c>StoredRecordings.underAnotherKey</c>, <c>cache/rekeyed.ts</c>).
    /// Strict mode uses it to tell a step whose key changed under its recording from a step that was never recorded.
    /// <paramref name="unlisted"/> is true when the cache directory could not be listed, so nothing says whether the step was ever recorded
    /// (upstream's <c>'unlisted'</c>).
    /// </summary>
    internal (string Key, CacheEntry Entry)? UnderAnotherKey(string key, CacheEntry step, out bool unlisted)
    {
        unlisted = false;
        var stepKey = Identity.CallDigest(step);
        if (stepKey is null)
        {
            return null;
        }

        try
        {
            _recordings ??= ListRecordings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unlisted = true;
            return null;
        }

        foreach (var candidate in _recordings.GetValueOrDefault(stepKey) ?? [])
        {
            // Listed once: an entry evicted since is no evidence.
            if (!string.Equals(candidate, key, StringComparison.Ordinal) && TryRead(candidate) is { } recorded)
            {
                return (candidate, recorded);
            }
        }

        return null;
    }

    private Dictionary<string, List<string>> ListRecordings()
    {
        var recordings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!Directory.Exists(_directory))
        {
            return recordings;
        }

        // Lists the directory first, so a listing that fails says so instead of reading as an empty store.
        _ = EnumerateEntryFiles(_directory).Count();
        foreach (var recording in Recordings())
        {
            // An entry with no actions, a truncated one, and an assertion recording never replay as an act under any key, so none is ever
            // the reason a step is stale.
            var entry = recording.Read.Entry;
            var stepKey = entry is { Actions.Count: > 0, Truncated: not true, AssertionDigest: null }
                ? Identity.CallDigest(entry)
                : null;
            if (recording.KeyHash is { } key && stepKey is not null)
            {
                if (!recordings.TryGetValue(stepKey, out var keys))
                {
                    recordings[stepKey] = keys = [];
                }

                keys.Add(key);
            }
        }

        return recordings;
    }

    // An entry that vanished or cannot be read since the listing is no evidence either way.
    private CacheEntry? TryRead(string key)
    {
        try
        {
            return Read(key).Entry;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static CacheLookup Invalid(string detail, long? bytes = null, bool edited = false) =>
        new()
        {
            Reason = "invalid-entry",
            Detail = detail,
            Bytes = bytes,
            Edited = edited,
        };

    private static string DuplicateReason(IReadOnlyList<string> names) =>
        names.Count.ToString(CultureInfo.InvariantCulture) + " recordings share this key: " + string.Join(", ", names);

    private static string RandomVersion() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));

    [SlopwatchSuppress("SW003", "The temporary file is a leftover that e2e cache clear removes")]
    private static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort, as upstream's unlink.
        }
    }

    // Upstream's KEY_HASH: a bare lowercase SHA-256 digest, so a key cannot traverse out of the directory.
    private static bool IsKeyHash(string key) =>
        key.Length == 64 && key.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    private sealed record Index(Dictionary<string, List<string>> Files, HashSet<string> Locks);
}

/// <summary>The errno of a failed hard link, as Node names it (.NET-only: .NET has no hard link API).</summary>
internal sealed class HardLinkException(string code) : IOException("link failed: " + code)
{
    public string Code { get; } = code;
}
