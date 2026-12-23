// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AppScreenshot;

/// <summary>
/// An engine session whose every screenshot is <see cref="Image"/>, recording the options each capture was asked for. Upstream's
/// <c>engineWith</c> (<c>app-screenshot.test.ts</c>) over <c>screenOver</c>: the session is wrapped as the runner wraps it, so a full page
/// is refused by the engine itself, as an engine that cannot take one does, unless <c>fullPage</c> is set.
/// </summary>
internal sealed class ScreenshotSession : IEngineSession
{
    public const int ViewportWidth = 100;
    public const int ViewportHeight = 50;

    private static readonly (byte R, byte G, byte B) Red = (255, 0, 0);
    private static readonly (byte R, byte G, byte B) White = (255, 255, 255);

    private readonly string _artifactsDir;
    private readonly bool _fullPage;

    public ScreenshotSession(RgbaImage image, string artifactsDir, bool fullPage = false)
    {
        Image = image;
        _fullPage = fullPage;
        _artifactsDir = artifactsDir;
    }

    /// <summary>What every capture shows.</summary>
    public RgbaImage Image { get; }

    /// <summary>The options of every capture, in order: null for a plain one.</summary>
    public List<EngineScreenshotOptions?> Asked { get; } = [];

    public string Route => "/";

    /// <summary>The viewport at <paramref name="scale"/> image pixels per CSS pixel, white, with <paramref name="box"/> (in CSS pixels) red.</summary>
    public static RgbaImage ScreenImage(int scale, BoundingBox box)
    {
        var width = ViewportWidth * scale;
        var height = ViewportHeight * scale;
        var data = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var inside =
                    x >= box.X * scale
                    && x < (box.X + box.Width) * scale
                    && y >= box.Y * scale
                    && y < (box.Y + box.Height) * scale;
                var (r, g, b) = inside ? Red : White;
                var at = ((y * width) + x) * 4;
                data[at] = r;
                data[at + 1] = g;
                data[at + 2] = b;
                data[at + 3] = 255;
            }
        }

        return new RgbaImage(width, height, data);
    }

    /// <summary>The attempt's target session over <paramref name="session"/>, as the runner builds it.</summary>
    public static ITargetSession Over(ScreenshotSession session) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(Handle(session)),
                TargetName = "fake",
                ArtifactsDir = session._artifactsDir,
            }
        );

    /// <summary>The engine that started <see cref="ScreenshotSession"/>: it declares what a screenshot needs.</summary>
    private static EngineHandle Handle(ScreenshotSession session) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "0",
                Platform = "fake",
                Observe = (context, options) =>
                    Task.FromResult(
                        EngineHandleWrap.SnapshotOf(
                            new Observation
                            {
                                Route = "/",
                                Roots = [],
                                Viewport = new TraceViewport(ViewportWidth, ViewportHeight),
                            }
                        )
                    ),
                Locate = (expression, context) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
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
                    Screenshot = (options, context) => session.CaptureAsync(options),
                },
            }
        );

    public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => Task.FromResult<IReadOnlyList<SemanticNode>>([]);

    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        Task.FromResult(
            new Observation
            {
                Route = "/",
                Roots = [],
                Viewport = new TraceViewport(ViewportWidth, ViewportHeight),
            }
        );

    public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new EngineScreenshot(ImageOps.EncodePng(Image), 1));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task<Blob> CaptureAsync(EngineScreenshotOptions? options)
    {
        Asked.Add(options);
        if (options?.FullPage == true && !_fullPage)
        {
            throw new EngineException("UNSUPPORTED_CAPABILITY", "engine fake cannot capture the whole page");
        }

        return Task.FromResult(Blob.FromBytes(ImageOps.EncodePng(Image), "image/png"));
    }
}
