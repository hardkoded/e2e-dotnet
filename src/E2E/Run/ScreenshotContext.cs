// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>Where one attempt's <c>ToHaveScreenshotAsync</c> calls keep their screenshots, and what the process has written so far.</summary>
internal sealed partial class ScreenshotContext
{
    // Stored screenshots this process wrote. A retry, a repeat, or another test naming the same screenshot
    // compares against an unreviewed file, so the comparison fails rather than passes.
    private static readonly ConcurrentDictionary<string, bool> WrittenFiles = new(StringComparer.Ordinal);

    private int _unnamed;

    /// <summary>The UTF-8 byte limit for the name of a dashed title path (upstream's <c>MAX_TITLE_NAME_BYTES</c>).</summary>
    private const int MaxTitleNameBytes = 100;

    /// <summary>Characters a title path may not hold: not a letter or a number.</summary>
    [GeneratedRegex("[^\\p{L}\\p{N}]+")]
    private static partial Regex NonWord();

    // JSON.stringify leaves <, >, and & as written.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The project root; stored screenshots are reported relative to it.</summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The target's name, which <c>{target}</c> of <see cref="PathTemplate"/> stands for.</summary>
    public required string TargetName { get; init; }

    /// <summary>The config's <c>snapshotPathTemplate</c>: where a stored screenshot goes, from the project root.</summary>
    public string PathTemplate { get; init; } = SnapshotPath.DefaultSnapshotPathTemplate;

    /// <summary>The test's title, which names a screenshot the test does not name.</summary>
    public required string Title { get; init; }

    /// <summary>The test's title path: the describe titles, then the test title (upstream's <c>titlePath</c>).</summary>
    public required IReadOnlyList<string> TitlePath { get; init; }

    /// <summary>Whether the test shares its unnamed screenshot title with another test of the same dashed stem (upstream's <c>titleShared</c>).</summary>
    public required bool TitleShared { get; init; }

    /// <summary>
    /// The key of the context <c>launch()</c> made (<see cref="TestLaunch"/>), when the screenshots are of one: it goes into the name of an
    /// unnamed screenshot, so none is a file of the test's own context. Upstream's <c>context</c>.
    /// </summary>
    public string? Context { get; init; }

    /// <summary>The attempt's results directory: the diff, actual, and expected images go under it.</summary>
    public required string ResultsDirectory { get; init; }

    /// <summary>A missing or different stored screenshot is written, and the matcher passes.</summary>
    public bool Update { get; init; }

    /// <summary><c>ignoreSnapshots</c>: every call passes without reading the screen or a stored screenshot.</summary>
    public bool Ignore { get; init; }

    /// <summary>Without <see cref="Update"/>, a CI run never writes into the project: a missing screenshot is only attached to the results.</summary>
    public bool Ci { get; init; }

    /// <summary>The tolerance a call starts from; each of its own options wins (upstream's <c>tolerance</c>).</summary>
    public ImageTolerance Tolerance { get; init; } = ScreenshotTolerance.Default.Tolerance;

    /// <summary>The capture scale a call starts from; a call's own <see cref="ScreenshotOptions.Scale"/> wins (upstream's <c>scale</c>).</summary>
    public ScreenshotScale Scale { get; init; } = ScreenshotScale.Css;

    /// <summary>Whether the engine can scroll a node into view before it is captured.</summary>
    public bool ScrollsIntoView { get; init; }

    /// <summary>Whether located nodes are DOM elements (upstream's <c>session.domClasses</c>), so a mask covers a hidden match that keeps its box.</summary>
    public bool DomClasses { get; init; }

    /// <summary>The test file a call was made from, project-relative with <c>/</c> separators (<c>{testFilePath}</c>); null when it is not known.</summary>
    public Func<string?, string?>? TestFileOf { get; init; }

    /// <summary>
    /// The absolute path of the stored screenshot named <paramref name="stem"/>, as <see cref="PathTemplate"/> places it for the test file a call was
    /// made from (upstream's <c>ScreenshotContext.file</c>); null when that file is not known.
    /// </summary>
    public string? FileOf(string stem, string? callerFile)
    {
        var testFile = (TestFileOf ?? RelativeToProjectRoot)(callerFile);
        if (testFile is null)
        {
            return null;
        }

        // A test file outside the project has no path from its root. The default template keeps its screenshots beside it,
        // as before; a configured template is a path inside the project, so it cannot place them.
        if (testFile.StartsWith('/') || Path.IsPathRooted(testFile) || testFile.Split('/').Contains(".."))
        {
            return PathTemplate == SnapshotPath.DefaultSnapshotPathTemplate
                ? (callerFile ?? testFile)
                    + "-snapshots"
                    + Path.DirectorySeparatorChar
                    + stem
                    + "-"
                    + TargetName
                    + "-"
                    + OperatingSystemName()
                    + ".png"
                : throw new TestException(
                    "INVALID_ARGUMENT",
                    "snapshotPathTemplate keeps screenshots inside the project, so a test file outside "
                        + ProjectRoot
                        + " cannot use it: "
                        + testFile
                );
        }

        var segments = SnapshotPath.RenderSnapshotPath(PathTemplate, testFile, stem, TargetName).Split('/');
        var file = Path.GetFullPath(Path.Combine([ProjectRoot, .. segments]));
        // A token value can still climb out of the project (a target named `..`, or `..\\x` on Windows): check where the
        // rendered path lands by the platform's own rules, before any screenshot I/O.
        var fromRoot = Path.GetRelativePath(ProjectRoot, file);
        return
            fromRoot == ".."
            || fromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(fromRoot)
            ? throw new TestException(
                "INVALID_ARGUMENT",
                "snapshotPathTemplate rendered a path outside the project: " + string.Join('/', segments)
            )
            : file;
    }

    private string? RelativeToProjectRoot(string? callerFile) =>
        callerFile is null
            ? null
            : Path.GetRelativePath(ProjectRoot, callerFile).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>One look at the screen with its pixels, taken in a state fit for comparing (upstream's <c>observe(operation, { pixels: true, comparable: true, fullPage? })</c>, the options it is given), within the budget it is given.</summary>
    public required Func<ObserveOptions, TimeSpan, CancellationToken, Task<Observation>> Observe { get; init; }

    /// <summary>
    /// <see cref="Observe"/> of the screen a call names (<see cref="OperationContext.Screen"/>), for a screen the engine addresses. Null observes the active one.
    /// .NET-only: upstream's capture reads through the screen's own engine, which names its screen on each operation.
    /// </summary>
    public Func<string, ObserveOptions, TimeSpan, CancellationToken, Task<Observation>>? ObserveScreen { get; init; }

    public bool HasWritten(string file) => WrittenFiles.ContainsKey(file);

    /// <summary>Starts a new run for the stored screenshots under <paramref name="directory"/>: none counts as written.</summary>
    internal static void ForgetWrittenUnder(string directory)
    {
        var prefix = Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar;
        foreach (var file in WrittenFiles.Keys.Where(file => file.StartsWith(prefix, StringComparison.Ordinal)))
        {
            WrittenFiles.TryRemove(file, out _);
        }
    }

    public void MarkWritten(string file) => WrittenFiles[file] = true;

    /// <summary>Counts an unnamed call, from 1 in each attempt.</summary>
    public int NextUnnamed() => Interlocked.Increment(ref _unnamed);

    /// <summary>The operating system as upstream names it: <c>darwin</c>, <c>linux</c>, or <c>win32</c>.</summary>
    public static string OperatingSystemName() =>
        RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "darwin"
        : RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win32"
        : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "linux"
        : "unknown";

    /// <summary>
    /// The longest start of <paramref name="text"/> that takes at most <paramref name="maxBytes"/> UTF-8 bytes (upstream's <c>cutToBytes</c>).
    /// </summary>
    internal static string CutToBytes(string text, int maxBytes)
    {
        var bytes = 0;
        var end = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes)
            {
                break;
            }

            end += rune.Utf16SequenceLength;
        }

        return text[..end];
    }

    /// <summary>An 8-hex-digit digest of <paramref name="text"/> (upstream's <c>shortDigest</c>).</summary>
    internal static string ShortDigest(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8].ToLowerInvariant();
    }

    /// <summary>
    /// The name an unnamed screenshot of <paramref name="titlePath"/> keeps: the dashed form of the title path's join, cut to
    /// <see cref="MaxTitleNameBytes"/> bytes, with a digest of the whole title path when the cut is not the whole, and for a shared
    /// test always a digest of the title path (upstream's <c>unnamedScreenshotTitle</c>).
    /// </summary>
    internal static string UnnamedScreenshotTitle(IReadOnlyList<string> titlePath, bool shared)
    {
        var dashed = NonWord().Replace(string.Join(" ", titlePath).ToLowerInvariant(), "-");
        var start = dashed.StartsWith('-') ? 1 : 0;
        var end = dashed.Length > 1 && dashed.EndsWith('-') ? dashed.Length - 1 : dashed.Length;
        var title = dashed[start..end];
        var cut = CutToBytes(title, MaxTitleNameBytes);
        var name = cut.Length == 0 ? "screenshot" : cut;
        if (shared)
        {
            return name + "-" + ShortDigest(JsonOf(titlePath));
        }

        return cut == title ? name : name + "-" + ShortDigest(string.Join(" ", titlePath));
    }

    /// <summary><c>JSON.stringify</c> of <paramref name="titlePath"/>.</summary>
    private static string JsonOf(IReadOnlyList<string> titlePath) => JsonSerializer.Serialize(titlePath, JsonOptions);
}
