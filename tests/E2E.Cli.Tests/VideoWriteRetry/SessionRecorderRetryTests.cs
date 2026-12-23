// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.SessionTools;
using E2E.Engine;

namespace E2E.Cli.Tests.VideoWriteRetry;

/// <summary>
/// .NET-only (no upstream <c>it</c>): <c>stop_recording</c> retried after the session failed to write the engine's finalized video still
/// saves it. The engine hands its segments over once, so the session keeps them for the retry (<c>EngineSession._unwrittenVideos</c>).
/// </summary>
public sealed class SessionRecorderRetryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-recorder-retry-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Saves_the_video_on_a_second_stop_recording_after_writing_it_failed()
    {
        var file = Path.Combine(_dir, "engine.webm");
        await File.WriteAllTextAsync(file, "video bytes");
        var stops = 0;
        var reads = 0;
        var blob = Blob.FromSource(
            () => Interlocked.Increment(ref reads) == 1 ? throw new IOException("disk went away") : File.OpenRead(file),
            size: 11,
            type: "video/webm"
        );
        var handle = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "video",
                Version = "test",
                Platform = "video",
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new E2E.Reports.ViewportSize { Width = 0, Height = 0 }
                        )
                    ),
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (_, _) => Task.FromResult(Blob.FromBytes([1], "image/png")),
                    StartVideo = _ => Task.CompletedTask,
                    StopVideo = _ =>
                        Task.FromResult<IReadOnlyList<VideoSegment>>(
                            Interlocked.Increment(ref stops) == 1
                                ? [new VideoFile { Data = blob, StartedAt = "2026-09-28T10:00:00.000Z" }]
                                : []
                        ),
                },
            }
        );
        var attemptDir = Path.Combine(_dir, "attempt");
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(handle),
                TargetName = "t",
                ArtifactsDir = attemptDir,
            }
        );
        var outDir = Path.Combine(_dir, "recordings");
        using var recordings = new SessionRecorder(
            token => session.Artifacts.StartVideo!(OperationContext.Test with { Signal = token }),
            token => session.Artifacts.StopVideo!(OperationContext.Test with { Signal = token }),
            attemptDir,
            outDir,
            TimeSpan.FromSeconds(10),
            () => false
        );
        await recordings.StartAsync("login");

        await Assert.ThrowsAnyAsync<Exception>(() => recordings.StopAsync());
        Assert.True(recordings.IsRecording);
        var finished = await recordings.StopAsync();

        var saved = Assert.Single(finished!.Files);
        Assert.Equal("video bytes", await File.ReadAllTextAsync(saved));
        Assert.False(recordings.IsRecording);
        Assert.Equal(1, Volatile.Read(ref stops));
    }
}
