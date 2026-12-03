// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.MacOs;

/// <summary>The window's own chrome: the title-bar buttons it names, the band they sit in, and the controls macOS puts there. Upstream's <c>snapshot/chrome.rs</c>.</summary>
internal static partial class Snapshot
{
    /// <summary>The title-bar buttons a window names as its own; null when it names none, so the walk falls back to their subrole.</summary>
    internal static List<Element>? WindowChrome(Element window)
    {
        var buttons = new List<Element>();
        foreach (var name in new[] { "AXCloseButton", "AXMinimizeButton", "AXZoomButton", "AXFullScreenButton" })
        {
            if (window.ElementAttribute(name) is { } button)
            {
                buttons.Add(button);
            }
        }

        return buttons.Count == 0 ? null : buttons;
    }

    /// <summary>The band of the screen the title-bar buttons sit in, from the top of the highest to the bottom of the lowest.</summary>
    internal static (double Top, double Bottom)? TitleBarBand(List<Element> buttons)
    {
        var frames = buttons
            .Select(button => button.Frame())
            .OfType<(double X, double Y, double Width, double Height)>()
            .ToList();
        if (frames.Count == 0)
        {
            return null;
        }

        return (frames.Min(frame => frame.Y), frames.Max(frame => frame.Y + frame.Height));
    }

    /// <summary>
    /// Whether a direct child of the window is a control macOS put in its title bar, beside the close button: a menu button
    /// whose middle lies in the band the title-bar buttons sit in, under one of the windows macOS draws there (<paramref name="drawn"/>).
    /// macOS 27 adds a "Window sharing" one while the window is recorded or shared, drawn as a small window of the app's
    /// own; its title is localized and it carries no identifier. A menu button of the app's own has no window of its own,
    /// so it stays wherever it sits. <paramref name="drawn"/> is asked only for a menu button in the band.
    /// </summary>
    internal static bool SystemTitleBarControl(
        bool directChild,
        string axRole,
        Rect? bounds,
        (double Top, double Bottom)? band,
        Func<List<Rect>> drawn
    )
    {
        if (bounds is not { } box || band is not { } limits)
        {
            return false;
        }

        var centerX = box.X + (box.Width / 2.0);
        var middle = box.Y + (box.Height / 2.0);
        if (!directChild || axRole != "AXMenuButton" || middle < limits.Top || middle > limits.Bottom)
        {
            return false;
        }

        return drawn()
            .Any(window =>
                centerX >= window.X
                && centerX <= window.X + window.Width
                && middle >= window.Y
                && middle <= window.Y + window.Height
            );
    }
}
