// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core;

// Where SpringBoard's elements are when an iOS device is turned, for each way to read them. Upstream's `facing.rs`.

/// <summary>An element of a tree that has a frame which can be moved. .NET-only: upstream passes <c>&amp;mut Rect</c>.</summary>
internal interface IFramed : INested
{
    Rect Frame { get; set; }
}

internal static class Facing
{
    /// <summary>
    /// Turns the frames of SpringBoard into the interface's, as an app's are. They come in the order of the tree, with their
    /// depth. A system alert is drawn as the app below it is turned, but its window may be listed as on the screen held
    /// upright. Each window that fills the screen shows by its shape which it is: iOS turns the application above them, and
    /// the home screen of an iPad, apart from the rest. Upside down, which only an iPad turns, every window is listed as on
    /// the screen held upright, and its shape does not tell.
    /// </summary>
    public static void FaceUser(IEnumerable<IFramed> frames, Orientation orientation, ViewportSize upright)
    {
        if (orientation == Orientation.Portrait)
        {
            return;
        }

        if (orientation == Orientation.PortraitUpsideDown)
        {
            foreach (var element in frames)
            {
                element.Frame = FacingUser(element.Frame, orientation, upright);
            }

            return;
        }

        var turn = false;
        foreach (var element in frames)
        {
            if (element.Depth <= 1)
            {
                turn =
                    Shaped(element.Frame, upright.Width, upright.Height)
                    || (turn && !Shaped(element.Frame, upright.Height, upright.Width));
            }

            if (turn)
            {
                element.Frame = FacingUser(element.Frame, orientation, upright);
            }
        }

        // Some windows are listed in pixels, so what counts is the proportion.
        static bool Shaped(Rect frame, double width, double height) =>
            !frame.IsEmpty && Math.Abs((frame.Width * height / (frame.Height * width)) - 1.0) < 0.01;
    }

    /// <summary>A frame of the screen held upright, where the user sees it.</summary>
    private static Rect FacingUser(Rect frame, Orientation orientation, ViewportSize size)
    {
        var (x, y, width, height) = frame;
        return orientation switch
        {
            Orientation.PortraitUpsideDown => frame with { X = size.Width - x - width, Y = size.Height - y - height },
            Orientation.LandscapeLeft => new Rect(y, size.Width - x - width, height, width),
            Orientation.LandscapeRight => new Rect(size.Height - y - height, x, height, width),
            _ => frame,
        };
    }
}
