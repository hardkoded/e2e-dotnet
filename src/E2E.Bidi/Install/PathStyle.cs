// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Install;

/// <summary>
/// The path operations of Node's <c>path.posix</c> or <c>path.win32</c>, whatever host runs them, so a test can name any platform's
/// cache root. .NET-only: <c>System.IO.Path</c> follows the host.
/// </summary>
internal sealed class PathStyle
{
    private readonly char _separator;
    private readonly bool _windows;

    private PathStyle(bool windows)
    {
        _windows = windows;
        _separator = windows ? '\\' : '/';
    }

    public static PathStyle Posix { get; } = new(false);

    public static PathStyle Windows { get; } = new(true);

    /// <summary>Whether <paramref name="path"/> starts at a root. Node's <c>isAbsolute</c>.</summary>
    public bool IsAbsolute(string path) =>
        path.Length > 0
        && (
            path[0] == '/'
            || (
                _windows
                && (
                    path[0] == '\\'
                    || (path.Length > 2 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/')
                )
            )
        );

    /// <summary>Joins the parts with the separator. Node's <c>join</c>.</summary>
    public string Join(params string[] parts) =>
        Normalize(string.Join(_separator, parts.Where(part => part.Length > 0)));

    /// <summary><paramref name="path"/> taken from <paramref name="cwd"/> unless it is absolute. Node's <c>resolve</c>.</summary>
    public string Resolve(string cwd, string path) => IsAbsolute(path) ? Normalize(path) : Join(cwd, path);

    private string Normalize(string path)
    {
        var root = "";
        var rest = path;
        if (_windows && rest.Length > 1 && rest[1] == ':')
        {
            root = rest[..2];
            rest = rest[2..];
        }

        var rooted = rest.Length > 0 && (rest[0] == '/' || (_windows && rest[0] == '\\'));
        var segments = new List<string>();
        foreach (var segment in rest.Split(_windows ? ['/', '\\'] : ['/']))
        {
            if (segment is "" or ".")
            {
                continue;
            }

            if (segment == ".." && segments.Count > 0 && segments[^1] != "..")
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".." || !rooted)
            {
                segments.Add(segment);
            }
        }

        var body = string.Join(_separator, segments);
        return root + (rooted ? _separator.ToString() : "") + body;
    }
}
