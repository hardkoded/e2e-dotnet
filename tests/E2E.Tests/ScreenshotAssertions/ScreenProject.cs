// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// A project directory in the temp folder, and the test files "run" in it: each run is one session over a
/// <see cref="ScreenEngine"/>, with the stored screenshots in <c>tests/&lt;file&gt;.e2e.ts-snapshots</c>.
/// </summary>
internal sealed class ScreenProject : IDisposable
{
    public ScreenProject(ScreenEngine engine)
    {
        Engine = engine;
        Directory = Path.Combine(Path.GetTempPath(), "e2e-screenshots-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
    }

    public static string Suffix => "-fake-" + ScreenshotContextName();

    public ScreenEngine Engine { get; }

    public string Directory { get; }

    /// <summary>The results of the last run, for a title.</summary>
    public string ResultsOf(string title, int attempt = 1) =>
        Path.Combine(
            Directory,
            ".e2e",
            "results",
            AttemptReport.ResultSegmentOf(null, title, "fake"),
            "attempt-" + attempt
        );

    /// <summary>Writes a test file under the project, where a caller file is, and returns its path.</summary>
    public string WriteTestFile(string directory, string name)
    {
        var folder = Path.Combine(Directory, directory);
        System.IO.Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        File.WriteAllText(file, "// a test file");
        return file;
    }

    public string Snapshots(string file) => Path.Combine(Directory, "tests", file + ".e2e.ts-snapshots");

    /// <summary>Runs one test body and returns what it threw, or null when it passed. A new run, unless told otherwise, counts no screenshot as written.</summary>
    public async Task<E2EException?> RunAsync(
        string file,
        string title,
        Func<Screen, Task> body,
        bool update = false,
        bool ci = false,
        int attempt = 1,
        bool newRun = true,
        bool ignore = false,
        List<E2E.Reports.ReportStep>? steps = null,
        string? config = null,
        string? testFile = null,
        string? snapshotPathTemplate = null
    )
    {
        if (newRun)
        {
            ScreenshotContext.ForgetWrittenUnder(Directory);
        }

        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = Engine.Engine,
                TestTitle = title,
                ProjectRoot = Directory,
                TargetName = "fake",
                Config = config is null
                    ? null
                    : new ResolvedConfig
                    {
                        ProjectRoot = Directory,
                        Targets = [],
                        ToHaveScreenshot = E2EConfig.Parse(config, Directory, _ => null).ToHaveScreenshot,
                    },
                UpdateSnapshots = update,
                IgnoreSnapshots = ignore,
                Ci = ci,
                Attempt = attempt,
                // The tests count the captures the matcher takes; a failed run's own look at the screen is not one of them.
                Trace = new ResolvedRecording(RecordingMode.Off, RecordingSource.Target),
                AssertionTimeout = TimeSpan.FromSeconds(5),
                SnapshotTestFileOf = _ => testFile ?? "tests/" + file + ".e2e.ts",
                SnapshotPathTemplate = snapshotPathTemplate ?? SnapshotPath.DefaultSnapshotPathTemplate,
            }
        );
        try
        {
            await body(session.Screen);
            return null;
        }
        catch (E2EException ex)
        {
            return ex;
        }
        finally
        {
            steps?.AddRange(session.Steps());
        }
    }

    /// <summary>
    /// A screen over the engine on <paramref name="clock"/>, as a session builds it, for a test that moves the clock itself (upstream's fake
    /// timers): a session reads the system clock. A new run, as <see cref="RunAsync"/> starts one.
    /// </summary>
    public Task<OpenScreen> OpenScreenAsync(string file, string title, TimeProvider clock)
    {
        ScreenshotContext.ForgetWrittenUnder(Directory);
        var session = Engine.StartSession();
        return Task.FromResult(
            new OpenScreen(
                session,
                new Screen(
                    _ => session.ObserveAsync(CancellationToken.None),
                    (node, action, token) => session.PerformAsync(node, action, token),
                    () => CancellationToken.None,
                    () => { },
                    TimeSpan.FromSeconds(5),
                    TimeSpan.FromSeconds(5),
                    clock: clock
                )
                {
                    ProjectRoot = Directory,
                    Screenshots = new ScreenshotContext
                    {
                        ProjectRoot = Directory,
                        TargetName = "fake",
                        Title = title,
                        TitlePath = [title],
                        TitleShared = false,
                        ResultsDirectory = ResultsOf(title),
                        TestFileOf = _ => "tests/" + file + ".e2e.ts",
                        Observe = (options, budget, token) => session.ObserveAsync(options, budget, token),
                    },
                }
            )
        );
    }

    /// <summary>A screen from <see cref="OpenScreenAsync"/> and the engine session behind it, which disposing ends.</summary>
    internal sealed class OpenScreen(IEngineSession session, Screen screen) : IAsyncDisposable
    {
        public Screen Screen { get; } = screen;

        public ValueTask DisposeAsync() => session.DisposeAsync();
    }

    public void Dispose()
    {
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException) { }
    }

    private static string ScreenshotContextName() => ScreenshotContext.OperatingSystemName();
}
