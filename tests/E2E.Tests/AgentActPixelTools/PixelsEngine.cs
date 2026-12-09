// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.AgentActPixelTools;

/// <summary>
/// An engine over another that declares <see cref="EngineCapabilities.Screenshot"/> and answers with a generated 1280 by 720 PNG that changes
/// after every action, so a fresh capture differs from the one before. With <see cref="TreeUnavailable"/> its looks that ask for the pixel
/// fallback answer with no tree and the screen's pixels, as upstream's <c>kind: 'pixels'</c> observation does.
/// </summary>
internal sealed class PixelsEngine
{
    private int _shots;
    private string? _route;

    // The image the screen shows now: it changes after an action, so a look that asks for pixels settles on the same one until then.
    private EngineScreenshot? _current;

    public PixelsEngine(IEngine inner)
    {
        var innerHandle = E2E.Engine.EngineHandleAdapter.ToHandle(inner);
        Handle = EngineHandleWrap.Wrap(innerHandle, spec => spec with { Observe = async (context, options) =>
                {
                    lock (Looks)
                    {
                        Looks.Add(options);
                    }

                    if (TreeUnavailable && (options?.PixelFallback == true || IgnoresPixelFallback))
                    {
                        return new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Children: []),
                            new ViewportSize { Width = 0, Height = 0 }
                        )
                        {
                            Location = _route,
                            TreeUnavailable = true,
                            Pixels = WithholdPixels ? null : PixelsOf(Capture()),
                            MaskedRegionCount = WithholdPixels ? null : 0,
                        };
                    }

                    var snapshot = await innerHandle.Observe!(context, options).ConfigureAwait(false);
                    if (options?.Pixels != true)
                    {
                        return snapshot;
                    }

                    try
                    {
                        return snapshot with { Pixels = PixelsOf(Capture()), MaskedRegionCount = 0 };
                    }
                    catch (EngineException ex) when (ex.Code == EngineErrorCodes.UnsupportedCapability)
                    {
                        // An engine that captures no more pixels answers the look without any.
                        return snapshot;
                    }
                }, Perform = (nodeRef, action, context) =>
                {
                    Changed();
                    return innerHandle.Perform!(nodeRef, action, context);
                }, Keyboard = innerHandle.Keyboard is { } keyboard
                    ? keyboard with
                    {
                        Type = keyboard.Type is null
                            ? null
                            : async (text, replace, context) =>
                            {
                                Changed();
                                await keyboard.Type(text, replace, context).ConfigureAwait(false);
                            },
                        Press = keyboard.Press is null
                            ? null
                            : async (key, context) =>
                            {
                                Changed();
                                await keyboard.Press(key, context).ConfigureAwait(false);
                            },
                    }
                    : null, Session = innerHandle.Session is { } session
                    ? session with
                    {
                        Open = session.Open is null
                            ? null
                            : async (url, context) =>
                            {
                                _route = E2E.Internal.Routes.LocationOf(url);
                                await session.Open(url, context).ConfigureAwait(false);
                            },
                    }
                    : null, Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (label, context, _) =>
                        Task.FromException<string>(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "screenshots is not supported by this engine."
                            )
                        ),
                } });
    }

    /// <summary>The handle of this engine, over the inner engine's.</summary>
    public EngineHandle Handle { get; }

    /// <summary>Whether a look that asks for the pixel fallback finds the semantic tree unreadable.</summary>
    public bool TreeUnavailable { get; set; }

    /// <summary>Whether the unreadable look answers with no tree even when it did not ask for the pixel fallback, as upstream's fake engines do.</summary>
    public bool IgnoresPixelFallback { get; set; }

    /// <summary>Whether the unreadable look answers without pixels, as an engine that cannot prove the screen masked does.</summary>
    public bool WithholdPixels { get; set; }

    /// <summary>The number of screenshots the engine takes before it captures no more, as an engine that loses its pixels does. Unlimited by default.</summary>
    public int ShotsBeforeLoss { get; set; } = int.MaxValue;

    /// <summary>The engine loses its pixels from now on, as upstream's fake engine does after the model's first turn.</summary>
    public void LosePixels()
    {
        ShotsBeforeLoss = Shots;
        Changed();
    }

    /// <summary>The options of every look the engine answered, in order: what the runtime asked each one for.</summary>
    public List<ObserveOptions?> Looks { get; } = [];

    /// <summary>The number of screenshots the engine took.</summary>
    public int Shots => Volatile.Read(ref _shots);

    /// <summary>The screen changed, as an action does: the next capture is a fresh image.</summary>
    private void Changed() => Volatile.Write(ref _current, null);

    private EngineScreenshot Capture()
    {
        if (Volatile.Read(ref _current) is { } shown)
        {
            return shown;
        }

        if (Shots >= ShotsBeforeLoss)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "this engine captures no more pixels",
                retryable: false
            );
        }

        var shade = (byte)(40 * Interlocked.Increment(ref _shots) % 250);
        var data = new byte[1280 * 720 * 4];
        for (var at = 0; at < data.Length; at += 4)
        {
            data[at] = shade;
            data[at + 1] = 90;
            data[at + 2] = 200;
            data[at + 3] = 255;
        }

        var fresh = new EngineScreenshot(ImageOps.EncodePng(new RgbaImage(1280, 720, data)), 1, 0);
        Volatile.Write(ref _current, fresh);
        return fresh;
    }

    private static ObservationPixels PixelsOf(EngineScreenshot shot) =>
        new(shot.Png, "image/png", 1280, 720, shot.Scale, shot.Scroll);
}
