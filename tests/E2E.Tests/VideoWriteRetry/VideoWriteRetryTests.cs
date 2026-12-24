// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.VideoWriteRetry;

/// <summary>
/// .NET-only (no upstream <c>it</c>): the session keeps the segments an engine's stop handed over when writing them into the attempt's
/// <c>video</c> directory failed, so a retried stop still reports them. An engine that finalized a recording has cleared its recorder, and
/// a second stop would find nothing.
/// </summary>
public sealed class VideoWriteRetryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-video-retry-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private (ITargetSession Session, Func<int> Stops) FailingWriteSession()
    {
        var file = Path.Combine(_dir, "engine.webm");
        File.WriteAllText(file, "video bytes");
        var stops = 0;
        var reads = 0;
        var blob = Blob.FromSource(
            () =>
            {
                if (Interlocked.Increment(ref reads) == 1)
                {
                    throw new IOException("disk went away");
                }

                return File.OpenRead(file);
            },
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
                    {
                        // The engine's recorder hands its segments over once.
                        return Task.FromResult<IReadOnlyList<VideoSegment>>(
                            Interlocked.Increment(ref stops) == 1
                                ? [new VideoFile { Data = blob, StartedAt = "2026-09-28T10:00:00.000Z" }]
                                : []
                        );
                    },
                },
            }
        );
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(handle),
                TargetName = "t",
                ArtifactsDir = Path.Combine(_dir, "attempt"),
            }
        );

        return (session, () => Volatile.Read(ref stops));
    }

    [Fact]
    public async Task Writes_the_segments_a_failed_stop_already_collected_on_the_next_stop()
    {
        var (session, stops) = FailingWriteSession();

        await Assert.ThrowsAnyAsync<Exception>(() => session.Artifacts.StopVideo!(OperationContext.Test));
        var segments = await session.Artifacts.StopVideo!(OperationContext.Test);

        var written = Assert.IsType<SessionVideoSegmentFile>(Assert.Single(segments));
        Assert.Equal("video bytes", File.ReadAllText(Path.Combine(_dir, "attempt", written.Path)));
        Assert.Equal(1, stops());
    }

    [Fact]
    public async Task Stops_a_new_recording_through_the_engine_instead_of_returning_the_one_whose_write_failed()
    {
        var (session, stops) = FailingWriteSession();

        await Assert.ThrowsAnyAsync<Exception>(() => session.Artifacts.StopVideo!(OperationContext.Test));
        await session.Artifacts.StartVideo!(OperationContext.Test);

        Assert.Empty(await session.Artifacts.StopVideo!(OperationContext.Test));
        Assert.Equal(2, stops());
    }
}
