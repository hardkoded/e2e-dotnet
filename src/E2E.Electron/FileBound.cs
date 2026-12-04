// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>What is known of where the app's files are. Upstream's <c>AppFiles</c>.</summary>
/// <param name="Reported"><c>app.getAppPath()</c>, when the main process answered: the app's directory, or its <c>.asar</c> archive.</param>
/// <param name="Declared">The target's <c>app.appPath</c>, resolved: a directory or the main script.</param>
/// <param name="FirstDocument">The first document the app showed.</param>
/// <param name="ProjectRoot">The project's root: a main script's package is looked for no higher.</param>
internal sealed record AppFiles(string? Reported, string? Declared, string FirstDocument, string ProjectRoot);

/// <summary>
/// The bound on local files: an Electron app loads its own <c>file:</c> pages, and a link or a script in one can take a window to any file
/// the user can read. A window that left the app's own directory is not observed, traced, or captured. Port of upstream's
/// <c>file-bound.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class FileBound
{
    [GeneratedRegex(@"\.asar\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex Asar();

    [GeneratedRegex(
        @"^(.*?\.asar)(?:[\\/]|\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline,
        2000
    )]
    private static partial Regex ArchiveOf();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex HasScheme();

    /// <summary>
    /// The directory the app's own pages are in, or null when nothing says: for a declared main script, the package it belongs to; else what the
    /// main process reports, else the declared app path, else the archive or directory of the first local page the app showed. Upstream's
    /// <c>appDirectory</c>.
    /// </summary>
    public static string? AppDirectory(AppFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var (reported, declared, firstDocument, projectRoot) = files;

        // Electron reports a main script's own directory, and a build can put the pages beside it (`out/main/index.js` and `out/renderer/`): the
        // app is the package the script is in, as it is for an app path that names the directory. An `.asar` archive is a file too, and the app
        // itself, as Electron reports it: its bound is the archive.
        if (declared is not null && !Asar().IsMatch(declared) && File.Exists(declared))
        {
            return Canonical(PackageOf(declared, projectRoot) ?? Path.GetDirectoryName(declared)!);
        }

        if (!string.IsNullOrEmpty(reported))
        {
            return Canonical(reported);
        }

        if (declared is not null)
        {
            return Canonical(Directory.Exists(declared) ? declared : Path.GetDirectoryName(declared)!);
        }

        var file = LocalFile(firstDocument);
        if (file is null)
        {
            return null;
        }

        var archive = ArchiveOf().Match(file);
        return Canonical(archive.Success ? archive.Groups[1].Value : Path.GetDirectoryName(file)!);
    }

    /// <summary>
    /// Why a window at <paramref name="location"/> is not one to observe or capture, or null when it is: a <c>file:</c> location outside the
    /// app's directory. With no directory known, every <c>file:</c> location is outside: the rule fails closed. Any other location passes.
    /// Upstream's <c>outsideApp</c>.
    /// </summary>
    public static string? OutsideApp(string location, string? directory)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!HasScheme().IsMatch(location) || !Uri.TryCreate(location, UriKind.Absolute, out var url) || !url.IsFile)
        {
            return null;
        }

        var file = LocalFile(location);
        var shown = $"file://{url.AbsolutePath}";
        if (file is null || directory is null)
        {
            return $"the window shows a local file, {shown}, and the app's own directory is not known, so it is not read";
        }

        var relative = Path.GetRelativePath(directory, Canonical(file));
        var inside =
            relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
        return inside
            ? null
            : $"the window left the app's directory for {shown}, a local file outside it, so it is not read";
    }

    /// <summary>
    /// The nearest directory above <paramref name="file"/>, up to the project's root, with a <c>package.json</c> that names a package, or null
    /// when none has one: a manifest above the project (a home directory's, a monorepo's) is no package of this app's. A manifest that only sets
    /// the module type (<c>{"type":"commonjs"}</c>, which build tools write into their output) marks how Node loads the files there, not a
    /// package of its own. Upstream's <c>packageOf</c>.
    /// </summary>
    private static string? PackageOf(string file, string projectRoot)
    {
        var top = Path.GetFullPath(projectRoot);
        for (
            var directory = Path.GetDirectoryName(Path.GetFullPath(file));
            ;
            directory = Path.GetDirectoryName(directory)
        )
        {
            if (directory is null)
            {
                return null;
            }

            var relative = Path.GetRelativePath(top, directory);
            if (
                relative == ".."
                || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || Path.IsPathRooted(relative)
            )
            {
                return null;
            }

            var manifest = Path.Combine(directory, "package.json");
            if (File.Exists(manifest) && !OnlyModuleType(manifest))
            {
                return directory;
            }

            if (relative == ".")
            {
                return null;
            }
        }
    }

    private static bool OnlyModuleType(string manifest)
    {
        try
        {
            using var parsed = JsonDocument.Parse(File.ReadAllText(manifest));
            return parsed.RootElement.ValueKind == JsonValueKind.Object
                && string.Join(',', parsed.RootElement.EnumerateObject().Select(property => property.Name)) == "type";
        }
        catch (Exception cause) when (cause is JsonException or IOException or UnauthorizedAccessException)
        {
            // A manifest that cannot be read is no proof the package is elsewhere: the nearer directory is the narrower bound.
            return false;
        }
    }

    private static string? LocalFile(string location)
    {
        try
        {
            return
                HasScheme().IsMatch(location)
                && Uri.TryCreate(location, UriKind.Absolute, out var url)
                && url.IsFile
                && url.Host.Length == 0
                ? url.LocalPath
                : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A path with its links resolved, as far as it exists: a page inside an <c>.asar</c> archive is no file on disk. Upstream's <c>canonical</c>.</summary>
    private static string Canonical(string file)
    {
        var rest = new List<string>();
        var at = Path.GetFullPath(file);
        while (true)
        {
            var real = RealPath(at);
            if (real is not null)
            {
                return rest.Count == 0 ? real : Path.Combine([real, .. rest]);
            }

            var parent = Path.GetDirectoryName(at);
            if (parent is null)
            {
                return Path.GetFullPath(file);
            }

            rest.Insert(0, Path.GetFileName(at));
            at = parent;
        }
    }

    /// <summary>Node's <c>realpathSync</c>: every link on the way resolved, or null when the path does not exist.</summary>
    private static string? RealPath(string path)
    {
        var root = Path.GetPathRoot(path)!;
        var current = root;
        var pending = new Stack<string>(
            path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Reverse()
        );
        var links = 0;
        while (pending.Count > 0)
        {
            var next = Path.Combine(current, pending.Pop());
            FileSystemInfo info = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            if (info.LinkTarget is null)
            {
                if (!info.Exists)
                {
                    return null;
                }

                current = next;
                continue;
            }

            if (++links > 40)
            {
                return null;
            }

            var target = Path.GetFullPath(info.LinkTarget, current);
            var targetRoot = Path.GetPathRoot(target)!;
            current = targetRoot;
            foreach (
                var segment in target[targetRoot.Length..]
                    .Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
                    .Reverse()
            )
            {
                pending.Push(segment);
            }
        }

        return current;
    }
}
