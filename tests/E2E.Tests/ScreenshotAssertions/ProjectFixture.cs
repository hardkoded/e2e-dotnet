// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ScreenshotAssertions;

/// <summary>
/// A whole project run: the parsed config goes to <see cref="E2EFixture"/>, which builds the session over a <see cref="ScreenEngine"/>, and
/// the screenshot is asked for from a real test file, so the template and the caller file both come the way a project's do.
/// </summary>
internal sealed class ProjectFixture(E2EConfig config, ScreenEngine engine) : E2EFixture
{
    protected override E2EConfig Config => config;

    protected override IEngine CreateEngine() => engine;

    protected override string? BaseUrl => "https://screen.test";

    internal override bool? Ci => false;

    protected override bool UpdateSnapshots => false;

    protected override CacheMode CacheMode => CacheMode.Off;

    protected override ResolvedRecording Trace => new(RecordingMode.Off, RecordingSource.Target);

    /// <summary>Runs one test whose screenshot call is in <paramref name="callerFile"/>, and returns what it threw, or null when it passed.</summary>
    public static async Task<E2EException?> RunAsync(
        E2EConfig config,
        ScreenProject project,
        string callerFile,
        string title,
        bool newRun
    )
    {
        if (newRun)
        {
            ScreenshotContext.ForgetWrittenUnder(project.Directory);
        }

        var fixture = new ProjectFixture(config, project.Engine);
        await fixture.StartSessionAsync(title, 1, null, () => false, CancellationToken.None);
        var session = fixture.TakeSession()!;
        try
        {
            await Expect
                .That(session.Screen)
                .ToHaveScreenshotAsync(
                    "home.png",
                    new ScreenScreenshotOptions { Timeout = TimeSpan.FromSeconds(1) },
                    callerFile
                );
            session.Complete();
            return null;
        }
        catch (E2EException ex)
        {
            return ex;
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>
    /// Runs one test per caller file through <see cref="Runner.RunAsync"/>, each asking for the screenshot from its file, and returns the run's
    /// outcome. A run after the first is a new run, as a second <c>e2e run</c> is.
    /// </summary>
    public static async Task<RunOutcome> RunProjectAsync(
        ScreenProject project,
        string config,
        IReadOnlyList<(string File, string CallerFile)> files
    )
    {
        ScreenshotContext.ForgetWrittenUnder(project.Directory);
        var tests = files
            .Select(file => new InMemoryTest("home", async session =>
                await Expect
                    .That(session.Screen)
                    .ToHaveScreenshotAsync(
                        "home.png",
                        new ScreenScreenshotOptions { Timeout = TimeSpan.FromSeconds(1) },
                        file.CallerFile
                    )
            )
            {
                File = file.File,
            })
            .ToList();
        return await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Directory,
                RawConfig = config,
                Tests = new InMemoryTests(files[0].File, tests),
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(project.Engine),
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );
    }
}
