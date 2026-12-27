// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Cli.Report;

namespace E2E.Cli;

/// <summary>
/// Upstream's <c>cli/cache.ts</c>, <c>e2e cache</c>: what is in the replay cache, and how to get rid of it. The store is a directory of
/// <c>*.replay.yaml</c> recordings: <c>ls</c> prints each one (the test, the target, its age, how many steps it would replay, and its
/// file), <c>stats</c> sizes the store, and <c>clear</c> empties it.
/// Every command works on files only. The port's config file cannot name a <c>cache.store</c>, so upstream's refusal of a custom store has
/// nothing to refuse here.
/// </summary>
internal static partial class CacheCommand
{
    private const string Subcommands = "ls, clear, stats";

    /// <summary>Upstream's <c>CACHE_DIR_DESCRIPTION</c>: the <c>--cache-dir</c> help line. The port has no <c>e2e run</c> to share it with.</summary>
    internal const string CacheDirDescription =
        "replay cache directory, relative to the project root (default: E2E_CACHE_DIR, else cache.dir in the config, else .e2e/cache)";

    private const string Usage = $"""
        Usage: e2e cache <ls|clear|stats> [options]

        Read the replay cache the runs write, under .e2e/cache by default: what a committed cache holds, how much room it takes, and how to empty it. Reads the same config as e2e explore, so --cache-dir, E2E_CACHE_DIR, cache.dir, and --config decide which store is meant.

        Commands:
          ls      list the cached recordings: one row per recording with the test and target it was recorded for, its age, how many steps a replay would run, and its .replay.yaml file, marked (edited) when changed by hand
          clear   delete every cached recording (including hand edits), interrupted replacements, and JSON entries from earlier releases; recovery backups and unrelated files stay in the directory
          stats   print the cache directory, the count and size of readable recordings, and counts of edited or unreadable recordings, legacy entries, and recovery backups

        Options:
          --config <path>      config file (default: the nearest e2e.config.json)
          --cache-dir <dir>    {CacheDirDescription}

        Examples:
          e2e cache ls
          e2e cache stats
          e2e cache clear
        """;

    /// <summary>A writer lock of the store, left by a writer that did not finish.</summary>
    [GeneratedRegex(@"^\.[a-f0-9]{16}\.lock\z", RegexOptions.CultureInvariant)]
    private static partial Regex WriterLock();

    /// <summary>
    /// Runs one <c>e2e cache</c> command against the configured store directory (upstream's <c>cache</c>). Returns the process exit code: 2 for a file <c>clear</c> could not delete or a
    /// config or filesystem error, 0 otherwise, since an empty or absent cache is a fact, not a failure. <paramref name="cwd"/> and
    /// <paramref name="env"/> are the process's by default. <paramref name="delete"/> is <see cref="File.Delete"/> by default (a test seam).
    /// </summary>
    public static int Run(
        IEnumerable<string> args,
        TextWriter stdout,
        TextWriter stderr,
        bool interactive,
        string? cwd = null,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string>? delete = null
    )
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);
        var parsed = Parse(args);
        if (parsed.Help)
        {
            stdout.WriteLine(Usage);
            return 0;
        }

        if (parsed.Error is not null)
        {
            stderr.WriteLine("error: " + parsed.Error);
            return 2;
        }

        string directory;
        try
        {
            directory = ResolveCacheDirectory(parsed, Path.GetFullPath(cwd ?? Directory.GetCurrentDirectory()), env);
        }
        catch (Exception ex)
        {
            stderr.WriteLine(ex.Message);
            return 2;
        }

        try
        {
            var contents = ReadContents(directory, stderr);
            return parsed.Command switch
            {
                "ls" => List(
                    contents,
                    stdout,
                    stderr,
                    new Colors(
                        interactive
                            && string.IsNullOrEmpty(
                                env is null
                                    ? Environment.GetEnvironmentVariable("NO_COLOR")
                                    : env.GetValueOrDefault("NO_COLOR")
                            )
                    )
                ),
                "stats" => Stats(contents, stdout, stderr),
                _ => Clear(contents, stdout, stderr, delete ?? File.Delete),
            };
        }
        catch (Exception ex)
        {
            stderr.WriteLine("replay cache at " + directory + " could not be read: " + ex.Message);
            return 2;
        }
    }

    /// <summary>
    /// The store directory from the project's resolved config, so <c>--cache-dir</c>, <c>E2E_CACHE_DIR</c>, <c>cache.dir</c>, and <c>--config</c>
    /// mean here what they mean to a run (upstream's <c>resolveCacheDirectory</c>).
    /// </summary>
    private static string ResolveCacheDirectory(CacheArgs args, string cwd, IReadOnlyDictionary<string, string?>? env)
    {
        string path;
        if (args.Config is not null)
        {
            var absolute = Path.GetFullPath(args.Config, cwd);
            path = File.Exists(absolute)
                ? absolute
                : throw E2EConfig.ExplicitConfigNotFound(cwd, args.Config, absolute);
        }
        else
        {
            path = E2EConfig.Find(cwd)
                ?? throw new ConfigurationException(
                    "CONFIG_NOT_FOUND",
                    "no " + E2EConfig.FileName + " found from " + cwd + " upward; create one"
                );
        }

        Func<string, string?> environment = env is null
            ? Environment.GetEnvironmentVariable
            : name => env.GetValueOrDefault(name);
        var config = E2EConfig.Load(path, environment, new CliOverrides { CacheDir = args.CacheDir });
        return Path.GetFullPath(config.Cache.Directory);
    }

    /// <summary>
    /// Every file in the store directory, classified (upstream's <c>readContents</c>). Reads go through the store itself, so a file this CLI calls an
    /// entry is exactly one a run would replay: an oversized or unparseable recording is unreadable here and a miss there. A directory that does
    /// not exist is an empty store.
    /// </summary>
    private static CacheContents ReadContents(string directory, TextWriter stderr)
    {
        var store = new FileStepCache(directory, FileStepCache.MaxCacheWireBytes, writable: false);
        var contents = new CacheContents(directory, [], [], [], [], [], [], []);
        if (!Directory.Exists(directory))
        {
            return contents;
        }

        foreach (
            var name in Directory
                .EnumerateFileSystemEntries(directory)
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal)
        )
        {
            switch (FileStepCache.StoreFileKind(name))
            {
                case null when WriterLock().IsMatch(name):
                    stderr.WriteLine(
                        $"Cache writer lock {name} in {directory} blocks writes for this key. Remove it only after all writers exit."
                    );
                    break;
                case null:
                    contents.Foreign.Add(name);
                    break;
                case FileKind.Backup:
                    contents.Backups.Add(name);
                    break;
                case var kind:
                    contents.Removable.Add(name);
                    if (kind == FileKind.Legacy)
                    {
                        contents.Legacy.Add(name);
                    }
                    else if (kind == FileKind.Replacing)
                    {
                        contents.Replacing.Add(name);
                    }

                    break;
            }
        }

        foreach (var recording in store.Recordings())
        {
            if (recording.Read.Entry is not { } entry)
            {
                contents.Unreadable.Add(recording.Read.Detail!);
                continue;
            }

            contents.Entries.Add(
                new CacheEntrySummary(
                    recording.Name,
                    recording.Read.Bytes ?? 0,
                    entry.CreatedAt ?? "",
                    entry.Actions.Count,
                    entry.Truncated == true,
                    recording.Read.Edited,
                    RecordingYaml.RecordingTitle(entry),
                    entry.TargetId
                )
            );
        }

        return contents;
    }

    /// <summary>Prints one row per recording, sorted by test, so a reviewer reads a committed cache test by test.</summary>
    private static int List(CacheContents contents, TextWriter stdout, TextWriter stderr, Colors colors)
    {
        if (contents.Entries.Count == 0)
        {
            stdout.WriteLine("no replay cache entries in " + contents.Directory);
            WarnAboutSkipped(contents, stderr);
            return 0;
        }

        var now = DateTimeOffset.UtcNow;
        var rows = contents
            .Entries.OrderBy(entry => entry.TestId ?? "", StringComparer.InvariantCulture)
            .ThenBy(entry => entry.TargetId ?? "", StringComparer.InvariantCulture)
            .ThenBy(entry => entry.CreatedAt, StringComparer.Ordinal)
            .Select(entry =>
                new[]
                {
                    entry.TestId ?? "-",
                    entry.TargetId ?? "-",
                    FormatAge(entry.CreatedAt, now),
                    entry.Actions.ToString(CultureInfo.InvariantCulture) + (entry.Truncated ? " (truncated)" : ""),
                    entry.Name + (entry.Edited ? " (edited)" : ""),
                }
            )
            .ToList();
        string[] header = ["TEST", "TARGET", "AGE", "STEPS", "FILE"];
        var widths = header
            .Select(
                (title, column) =>
                    Math.Max(Format.VisibleWidth(title), rows.Max(row => Format.VisibleWidth(row[column])))
            )
            .ToArray();
        string Line(string[] cells) =>
            string.Join(
                    "  ",
                    cells.Select(
                        (cell, column) =>
                            column == cells.Length - 1
                                ? cell
                                : cell + new string(' ', widths[column] - Format.VisibleWidth(cell))
                    )
                )
                .TrimEnd();
        stdout.WriteLine(colors.Bold(Line(header)));
        foreach (var row in rows)
        {
            stdout.WriteLine(Line(row));
        }

        WarnAboutSkipped(contents, stderr);
        return 0;
    }

    /// <summary>Prints the store's size: where it is, how many recordings, how many bytes.</summary>
    private static int Stats(CacheContents contents, TextWriter stdout, TextWriter stderr)
    {
        var bytes = contents.Entries.Sum(entry => entry.Bytes);
        var rows = new List<(string Label, string Value)>
        {
            ("directory", contents.Directory),
            ("entries", contents.Entries.Count.ToString(CultureInfo.InvariantCulture)),
            ("size", FormatBytes.Format(bytes)),
        };
        void Count(string label, int count)
        {
            if (count > 0)
            {
                rows.Add((label, count.ToString(CultureInfo.InvariantCulture)));
            }
        }

        Count("edited", contents.Entries.Count(entry => entry.Edited));
        Count("unreadable", contents.Unreadable.Count);
        Count("legacy", contents.Legacy.Count);
        Count("backups", contents.Backups.Count);
        var width = rows.Max(row => row.Label.Length);
        foreach (var (label, value) in rows)
        {
            stdout.WriteLine(label.PadRight(width) + "  " + value);
        }

        WarnAboutSkipped(contents, stderr);
        return 0;
    }

    /// <summary>
    /// Deletes the store's own files and the directory when nothing else is left in it. Recovery backups and files the store never wrote stay:
    /// <c>cache.dir</c> can point anywhere, and a mistyped one must not take a project's files with it. A file that cannot be deleted is left
    /// in place and named, the rest still go, and the exit code is 2.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "A file already gone is cleared, and a directory that stays non-empty is left in place, as upstream does"
    )]
    private static int Clear(CacheContents contents, TextWriter stdout, TextWriter stderr, Action<string> delete)
    {
        var removed = new HashSet<string>(StringComparer.Ordinal);
        var kept = new List<string>();
        foreach (var name in contents.Removable)
        {
            try
            {
                delete(Path.Combine(contents.Directory, name));
                removed.Add(name);
            }
            catch (DirectoryNotFoundException)
            {
                // Already gone, as upstream's ENOENT.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                kept.Add($"{name} ({(ex is UnauthorizedAccessException ? "EACCES" : ex.Message)})");
            }
        }

        if (kept.Count == 0 && contents.Foreign.Count == 0 && contents.Backups.Count == 0)
        {
            try
            {
                Directory.Delete(contents.Directory);
            }
            catch (Exception)
            {
                // Not empty, or already gone.
            }
        }

        var edited = contents.Entries.Count(entry => entry.Edited && removed.Contains(entry.Name));
        stdout.WriteLine(
            removed.Count == 0 && kept.Count == 0
                ? "no replay cache entries to clear in " + contents.Directory
                : "cleared "
                    + removed.Count.ToString(CultureInfo.InvariantCulture)
                    + " file(s)"
                    + (edited > 0 ? $", {edited.ToString(CultureInfo.InvariantCulture)} of them edited by hand," : "")
                    + " from "
                    + contents.Directory
        );
        if (kept.Count > 0)
        {
            stderr.WriteLine(
                $"{kept.Count} file(s) in {contents.Directory} could not be deleted and were left in place: {string.Join(", ", kept)}"
            );
        }

        WarnAboutForeign(contents, stderr);
        WarnAboutBackups(contents, stderr);
        return kept.Count > 0 ? 2 : 0;
    }

    /// <summary>Names what was left alone, so a surprising count has an explanation.</summary>
    private static void WarnAboutSkipped(CacheContents contents, TextWriter stderr)
    {
        if (contents.Unreadable.Count > 0)
        {
            stderr.WriteLine(
                $"{contents.Unreadable.Count} recording(s) in {contents.Directory} cannot be replayed. Fix or delete the affected files."
            );
            foreach (var reason in contents.Unreadable)
            {
                stderr.WriteLine("  " + reason);
            }
        }

        if (contents.Legacy.Count > 0)
        {
            stderr.WriteLine(
                $"{contents.Legacy.Count} JSON entr{(contents.Legacy.Count == 1 ? "y" : "ies")} in {contents.Directory} came from an earlier release and no longer replay. Record those steps again and remove only the old JSON files"
            );
        }

        if (contents.Replacing.Count > 0)
        {
            stderr.WriteLine(
                $"Interrupted replacements in {contents.Directory} can block writes: {string.Join(", ", contents.Replacing)}. After all writers exit, recover any edits and remove the leftover .replacing files to resume writes."
            );
        }

        WarnAboutForeign(contents, stderr);
        WarnAboutBackups(contents, stderr);
    }

    private static void WarnAboutBackups(CacheContents contents, TextWriter stderr)
    {
        if (contents.Backups.Count > 0)
        {
            stderr.WriteLine(
                $"Recovery backups in {contents.Directory} were left in place: {string.Join(", ", contents.Backups)}. Review or recover their recording data, then delete the .bak files manually."
            );
        }
    }

    private static void WarnAboutForeign(CacheContents contents, TextWriter stderr)
    {
        if (contents.Foreign.Count > 0)
        {
            stderr.WriteLine(
                $"{contents.Foreign.Count} file(s) in {contents.Directory} are not cache files and were left alone: {string.Join(", ", contents.Foreign)}"
            );
        }
    }

    /// <summary>Coarse age of one entry: the unit a reviewer cares about, nothing finer.</summary>
    private static string FormatAge(string createdAt, DateTimeOffset now)
    {
        if (
            !DateTimeOffset.TryParse(
                createdAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var recorded
            )
        )
        {
            return "-";
        }

        var elapsed = now - recorded;
        // A future timestamp is a clock difference between two machines, not an age.
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return elapsed < TimeSpan.Zero ? "0m" : "<1m";
        }

        var minutes = (long)elapsed.TotalMinutes;
        if (minutes < 60)
        {
            return minutes.ToString(CultureInfo.InvariantCulture) + "m";
        }

        var hours = minutes / 60;
        return hours < 24
            ? hours.ToString(CultureInfo.InvariantCulture) + "h"
            : (hours / 24).ToString(CultureInfo.InvariantCulture) + "d";
    }

    private static CacheArgs Parse(IEnumerable<string> args)
    {
        string? command = null;
        string? config = null;
        string? cacheDir = null;
        var list = args.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var arg = list[i];
            var eq = arg.StartsWith("--", StringComparison.Ordinal) ? arg.IndexOf('=', StringComparison.Ordinal) : -1;
            var name = eq >= 0 ? arg[..eq] : arg;
            switch (name)
            {
                case "-h" or "--help":
                    return new CacheArgs { Help = true };
                case "--config" or "--cache-dir":
                    string value;
                    if (eq >= 0)
                    {
                        value = arg[(eq + 1)..];
                    }
                    else if (i + 1 < list.Count)
                    {
                        value = list[++i];
                    }
                    else
                    {
                        return new CacheArgs
                        {
                            Error =
                                "option '" + name + (name == "--config" ? " <path>" : " <dir>") + "' argument missing",
                        };
                    }

                    if (name == "--config")
                    {
                        config = value;
                    }
                    else
                    {
                        cacheDir = value;
                    }

                    break;
                default:
                    if (arg.StartsWith('-') && arg.Length > 1)
                    {
                        return new CacheArgs { Error = "unknown option '" + arg + "'" };
                    }

                    if (command is not null)
                    {
                        return new CacheArgs
                        {
                            Error = "too many arguments for '" + command + "'. Expected 0 arguments but got 1.",
                        };
                    }

                    if (arg is not ("ls" or "clear" or "stats"))
                    {
                        return new CacheArgs
                        {
                            Error = "unknown command '" + arg + "' (expected one of " + Subcommands + ")",
                        };
                    }

                    command = arg;
                    break;
            }
        }

        return command is null
            ? new CacheArgs { Help = true }
            : new CacheArgs
            {
                Command = command,
                Config = config,
                CacheDir = cacheDir,
            };
    }

    private sealed class CacheArgs
    {
        public bool Help { get; init; }

        public string? Error { get; init; }

        public string Command { get; init; } = "";

        public string? Config { get; init; }

        public string? CacheDir { get; init; }
    }

    /// <summary>One entry as <c>ls</c> prints it (upstream's <c>CacheEntrySummary</c>).</summary>
    private sealed record CacheEntrySummary(
        string Name,
        long Bytes,
        string CreatedAt,
        int Actions,
        bool Truncated,
        bool Edited,
        string? TestId,
        string? TargetId
    );

    private sealed record CacheContents(
        string Directory,
        List<CacheEntrySummary> Entries,
        List<string> Unreadable,
        List<string> Legacy,
        List<string> Backups,
        List<string> Replacing,
        List<string> Foreign,
        List<string> Removable
    );
}
