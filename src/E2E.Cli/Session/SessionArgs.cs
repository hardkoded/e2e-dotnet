// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Report;
using E2E.Cli.Session.Daemon;
using E2E.Cli.SessionTools;

namespace E2E.Cli.Session;

/// <summary>An inline image saved from a tool result (upstream's <c>SavedImage</c>).</summary>
internal sealed record SavedImage(string Path, string MimeType, long Bytes);

/// <summary>Pure argument parsing, image persistence, and table formatting helpers for <c>e2e session</c> (upstream's <c>cli/session-args.ts</c>).</summary>
internal static class SessionArgs
{
    /// <summary>Parses a JSON string and verifies it is a non-null plain object (never an array or primitive).</summary>
    public static JsonObject ParseJsonObject(string label, string raw, string? example = null)
    {
        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
            // Do not echo V8's JSON.parse excerpt, which can disclose secrets from CLI input.
            throw new ConfigurationException("INVALID_ARGUMENT", label + " must be a valid JSON object");
        }

        if (parsed is not JsonObject obj)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                example is null ? label + " must be a JSON object" : label + " must be a JSON object, e.g. " + example
            );
        }

        return obj;
    }

    /// <summary>Parses <c>--engine</c>: either a package specifier (<c>@e2e-dev/web</c>) or a JSON <c>FactoryRef</c> object.</summary>
    public static EngineRef ParseEngineOption(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "--engine must name a package or a JSON factory object"
            );
        }

        if (!trimmed.StartsWith('{'))
        {
            return new EngineRef(trimmed);
        }

        var parsed = ParseJsonObject("--engine", trimmed);
        string? package = null;
        string? export = null;
        JsonElement? options = null;
        for (var index = 0; index < parsed.Count; index++)
        {
            var property = parsed.GetAt(index);
            var key = property.Key;
            var value = property.Value;
            switch (key)
            {
                case "package":
                    if (value is JsonValue packageValue && packageValue.TryGetValue<string>(out var givenPackage))
                    {
                        if (givenPackage.Length == 0)
                        {
                            throw new ConfigurationException(
                                "INVALID_ARGUMENT",
                                "--engine factory object is invalid: package: Too small: expected string to have >=1 characters"
                            );
                        }

                        package = givenPackage;
                    }
                    else
                    {
                        throw new ConfigurationException(
                            "INVALID_ARGUMENT",
                            "--engine factory object is invalid: package: Invalid input: expected string"
                        );
                    }

                    break;
                case "export":
                    if (value is JsonValue exportValue && exportValue.TryGetValue<string>(out var givenExport))
                    {
                        if (givenExport.Length == 0)
                        {
                            throw new ConfigurationException(
                                "INVALID_ARGUMENT",
                                "--engine factory object is invalid: export: Too small: expected string to have >=1 characters"
                            );
                        }

                        export = givenExport;
                    }
                    else
                    {
                        throw new ConfigurationException(
                            "INVALID_ARGUMENT",
                            "--engine factory object is invalid: export: Invalid input: expected string"
                        );
                    }

                    break;
                case "options":
                    if (value is JsonObject)
                    {
                        using var document = JsonDocument.Parse(value.ToJsonString());
                        options = document.RootElement.Clone();
                    }
                    else
                    {
                        throw new ConfigurationException(
                            "INVALID_ARGUMENT",
                            "--engine factory object is invalid: options: Invalid input: expected record"
                        );
                    }

                    break;
                default:
                    throw new ConfigurationException(
                        "INVALID_ARGUMENT",
                        "--engine factory object is invalid: Unrecognized key: " + JsonQuote.Of(key)
                    );
            }
        }

        if (package is null)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "--engine factory object is invalid: package: Invalid input: expected string, received undefined"
            );
        }

        return new EngineRef(package, export, options);
    }

    /// <summary>
    /// Merges <c>--app &lt;json&gt;</c> with <c>--url</c>, refusing duplicate <c>url</c>. When <paramref name="cwd"/> is provided,
    /// relative <c>appPath</c> values inside <c>--app</c> are resolved against it.
    /// </summary>
    public static JsonElement? ParseAppOptions(string? app, string? url, string? cwd)
    {
        var baseObject = app is null ? null : ParseJsonObject("--app", app, """'{"url":"http://localhost:3000"}'""");
        if (url is not null)
        {
            if (baseObject is not null && baseObject.ContainsKey("url"))
            {
                throw new ConfigurationException("INVALID_ARGUMENT", "cannot set \"url\" in both --app and --url");
            }

            baseObject ??= [];
            baseObject["url"] = url;
        }

        if (baseObject is null)
        {
            return null;
        }

        if (
            cwd is not null
            && baseObject["appPath"] is JsonValue appPathValue
            && appPathValue.TryGetValue<string>(out var appPath)
            && appPath.Length > 0
            && !System.IO.Path.IsPathRooted(appPath)
        )
        {
            baseObject["appPath"] = System.IO.Path.GetFullPath(appPath, cwd);
        }

        using var document = JsonDocument.Parse(baseObject.ToJsonString());
        return document.RootElement.Clone();
    }

    /// <summary>
    /// Parses <c>e2e session call &lt;tool&gt; [args]</c> arguments from an optional JSON positional (or <c>-</c> for stdin) and
    /// repeatable <c>--file &lt;field=path&gt;</c> flags.
    /// </summary>
    public static async Task<JsonObject> ParseCallArgsAsync(
        string? positional,
        IReadOnlyList<string> files,
        Func<string, CancellationToken, Task<string>> readFile,
        Func<CancellationToken, Task<string>> readStdin,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(readFile);
        ArgumentNullException.ThrowIfNull(readStdin);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sources = new List<(string Field, string FilePath)>();
        foreach (var entry in files)
        {
            var eq = entry.IndexOf('=', StringComparison.Ordinal);
            var field = eq == -1 ? "" : entry[..eq].Trim();
            var filePath = eq == -1 ? "" : entry[(eq + 1)..];
            if (field.Length == 0 || filePath.Length == 0)
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    "--file must have the form <field>=<path>, got " + JsonQuote.Of(entry)
                );
            }

            if (!seen.Add(field))
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    "argument \"" + field + "\" was provided more than once via --file"
                );
            }

            sources.Add((field, filePath));
        }

        var stdinReads = (positional == "-" ? 1 : 0) + sources.Count(source => source.FilePath == "-");
        if (stdinReads > 1)
        {
            throw new ConfigurationException("INVALID_ARGUMENT", "stdin (\"-\") can only be read once per call");
        }

        var args = new JsonObject();
        if (positional is not null)
        {
            var raw = positional == "-" ? await readStdin(cancellationToken).ConfigureAwait(false) : positional;
            args = ParseJsonObject("tool arguments", raw, """'{"target":"n42"}'""");
        }

        var both = sources.FirstOrDefault(source => args.ContainsKey(source.Field));
        if (both.Field is not null)
        {
            throw new ConfigurationException(
                "INVALID_ARGUMENT",
                "argument \"" + both.Field + "\" was provided in both JSON args and --file"
            );
        }

        foreach (var (field, filePath) in sources)
        {
            if (filePath == "-")
            {
                args[field] = await readStdin(cancellationToken).ConfigureAwait(false);
                continue;
            }

            string contents;
            try
            {
                contents = await readFile(filePath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not E2EException)
            {
                throw new ConfigurationException(
                    "INVALID_ARGUMENT",
                    "could not read --file " + field + "=" + filePath + ": " + cause.Message,
                    cause
                );
            }

            args[field] = contents;
        }

        return args;
    }

    private static string ImageExtension(string mimeType)
    {
        var normalized = mimeType.ToLowerInvariant().Split(';')[0].Trim();
        return normalized switch
        {
            "image/png" => ".png",
            "image/jpeg" or "image/jpg" => ".jpg",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            "image/svg+xml" => ".svg",
            "image/avif" => ".avif",
            _ => ".bin",
        };
    }

    /// <summary>Saves an inline base64 image part to disk with mode 0600 and returns its metadata.</summary>
    public static SavedImage SaveImagePart(
        WireContentPart part,
        string? outPath,
        int index,
        int total,
        string sessionId,
        string? outputDir,
        string fallbackDir,
        string cwd
    )
    {
        ArgumentNullException.ThrowIfNull(part);
        var bytes = Convert.FromBase64String(part.Data ?? "");
        var mimeType = part.MimeType ?? "application/octet-stream";
        var ext = ImageExtension(mimeType);
        string destination;
        if (outPath is not null)
        {
            var resolved = System.IO.Path.GetFullPath(outPath, cwd);
            if (total == 1)
            {
                destination = resolved;
            }
            else
            {
                var dir = System.IO.Path.GetDirectoryName(resolved)!;
                var name = System.IO.Path.GetFileNameWithoutExtension(resolved);
                var outExt = System.IO.Path.GetExtension(resolved);
                destination = System.IO.Path.Combine(
                    dir,
                    name + "-" + (index + 1).ToString(CultureInfo.InvariantCulture) + (outExt.Length > 0 ? outExt : ext)
                );
            }
        }
        else if (outputDir is not null)
        {
            destination = System.IO.Path.Combine(
                outputDir,
                "sessions",
                sessionId,
                $"screenshot-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{(index + 1).ToString(CultureInfo.InvariantCulture)}{ext}"
            );
        }
        else
        {
            destination = System.IO.Path.Combine(
                fallbackDir,
                "screenshots",
                $"{sessionId}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{(index + 1).ToString(CultureInfo.InvariantCulture)}{ext}"
            );
        }

        try
        {
            var parent = System.IO.Path.GetDirectoryName(destination)!;
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(parent);
            }
            else
            {
                Directory.CreateDirectory(
                    parent,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }

            var options = new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using (var stream = new FileStream(destination, options))
            {
                stream.Write(bytes);
            }
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new InfrastructureException(
                "ARTIFACT_WRITE_FAILED",
                $"could not save the screenshot to {destination}: {cause.Message}",
                cause
            );
        }

        return new SavedImage(destination, mimeType, bytes.LongLength);
    }

    /// <summary>Formats one saved image line for terminal text output.</summary>
    public static string FormatSavedImageLine(SavedImage saved) =>
        $"Saved screenshot: {saved.Path} ({saved.MimeType}, {FormatBytes.Format(saved.Bytes)})";

    /// <summary>
    /// Formats live sessions into an aligned table for <c>e2e session list</c>; <paramref name="scope"/> adds the daemon scope each
    /// session belongs to (<c>--all</c>).
    /// </summary>
    public static string FormatSessionTable(
        IReadOnlyList<ListedSession> sessions,
        DateTimeOffset? now = null,
        bool color = false,
        bool scope = false
    )
    {
        ArgumentNullException.ThrowIfNull(sessions);
        if (sessions.Count == 0)
        {
            return "No sessions open.";
        }

        var nowMs = (now ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds();
        var colors = new Colors(color);
        var header = new List<string> { "SESSION", "TARGET", "PLATFORM", "MODE", "ACTIONS", "IDLE" };
        if (scope)
        {
            header.Add("SCOPE");
        }

        var rows = sessions
            .Select(session =>
            {
                var row = new List<string>
                {
                    session.Id,
                    session.Target,
                    session.Platform ?? "-",
                    session.Kind == "attached" ? "attached"
                    : session.Headed ? "headed"
                    : "headless",
                    session.Actions.ToString(CultureInfo.InvariantCulture),
                    FormatIdle(session.LastActivityAt, nowMs),
                };
                if (scope)
                {
                    row.Add(session.Scope);
                }

                return row;
            })
            .ToList();
        var widths = header
            .Select(
                (title, column) =>
                    Math.Max(Format.VisibleWidth(title), rows.Max(row => Format.VisibleWidth(row[column])))
            )
            .ToList();
        string Render(IReadOnlyList<string> cells) =>
            string.Join(
                    "  ",
                    cells.Select(
                        (cell, column) =>
                            column == cells.Count - 1
                                ? cell
                                : cell + new string(' ', widths[column] - Format.VisibleWidth(cell))
                    )
                )
                .TrimEnd();
        return string.Join('\n', new[] { colors.Bold(Render(header)) }.Concat(rows.Select(Render)));
    }

    private static string FormatIdle(string iso, long nowMs)
    {
        if (!DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
        {
            return "0s";
        }

        var ms = Math.Max(0, nowMs - at.ToUnixTimeMilliseconds());
        if (ms < 1_000)
        {
            return "0s";
        }

        if (ms < 60_000)
        {
            return (ms / 1_000).ToString(CultureInfo.InvariantCulture) + "s";
        }

        var minutes = ms / 60_000;
        if (minutes < 60)
        {
            return minutes.ToString(CultureInfo.InvariantCulture) + "m";
        }

        return (minutes / 60).ToString(CultureInfo.InvariantCulture) + "h";
    }
}
