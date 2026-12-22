// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>Where one attempt's <c>ToHaveScreenshotAsync</c> calls keep their screenshots, and what the process has written so far.</summary>
internal sealed class ScreenshotContext
{
    // Stored screenshots this process wrote. A retry, a repeat, or another test naming the same screenshot
    // compares against an unreviewed file, so the comparison fails rather than passes.
    private static readonly ConcurrentDictionary<string, bool> WrittenFiles = new(StringComparer.Ordinal);

    private int _unnamed;

    /// <summary>The project root; stored screenshots are reported relative to it.</summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The target's name, which <c>{target}</c> of <see cref="PathTemplate"/> stands for.</summary>
    public required string TargetName { get; init; }

    /// <summary>The config's <c>snapshotPathTemplate</c>: where a stored screenshot goes, from the project root.</summary>
    public string PathTemplate { get; init; } = SnapshotPath.DefaultSnapshotPathTemplate;

    /// <summary>The test's title, which names a screenshot the test does not name.</summary>
    public required string Title { get; init; }

    /// <summary>
    /// The key of the context <c>context.CreateAsync()</c> made (<see cref="MadeContexts"/>), when the screenshots are of one: it goes into the name of an
    /// unnamed screenshot, so none is a file of the test's own context, or of a context that had the name before. Upstream's <c>context</c>.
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
}
