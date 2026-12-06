// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The <c>snapshotPathTemplate</c> config key: where <c>ToHaveScreenshotAsync</c> keeps each stored screenshot. Upstream's
/// <c>config/snapshot-path.ts</c>.
/// </summary>
internal static partial class SnapshotPath
{
    /// <summary>Beside the test file, one file per target and operating system (upstream's <c>DEFAULT_SNAPSHOT_PATH_TEMPLATE</c>).</summary>
    public const string DefaultSnapshotPathTemplate = "{testFilePath}-snapshots/{arg}-{target}-{platform}{ext}";

    private const string Extension = ".png";

    // JSON.stringify leaves < and > as written.
    private static readonly JsonSerializerOptions Shown = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly string[] Tokens =
    [
        "testFilePath",
        "testFileDir",
        "testFileName",
        "arg",
        "target",
        "platform",
        "ext",
    ];

    [GeneratedRegex(@"\{([^{}]*)\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TokenPattern();

    // Characters the template's own text may not hold: controls, and what Windows refuses in a file name.
    [GeneratedRegex(@"[<>:""|?*\p{Cc}]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnsafeText();

    /// <summary>Validates the <c>snapshotPathTemplate</c> config before any test runs; the default when it is absent (upstream's <c>resolveSnapshotPathTemplate</c>).</summary>
    public static string ResolveSnapshotPathTemplate(JsonElement? configured)
    {
        if (configured is not { } raw)
        {
            return DefaultSnapshotPathTemplate;
        }

        var value = raw.ValueKind == JsonValueKind.String ? raw.GetString() : null;
        if (value is null || string.IsNullOrWhiteSpace(value))
        {
            throw Invalid("snapshotPathTemplate must be a non-empty string, got " + Command.DescribeValue(raw));
        }

        foreach (Match match in TokenPattern().Matches(value))
        {
            var name = match.Groups[1].Value;
            if (!Tokens.Contains(name, StringComparer.Ordinal))
            {
                var known = string.Join(", ", Tokens.Select(token => "{" + token + "}"));
                var suggestion = Suggestions.DidYouMean(name, Tokens);
                throw Invalid(
                    "snapshotPathTemplate has unknown token {"
                        + name
                        + "}"
                        + (suggestion.Length > 0 ? suggestion : "; expected one of " + known)
                );
            }
        }

        var shown = JsonSerializer.Serialize(value, Shown);
        if (!value.Contains("{arg}", StringComparison.Ordinal))
        {
            throw Invalid(
                "snapshotPathTemplate must contain {arg}, the screenshot's name, or every screenshot of a test file would share one file"
            );
        }

        if (!value.EndsWith("{ext}", StringComparison.Ordinal) && !value.EndsWith(Extension, StringComparison.Ordinal))
        {
            throw Invalid("snapshotPathTemplate must end with {ext} or " + Extension + ", got " + shown);
        }

        if (UnsafeText().IsMatch(TokenPattern().Replace(value, "")))
        {
            throw Invalid(
                "snapshotPathTemplate must not contain <, >, :, \", |, ?, *, or a control character, which Windows refuses in a file name, got "
                    + shown
            );
        }

        var literal = TokenPattern().Replace(value, "x");
        // A token can be empty ({testFileDir} of a test file at the root), which turns `.{testFileDir}.` into `..`.
        var climbs = new[] { literal, TokenPattern().Replace(value, "") }.Any(text =>
            text.Split('\\', '/').Contains("..", StringComparer.Ordinal)
        );
        if (literal.StartsWith('/') || literal.StartsWith('\\') || climbs)
        {
            throw Invalid("snapshotPathTemplate must be a path inside the project, relative to its root, got " + shown);
        }

        return value;
    }

    /// <summary>
    /// The stored screenshot of one call, project-relative with <c>/</c> separators (upstream's <c>renderSnapshotPath</c>). An empty token,
    /// such as <c>{testFileDir}</c> of a test file at the root, leaves no empty segment behind.
    /// </summary>
    /// <param name="template">A resolved <c>snapshotPathTemplate</c>.</param>
    /// <param name="testFile">The test file, project-relative with <c>/</c> separators.</param>
    /// <param name="arg">The screenshot's name, without <c>.png</c>.</param>
    /// <param name="target">The target's name.</param>
    public static string RenderSnapshotPath(string template, string testFile, string arg, string target)
    {
        var slash = testFile.LastIndexOf('/');
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["testFilePath"] = testFile,
            ["testFileDir"] = slash < 0 ? "" : testFile[..slash],
            ["testFileName"] = slash < 0 ? testFile : testFile[(slash + 1)..],
            ["arg"] = arg,
            ["target"] = target,
            ["platform"] = ScreenshotContext.OperatingSystemName(),
            ["ext"] = Extension,
        };
        // Only the template's own separators split it: a backslash in a file name stays part of its segment.
        var segments = template
            .Split('\\', '/')
            .SelectMany(piece => TokenPattern().Replace(piece, match => values[match.Groups[1].Value]).Split('/'))
            .Where(segment => segment.Length > 0);
        return string.Join('/', segments);
    }

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);
}
