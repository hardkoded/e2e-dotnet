// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>Upstream's <c>internal/paths.ts</c>. <see cref="PortableAppPath"/> is what an engine names an app by.</summary>
public static class Paths
{
    /// <summary>
    /// Normalizes a declared build path for the app's identity (upstream's <c>portableAppPath</c>). A path inside the project, relative or
    /// absolute, becomes relative to <paramref name="projectRoot"/>, so checkouts in different directories agree. A path outside the project
    /// stays as declared. Symbolic links count only when the path is outside as written. Without a project root the path is only normalized.
    /// </summary>
    public static string PortableAppPath(string appPath, string? projectRoot)
    {
        ArgumentNullException.ThrowIfNull(appPath);
        string? relative = null;
        if (!string.IsNullOrEmpty(projectRoot))
        {
            var root = Path.GetFullPath(projectRoot);
            var resolved = Path.GetFullPath(appPath, root);
            relative = RelativeWithin(root, resolved) ?? RelativeWithin(Urls.RealPath(root), Urls.RealPath(resolved));
        }

        var posix = (relative ?? appPath).Replace('\\', '/');
        var normalized = NormalizePosixPath(posix) is { Length: > 0 } collapsed ? collapsed : ".";
        return posix.Length > 2 && posix.StartsWith("//", StringComparison.Ordinal) && posix[2] != '/'
            ? "/" + normalized
            : normalized;
    }

    private static string? RelativeWithin(string directory, string target)
    {
        var relative = Path.GetRelativePath(directory, target);
        if (relative == ".")
        {
            return "";
        }

        return
            Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? null
            : relative;
    }

    /// <summary>Collapses <c>.</c> and empty segments and resolves <c>..</c>, like <c>path.posix.normalize</c>.</summary>
    private static string NormalizePosixPath(string posix)
    {
        var stack = new List<string>();
        foreach (var segment in posix.Split('/'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (stack.Count > 0 && stack[^1] != "..")
                {
                    stack.RemoveAt(stack.Count - 1);
                }
                else
                {
                    stack.Add("..");
                }
            }
            else
            {
                stack.Add(segment);
            }
        }

        var normalized = string.Join('/', stack);
        if (posix.StartsWith('/'))
        {
            normalized = "/" + normalized;
        }

        if (normalized.Length > 1 && normalized.EndsWith("/"))
        {
            normalized = normalized.TrimEnd('/');
        }

        return normalized;
    }

    private const int MaxLinkHops = 40;

    /// <summary>
    /// <paramref name="target"/> as the filesystem spells it, the way git and the current directory report a directory (upstream's
    /// <c>onDiskPath</c>): symlinks resolved and, on a case-insensitive filesystem, each name in its on-disk case, with a short
    /// Windows name read as the long one. A part that does not exist is kept as typed.
    /// </summary>
    internal static string OnDiskPath(string target) => OnDiskPath(target, 0);

    /// <summary>
    /// <paramref name="target"/> relative to the project root once both are resolved through the filesystem, or null when it is not strictly
    /// below the root (upstream's <c>relativeToProjectRoot</c>): an in-project symlink pointing outside is refused, a symlinked project root
    /// still counts as the root, and a name that merely starts with <c>..</c> is an ordinary entry.
    /// </summary>
    internal static string? RelativeToProjectRoot(string projectRoot, string target)
    {
        var relative = Path.GetRelativePath(OnDiskPath(projectRoot), OnDiskPath(target));
        return StrictlyRelative(relative);
    }

    /// <summary>
    /// Where <paramref name="target"/>, a path a model named, lands below the project root, both read as the filesystem spells them
    /// (<see cref="OnDiskPath(string)"/>), so the names judged are the names on disk (upstream's <c>projectEntry</c>): <see cref="ProjectEntryKind.Outside"/>
    /// when it leaves the root, <see cref="ProjectEntryKind.Hidden"/> when a segment below the root starts with a dot, and
    /// <see cref="ProjectEntryKind.Unresolvable"/> when the filesystem cannot say where it leads (a symlink loop, a chain past the
    /// hop limit, a link the OS would refuse to follow, a directory the process cannot search, a malformed name). The upload and MCP
    /// screenshot policies share it.
    /// </summary>
    internal static ProjectEntry ProjectEntry(string projectRoot, string target)
    {
        var root = OnDiskPath(projectRoot);
        var resolved = StrictRealPath(target);
        if (resolved is null)
        {
            return new ProjectEntry(ProjectEntryKind.Unresolvable, "", "");
        }

        var onDisk = OnDiskPath(resolved);
        var relative = StrictlyRelative(Path.GetRelativePath(root, onDisk));
        if (relative is null)
        {
            return new ProjectEntry(ProjectEntryKind.Outside, onDisk, "");
        }

        return relative
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => segment.StartsWith('.'))
            ? new ProjectEntry(ProjectEntryKind.Hidden, onDisk, relative)
            : new ProjectEntry(ProjectEntryKind.Inside, onDisk, relative);
    }

    /// <summary>
    /// <paramref name="relative"/> joined onto <paramref name="directory"/> when it names a path strictly below it, judged as
    /// <see cref="RelativeToProjectRoot"/> judges, and again with each name read literally (symlinks of existing ancestors resolved); null for a path with a root or drive, one with
    /// a <c>..</c> that climbs above <paramref name="directory"/> even if it comes back down, one that leads out, or one with a NUL byte,
    /// which no file can be named. For a path someone else reported, such as an engine's artifact path (upstream's <c>joinInside</c>).
    /// </summary>
    internal static string? JoinInside(string directory, string relative)
    {
        if (relative.Contains('\0') || Path.IsPathRooted(relative) || !StaysBelow(relative))
        {
            return null;
        }

        var joined = Path.Combine(directory, relative);
        // .NET-only: OnDiskPath looks a name up as a search pattern and keeps one with `?` or `*` as typed, so a symlink named
        // `capture?.webm` would pass the check above. RealPathOfExisting reads each name literally and follows the link.
        return
            RelativeToProjectRoot(directory, Path.GetFullPath(joined)) is not null
            && StrictlyRelative(Path.GetRelativePath(RealPathOfExisting(directory), RealPathOfExisting(joined)))
                is not null
            ? joined
            : null;
    }

    /// <summary>
    /// Whether <paramref name="target"/> is a path strictly below <paramref name="directory"/> (upstream's <c>isStrictlyInside</c>). A
    /// name that merely starts with <c>..</c> is an ordinary entry, not a way out.
    /// </summary>
    internal static bool IsStrictlyInside(string directory, string target) =>
        StrictlyRelative(Path.GetRelativePath(directory, target)) is not null;

    /// <summary>
    /// <paramref name="target"/> with the symlinks of its deepest existing ancestor resolved and the missing tail appended as written
    /// (upstream's <c>realpathOfExisting</c>). A symlink whose target does not exist yet is followed too, since a write through it lands
    /// where it points.
    /// </summary>
    internal static string RealPathOfExisting(string target) => RealPathOfExisting(target, 0);

    /// <summary><paramref name="target"/> as a message shows it, with <c>/</c> separators: relative to the project root when strictly below it (see <see cref="RelativeToProjectRoot"/>), else absolute (upstream's <c>displayPath</c>).</summary>
    internal static string DisplayPath(string projectRoot, string target) =>
        (RelativeToProjectRoot(projectRoot, target) ?? target).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Whether <paramref name="target"/> is a path strictly below the project root; see <see cref="RelativeToProjectRoot"/>.</summary>
    internal static bool InsideProjectRoot(string projectRoot, string target) =>
        RelativeToProjectRoot(projectRoot, target) is not null;

    // `strictlyRelative(path.normalize(relative))`: a `..` that finds nothing to pop climbs out, and nothing left names the directory itself.
    private static bool StaysBelow(string relative)
    {
        var depth = 0;
        foreach (
            var part in relative.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            if (part == "..")
            {
                if (--depth < 0)
                {
                    return false;
                }
            }
            else if (part != ".")
            {
                depth++;
            }
        }

        return depth > 0;
    }

    private static string? StrictlyRelative(string relative)
    {
        var inside =
            relative.Length > 0
            && relative != "."
            && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)
            && !Path.IsPathRooted(relative);
        return inside ? relative : null;
    }

    // Upstream's `resolveThroughLinks` with its `strict` resolver: every link is followed the way the OS follows it, from the real
    // directory it sits in, and a missing tail is kept as written. Null where the OS would refuse the path: a loop or a chain past the
    // hop limit, a link whose target ends in a separator, a `.` or `..` after something that is no directory, a directory that cannot be
    // searched, or a name the filesystem cannot spell.
    private static string? StrictRealPath(string target)
    {
        string full;
        try
        {
            full = Path.GetFullPath(target);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        var root = Path.GetPathRoot(full) ?? "";
        var pending = new Stack<string>(
            full[root.Length..]
                .Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                    StringSplitOptions.RemoveEmptyEntries
                )
                .Reverse()
        );
        var current = root;
        var tail = new List<string>();
        var hops = 0;
        while (pending.TryPop(out var segment))
        {
            if (tail.Count > 0)
            {
                if (segment is "." or "..")
                {
                    return null;
                }

                tail.Add(segment);
                continue;
            }

            if (segment is "." or "..")
            {
                if (!Directory.Exists(current))
                {
                    return null;
                }

                current = segment == ".." ? Path.GetDirectoryName(current) ?? current : current;
                continue;
            }

            var next = Path.Combine(current, segment);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(next);
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                tail.Add(segment);
                continue;
            }
            catch (Exception error)
                when (error is UnauthorizedAccessException or IOException or ArgumentException or NotSupportedException)
            {
                return null;
            }

            string? link = null;
            if (attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                try
                {
                    link = new FileInfo(next).LinkTarget;
                }
                catch (IOException)
                {
                    link = null;
                }
            }

            if (link is null)
            {
                current = next;
                continue;
            }

            if (
                ++hops > MaxLinkHops
                || link.EndsWith(Path.DirectorySeparatorChar)
                || link.EndsWith(Path.AltDirectorySeparatorChar)
            )
            {
                return null;
            }

            var linkRoot = Path.GetPathRoot(link) ?? "";
            if (linkRoot.Length > 0)
            {
                current = linkRoot;
            }

            foreach (
                var part in link[linkRoot.Length..]
                    .Split(
                        [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                        StringSplitOptions.RemoveEmptyEntries
                    )
                    .Reverse()
            )
            {
                pending.Push(part);
            }
        }

        return Path.Combine([current, .. tail]);
    }

    private static string RealPathOfExisting(string target, int hops)
    {
        var full = Path.GetFullPath(target);
        var root = Path.GetPathRoot(full) ?? "";
        var parts = full[root.Length..]
            .Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries
            );
        var current = root;
        for (var index = 0; index < parts.Length; index++)
        {
            var next = Path.Combine(current, parts[index]);
            FileSystemInfo entry = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            string? link;
            try
            {
                link = entry.LinkTarget;
            }
            catch (IOException)
            {
                link = null;
            }

            if (link is not null && hops < MaxLinkHops)
            {
                return RealPathOfExisting(
                    Path.Combine([Path.GetFullPath(link, current), .. parts[(index + 1)..]]),
                    hops + 1
                );
            }

            if (!entry.Exists && link is null)
            {
                return Path.Combine([next, .. parts[(index + 1)..]]);
            }

            current = next;
        }

        return current;
    }

    private static string OnDiskPath(string target, int hops)
    {
        var full = Path.GetFullPath(target);
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        var parts = full[root.Length..]
            .Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries
            );
        for (var index = 0; index < parts.Length; index++)
        {
            string candidate;
            try
            {
                var name =
                    Directory.Exists(current) && parts[index].IndexOfAny(['*', '?']) < 0
                        ? Directory
                            .EnumerateFileSystemEntries(current, parts[index])
                            .Select(Path.GetFileName)
                            .FirstOrDefault()
                        : null;
                if (name is null)
                {
                    return Path.Combine([current, .. parts[index..]]);
                }

                candidate = Path.Combine(current, name);
                if (hops < 40 && new FileInfo(candidate).ResolveLinkTarget(returnFinalTarget: true) is { } link)
                {
                    candidate = OnDiskPath(link.FullName, hops + 1);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                return Path.Combine([current, .. parts[index..]]);
            }

            current = candidate;
        }

        return current;
    }
}

/// <summary>What <see cref="Paths.ProjectEntry"/> found for a path a model named.</summary>
internal enum ProjectEntryKind
{
    /// <summary>Strictly below the project root and not hidden.</summary>
    Inside,

    /// <summary>It leaves the project root.</summary>
    Outside,

    /// <summary>A segment below the root starts with a dot.</summary>
    Hidden,

    /// <summary>The filesystem cannot say where it leads.</summary>
    Unresolvable,
}

/// <summary>Upstream's <c>projectEntry</c> result: the kind, the path as the filesystem spells it, and that path relative to the project root.</summary>
internal sealed record ProjectEntry(ProjectEntryKind Kind, string OnDisk, string Relative);
