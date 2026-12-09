// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AppScreenshot;

/// <summary>
/// An engine session whose every screenshot is <see cref="Image"/>, recording the options each capture was asked for. Upstream's
/// <c>engineWith</c> (<c>app-screenshot.test.ts</c>) over <c>screenOver</c>: the session is wrapped as the runner wraps it, so a full page
/// on an engine that declares no <c>FullPageScreenshots</c> is refused before the engine is asked.
/// </summary>
internal sealed class ScreenshotSession : IEngineSession
{
    public const int ViewportWidth = 100;
    public const int ViewportHeight = 50;

    private static readonly (byte R, byte G, byte B) Red = (255, 0, 0);
    private static readonly (byte R, byte G, byte B) White = (255, 255, 255);

    private readonly string _artifactsDir;

    public ScreenshotSession(RgbaImage image, string artifactsDir)
    {
        Image = image;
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

    /// <summary>The attempt's target session over <paramref name="session"/>, as the runner builds it; <paramref name="fullPageScreenshots"/> is whether the engine declares the capability.</summary>
    public static ITargetSession Over(ScreenshotSession session, bool fullPageScreenshots) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions { Engine = Handle(session, fullPageScreenshots), TargetName = "fake" }
        );

    /// <summary>The engine that started <see cref="ScreenshotSession"/>: it declares what a screenshot needs.</summary>
    private static EngineHandle Handle(ScreenshotSession session, bool fullPageScreenshots) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "fake",
                Version = "0",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fake",
                FullPageScreenshots = fullPageScreenshots ? true : null,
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
                    Screenshot = (label, context, options) =>
                        options is null
                            ? session.ScreenshotArtifactAsync(label, context.Signal)
                            : session.ScreenshotArtifactAsync(label, options, context, context.Signal),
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

    public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken) =>
        WriteAsync(label, null);

    public Task<string> ScreenshotArtifactAsync(
        string? label,
        EngineScreenshotOptions options,
        OperationContext context,
        CancellationToken cancellationToken
    ) => WriteAsync(label, options);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<string> WriteAsync(string? label, EngineScreenshotOptions? options)
    {
        Asked.Add(options);
        var relative = $"screenshots/{Asked.Count:D3}{(label is null ? "" : "-" + label)}.png";
        await File.WriteAllBytesAsync(Path.Combine(_artifactsDir, relative), ImageOps.EncodePng(Image));
        return relative;
    }
}
