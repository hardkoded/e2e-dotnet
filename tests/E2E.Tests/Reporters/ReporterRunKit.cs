// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.Reporters;

/// <summary>
/// Test helper: one run as the run fixtures drive it, over a fake engine. Upstream's reporter tests run a project; the port runs sessions, which are its
/// tests, between <see cref="HostRun.Begin(IReadOnlyList{Reporter})"/> and <see cref="HostRun.FinishAsync"/>.
/// </summary>
internal sealed class ReporterRunKit : IDisposable
{
    private readonly string _output = Directory.CreateTempSubdirectory("e2e-reporter-run-").FullName;

    public ReporterRunKit()
    {
        AbandonedWork.Reset();
    }

    public string ProjectRoot => _output;

    public string Results => Path.Combine(_output, "results");

    public void Dispose()
    {
        Directory.Delete(_output, recursive: true);
    }

    /// <summary>One passing test that keeps a screenshot, as a session of the fake engine.</summary>
    public async Task<E2ESession> StartAsync(
        string title = "shows the submit button",
        int attempt = 1,
        RecordingMode trace = RecordingMode.On,
        string? file = "E2E.Tests.Reporters.ReporterRun",
        bool emitRunEvents = true,
        ResolvedConfig? config = null,
        bool serialGroup = false,
        string? method = null
    ) =>
        await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = new ArtifactEngine().Handle,
                TestTitle = title,
                TestFile = file,
                BaseUrl = "http://127.0.0.1:4100",
                ProjectRoot = _output,
                ResultsDirectory = Results,
                CacheEnabled = false,
                Trace = new ResolvedRecording(trace, RecordingSource.Target),
                Attempt = attempt,
                EmitRunEvents = emitRunEvents,
                Config = config,
                SerialGroup = serialGroup,
                TestMethod = method,
            }
        );

    /// <summary>Runs the test that passes: opens the app, keeps a screenshot, and completes.</summary>
    public async Task PassAsync(string title = "shows the submit button", ResolvedConfig? config = null)
    {
        await using var session = await StartAsync(title, config: config);
        await session.App.OpenAsync("/");
        await session.App.ScreenshotAsync("submit");
        session.Complete();
    }

    /// <summary>
    /// A whole run: its start and plan, the passing test, and its end, with <paramref name="reporters"/> listening. Returns what the process's report of this run
    /// said, with stderr of the run beside it.
    /// </summary>
    public async Task<(FinishedRun Finished, string Stderr)> RunAsync(
        IReadOnlyList<Reporter> reporters,
        TimeSpan? timeout = null,
        CancellationToken force = default,
        ResolvedConfig? config = null
    )
    {
        var stderr = new StringWriter();
        var original = Console.Error;
        Console.SetError(stderr);
        try
        {
            using var run = HostRun.Begin(reporters);
            await HostRun.StartedAsync(E2EConfig.Default(_output));
            HostRun.Planned(
                "web",
                [new DiscoveredTest("case", "E2E.Tests.Reporters", "ReporterRun", "shows the submit button", [])],
                new Dictionary<string, string>()
            );
            await PassAsync(config: config);
            await run.FinishAsync(timeout, force);
        }
        finally
        {
            Console.SetError(original);
        }

        return (await FinishedAsync(), stderr.ToString());
    }

    /// <summary>The run of this kit, as the process's report file read back.</summary>
    public async Task<FinishedRun> FinishedAsync() =>
        (await ReportFile.FinishedRunsAsync()).Single(run => run.ArtifactsRoot == Results);

    private sealed class ArtifactEngine
    {
        private string? _artifactsDir;

        /// <summary>The handle of this engine.</summary>
        public EngineHandle Handle =>
            EngineManifest.DefineEngine(
                new EngineSpec
                {
                    Name = "document",
                    Version = "test",
                    SpiVersion = EngineManifest.SpiVersion,
                    Platform = "document",
                    Observe = (context, options) =>
                        Task.FromResult(
                            EngineHandleWrap.SnapshotOf(
                                new Observation
                                {
                                    Route = "/",
                                    Roots =
                                    [
                                        new SemanticNode(
                                            new NodeRef("root", ""),
                                            Role: "document",
                                            Children:
                                            [
                                                new SemanticNode(
                                                    new NodeRef("submit", ""),
                                                    Role: "button",
                                                    Name: "Submit"
                                                ),
                                            ]
                                        ),
                                    ],
                                }
                            )
                        ),
                    Locate = (expression, context) =>
                        Task.FromResult<IReadOnlyList<SemanticNode>>(
                            E2E.LocatorResolver.Resolve(
                                new Observation
                                {
                                    Route = "/",
                                    Roots =
                                    [
                                        new SemanticNode(
                                            new NodeRef("root", ""),
                                            Role: "document",
                                            Children:
                                            [
                                                new SemanticNode(
                                                    new NodeRef("submit", ""),
                                                    Role: "button",
                                                    Name: "Submit"
                                                ),
                                            ]
                                        ),
                                    ],
                                },
                                expression,
                                expression.IncludeHidden
                            )
                        ),
                    Perform = (nodeRef, action, context) => Task.CompletedTask,
                    Actions =
                    [
                        .. EngineActionKinds.Locator.Where(kind =>
                            kind is not ("swipe" or "scrollIntoView" or "setInputFiles")
                        ),
                    ],
                    Session = new EngineSessionSpec { Open = (url, context) => Task.CompletedTask },
                    Artifacts = new EngineArtifactsSpec
                    {
                        Screenshot = async (label, context, _) =>
                        {
                            var relative = "screenshots/001-" + label + ".png";
                            Directory.CreateDirectory(Path.Combine(_artifactsDir!, "screenshots"));
                            await File.WriteAllBytesAsync(
                                    Path.Combine(_artifactsDir!, relative),
                                    [0x89, 0x50, 0x4E, 0x47],
                                    context.Signal
                                )
                                .ConfigureAwait(false);
                            return relative;
                        },
                    },
                    StartAttempt = context =>
                    {
                        _artifactsDir = context.ArtifactsDir;
                        return Task.CompletedTask;
                    },
                }
            );
    }
}
