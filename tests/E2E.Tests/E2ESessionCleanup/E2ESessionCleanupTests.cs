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
                    Definition = engine.Engine,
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

        /// <summary>This engine.</summary>
        public Engine<object> Engine =>
            TestEngines.Of(
                "document",
                () =>
                {
                    Volatile.Write(ref _disposedLatch, 0);
                    return new EngineSessionHandle
                    {
                        Observe = (_, _) =>
                            Task.FromResult(
                                new EngineSnapshot(
                                    new SemanticNode(new NodeRef("root", ""), Role: "document"),
                                    new E2E.Reports.ViewportSize { Width = 0, Height = 0 }
                                )
                            ),
                        Artifacts = new EngineArtifacts
                        {
                            Screenshot = (_, _) =>
                                Task.FromException<Blob>(
                                    new EngineException(
                                        "UNSUPPORTED_CAPABILITY",
                                        "screenshots is not supported by this engine."
                                    )
                                ),
                            StartVideo = _ =>
                                Task.FromException(new InvalidOperationException("the video would not start")),
                            StopVideo = _ => Task.FromResult<IReadOnlyList<VideoSegment>>([]),
                        },
                        Dispose = _ =>
                        {
                            // The session this stands for was disposed once, however the cleanup endings repeat.
                            if (Interlocked.Exchange(ref _disposedLatch, 1) == 0)
                            {
                                Disposed++;
                            }

                            return Task.CompletedTask;
                        },
                    };
                },
                platform: "document",
                version: "test"
            );
    }
}
