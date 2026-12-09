// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.Agent;

/// <summary>
/// A document engine that declares screenshots. <c>shot</c> makes the picture of the nth capture; without it
/// the engine declares the capture and cannot produce it, as an engine that captures no pixels does. The picture
/// covers as many regions as the newest observation listed secure nodes, as a web page whose secure fields are all masked does.
/// </summary>
internal sealed class ScreenshotEngine
{
    private readonly EngineHandle _inner;
    private readonly Func<int, byte[]>? _shot;
    private int _screenshots;
    private int _files;
    private int _secure;
    private string? _artifactsDir;

    public ScreenshotEngine(DocumentWorld world, Func<int, byte[]>? shot = null)
    {
        _shot = shot;
        _inner = E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(world));
        Handle = EngineHandleWrap.Wrap(_inner, spec => spec with { Observe = async (context, options) =>
                {
                    var snapshot = await _inner.Observe!(context, options).ConfigureAwait(false);
                    _secure = LocatorResolver.Walk([snapshot.Root]).Count(node => node.States?.Secure == true);
                    if (options?.Pixels == true && _shot is not null)
                    {
                        var png = Capture();
                        var (width, height) = E2E.Pixels.ReadPngSize(png) ?? (0, 0);
                        return snapshot with
                        {
                            Pixels = new ObservationPixels(png, "image/png", width, height, 1),
                            MaskedRegionCount = _secure,
                        };
                    }

                    return snapshot;
                }, Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = async (label, context, _) =>
                    {
                        if (_shot is null || _artifactsDir is null)
                        {
                            throw new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "screenshots is not supported by this engine."
                            );
                        }

                        var relative = $"screenshots/{Interlocked.Increment(ref _files):000}-{label}.png";
                        var file = Path.Combine(_artifactsDir, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                        await File.WriteAllBytesAsync(file, Capture(), context.Signal).ConfigureAwait(false);
                        return relative;
                    },
                }, StartAttempt = context =>
                {
                    _artifactsDir = context.ArtifactsDir;
                    _files = 0;
                    EngineHandleWrap.BindStart(_inner, context);
                    return _inner.StartAttempt!(context);
                } });
    }

    /// <summary>The handle of this engine, over the document engine's.</summary>
    public EngineHandle Handle { get; }

    public int Screenshots => Volatile.Read(ref _screenshots);

    /// <summary>A white PNG of one shade, so two captures with different shades differ in their bytes.</summary>
    public static byte[] Png(byte shade = 255, int width = 4, int height = 2)
    {
        var data = new byte[width * height * 4];
        for (var at = 0; at < data.Length; at += 4)
        {
            data[at] = data[at + 1] = data[at + 2] = shade;
            data[at + 3] = 255;
        }

        return ImageOps.EncodePng(new RgbaImage(width, height, data));
    }

    private byte[] Capture() => _shot!(Interlocked.Increment(ref _screenshots));
}
