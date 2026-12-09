// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;

namespace E2E.Tests.E2ESessionCleanup;

/// <summary>.NET-only: a session that fails to start after its engine started releases the engine session.</summary>
public sealed class E2ESessionCleanupTests
{
    [Fact]
    public async Task Disposes_the_started_engine_session_when_the_start_fails_afterwards()
    {
        var engine = new CountingEngine();

        // A video somebody asked for fails the start once the engine is up; the engine-to-session adapter reports its plain exception as ENGINE_FAILURE.
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    EngineHandle = engine.Handle,
                    TestTitle = "cleanup > case",
                    Video = new ResolvedRecording(RecordingMode.On, RecordingSource.Target),
                }
            )
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.IsType<InvalidOperationException>(error.InnerException);

        Assert.Equal(1, engine.Disposed);
    }

    private sealed class CountingEngine
    {
        private int _disposedLatch;

        public int Disposed { get; set; }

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
                            new EngineSnapshot(
                                new SemanticNode(new NodeRef("root", ""), Role: "document"),
                                new E2E.Reports.ViewportSize { Width = 0, Height = 0 }
                            )
                        ),
                    Artifacts = new EngineArtifactsSpec
                    {
                        Screenshot = (label, context, _) =>
                            Task.FromException<string>(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "screenshots is not supported by this engine."
                                )
                            ),
                        StartVideo = context =>
                            Task.FromException(new InvalidOperationException("the video would not start")),
                        StopVideo = context => Task.FromResult<IReadOnlyList<VideoSegment>>([]),
                    },
                    StartAttempt = context =>
                    {
                        Volatile.Write(ref _disposedLatch, 0);
                        return Task.CompletedTask;
                    },
                    EndAttempt = context =>
                    {
                        // The session this stands for was disposed once, however the cleanup endings repeat.
                        if (Interlocked.Exchange(ref _disposedLatch, 1) == 0)
                        {
                            Disposed++;
                        }

                        return Task.CompletedTask;
                    },
                }
            );
    }
}
