// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using CoreRect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.ScrollTo;

/// <summary>.NET-only helpers for the device-surface tests of <c>scroll-to.test.ts</c>.</summary>
internal static class ScrollToHelpers
{
    public static ScreenFixture Scrolled(double offset) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Rect is { } rect && rect.Y > 100
                        ? node with
                        {
                            Rect = rect with { Y = rect.Y - offset },
                        }
                        : node
                ),
            ],
        };

    public static ScreenFixture ListAt(double offset, bool hiddenBelow)
    {
        var baseScreen = Scrolled(offset);
        return baseScreen with
        {
            Nodes =
            [
                .. baseScreen.Nodes.Select(node =>
                    node.Label == "Scroller" ? node with { Scrollable = true, HiddenBelow = hiddenBelow } : node
                ),
            ],
        };
    }

    public static void Screens(Harness h, params ScreenFixture[] list)
    {
        var taken = 0;
        h.Fake.Respond("snapshot", () => list[Math.Min(taken++, list.Length - 1)]);
    }

    public static async Task DriveUntil(Task task, TestClock clock, int maxMs = 30_000, int stepMs = 10)
    {
        var elapsed = 0;
        while (!task.IsCompleted && elapsed < maxMs)
        {
            clock.Advance(stepMs);
            elapsed += stepMs;
            await Task.Delay(1).ConfigureAwait(false);
        }

        if (!task.IsCompleted)
        {
            throw new TimeoutException($"the task did not finish within {maxMs} ms of clock advance");
        }
    }

    public static async Task<Exception?> CaptureFailure(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }
}
