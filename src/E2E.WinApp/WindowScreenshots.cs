// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.WinApp;

/// <summary>The captured BGRA pixels become an RGBA PNG.</summary>
public static class WindowScreenshots
{
    /// <summary>Encodes the capture as a PNG.</summary>
    public static byte[] Render(RawScreenshot shot)
    {
        ArgumentNullException.ThrowIfNull(shot);
        if (shot.Bgra.Length != shot.Width * shot.Height * 4)
        {
            throw new InvalidDataException(
                $"the capture has {shot.Bgra.Length} bytes for {shot.Width}x{shot.Height}; expected four per pixel"
            );
        }

        return PngEncoder.Encode(ToRgba(shot), shot.Width, shot.Height);
    }

    /// <summary>The capture's pixels in RGBA order, opaque: a window capture carries no alpha worth keeping.</summary>
    public static byte[] ToRgba(RawScreenshot shot)
    {
        ArgumentNullException.ThrowIfNull(shot);
        var source = shot.Bgra;
        var rgba = new byte[source.Length];
        for (var at = 0; at + 3 < source.Length; at += 4)
        {
            rgba[at] = source[at + 2];
            rgba[at + 1] = source[at + 1];
            rgba[at + 2] = source[at];
            rgba[at + 3] = 255;
        }

        return rgba;
    }
}
