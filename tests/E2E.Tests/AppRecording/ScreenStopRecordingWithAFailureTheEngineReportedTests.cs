// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.AppRecording;

/// <summary>
/// <c>describe('screen.stopRecording with a failure the engine reported')</c> of upstream <c>tests/unit/app-recording.test.ts</c>: the stop saves
/// and registers the recording before it surfaces a pending <c>error</c> event, which then fails the step.
/// </summary>
public sealed class ScreenStopRecordingWithAFailureTheEngineReportedTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-app-recording-failure-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Saves_and_registers_the_recording_then_fails_the_step_with_the_failure()
    {
        var pending = new PendingErrors();
        var broke = new InvalidOperationException("unhandled alert dialog: saved");
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = new EngineSessionHandle
                {
                    Artifacts = new EngineArtifacts
                    {
                        Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1, 2, 3], "image/png")),
                        StartVideo = _ => Task.CompletedTask,
                        StopVideo = _ =>
                        {
                            pending.Report(broke);
                            return Task.FromResult<IReadOnlyList<VideoSegment>>([
                                new VideoFile
                                {
                                    Data = Blob.FromBytes("webm"u8.ToArray(), "video/webm"),
                                    StartedAt = "2026-12-12T10:00:00.000Z",
                                },
                            ]);
                        },
                    },
                    Dispose = _ => Task.CompletedTask,
                },
                EngineName = "toy",
                TargetName = "toy",
                ArtifactsDir = _dir,
                Pending = pending,
            }
        );
        var registered = new List<(ArtifactKind Kind, string Path)>();
        var sink = new Sink(_dir, registered);
        var steps = new StepRecorder("attempt");
        var app = new App(session, null, () => CancellationToken.None, steps, false, "toy")
        {
            Recordings = new SessionRecordings(session, "toy"),
            SinkOf = () => sink,
            ArtifactsDir = _dir,
        };

        var screen = new Screen(
            _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
            (_, _, _) => Task.CompletedTask,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1)
        )
        {
            Lifecycle = app,
        };

        await screen.StartRecordingAsync(new RecordingOptions { Name = "span" });
        Assert.Same(broke, await Assert.ThrowsAsync<InvalidOperationException>(() => screen.StopRecordingAsync()));
        Assert.Equal([(ArtifactKind.Video, Path.Combine("recordings", "001-span.webm"))], registered);
        Assert.Equal("webm", File.ReadAllText(Path.Combine(_dir, "recordings", "001-span.webm")));
        var stop = steps.Completed()[^1];
        Assert.Equal("screen.stopRecording", stop.Api);
        Assert.Equal(StepStatus.Failed, stop.Status);
        Assert.Equal(["artifact-1"], stop.Artifacts);
    }

    private sealed class Sink(string dir, List<(ArtifactKind Kind, string Path)> registered) : IArtifactSink
    {
        public string Dir => dir;

        public string Register(ArtifactKind kind, string relativePath, ArtifactRegistration? registration = null)
        {
            registered.Add((kind, relativePath));
            return "artifact-" + registered.Count;
        }

        public string Link(string url, ArtifactLink link) => "link";
    }
}
