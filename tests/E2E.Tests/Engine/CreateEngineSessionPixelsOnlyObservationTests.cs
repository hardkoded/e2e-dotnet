// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Helpers;

namespace E2E.Tests.Engine;

/// <summary>Upstream's <c>describe('createEngineSession pixels-only observation')</c> (<c>engine.test.ts</c>).</summary>
public sealed class CreateEngineSessionPixelsOnlyObservationTests
{
    private static ObservationPixels Pixels() => new(new byte[8], "image/png", 2, 2, 1);

    [Fact]
    public async Task Requires_explicit_fallback_permission_and_discards_stale_semantic_content()
    {
        EngineSnapshot raw = new(new SemanticNode(new NodeRef("root", "")), Snapshot.Viewport)
        {
            TreeUnavailable = true,
            Pixels = Pixels(),
        };
        var received = new List<ObserveOptions?>();
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(
                    EngineManifest.DefineEngine(
                        new EngineSpec
                        {
                            AppIdentity = (_, _) => "test-app",
                            Name = "toy",
                            Version = "1.0.0",
                            Platform = "toy",
                            Observe = (_, options) =>
                            {
                                received.Add(options);
                                return Task.FromResult(raw);
                            },
                        }
                    )
                ),
                TargetName = "toy",
            }
        );

        var refused = await Assert.ThrowsAsync<TestException>(() => session.ObserveAsync(Snapshot.Operation));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);

        var captured = await session.ObserveAsync(Snapshot.Operation, new ObserveOptions { PixelFallback = true });
        Assert.Equal(new ObserveOptions { PixelFallback = true }, received[^1]);
        Assert.Equal("pixels", captured.Kind);
        Assert.Null(captured.Tree);
        Assert.Equal(captured.Revision, captured.Root.Revision);

        raw = new EngineSnapshot(
            new SemanticNode(new NodeRef("root", ""), Children: [Snapshot.Node("stale", "Old control")]),
            Snapshot.Viewport
        )
        {
            TreeUnavailable = true,
            Pixels = Pixels(),
        };
        var stale = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(Snapshot.Operation, new ObserveOptions { PixelFallback = true })
        );
        Assert.Equal("INVALID_STATE", stale.Code);

        raw = new EngineSnapshot(new SemanticNode(new NodeRef("root", "")), Snapshot.Viewport)
        {
            TreeUnavailable = true,
        };
        var noPixels = await Assert.ThrowsAsync<TestException>(() =>
            session.ObserveAsync(Snapshot.Operation, new ObserveOptions { PixelFallback = true })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", noPixels.Code);
    }

    [Fact]
    public async Task Accepts_a_snapshot_with_no_nodes_and_pixels_a_vision_only_body_is_observable()
    {
        var pixels = new ObservationPixels(new byte[8], "image/png", 4, 2, 1);
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(
                    EngineManifest.DefineEngine(
                        new EngineSpec
                        {
                            AppIdentity = (_, _) => "test-app",
                            Name = "vision",
                            Version = "1.0.0",
                            Platform = "toy",
                            Observe = (_, _) => Task.FromResult(Snapshot.Of([], pixels: pixels)),
                        }
                    )
                ),
                TargetName = "desktop",
            }
        );

        var observation = await session.ObserveAsync(Snapshot.Operation, new ObserveOptions { Pixels = true });

        Assert.Equal("semantic", observation.Kind);
        Assert.Equal("root", observation.Tree!.Role);
        Assert.Empty(observation.Tree.Children ?? []);
        Assert.Same(pixels, observation.Pixels);
    }
}
