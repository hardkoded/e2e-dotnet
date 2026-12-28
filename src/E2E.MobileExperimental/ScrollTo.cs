// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>What the content's frames say, on a device that sees them. Upstream's <c>EdgeDevice.frames</c>.</summary>
internal interface IEdgeFrames
{
    Task<bool> CameToRest(double limitMs);

    bool? ShowsEdge();
}

/// <summary>What <see cref="ScrollTo.DragToEdge"/> drives. Upstream's <c>EdgeDevice</c>.</summary>
internal interface IEdgeDevice
{
    double HoldMs { get; }

    double DragLength { get; }

    bool Springs { get; }

    IEdgeFrames? Frames { get; }

    Task Drag(int count);

    Task<string?> Read();

    double RemainingMs();

    Task Wait(double ms);
}

/// <summary>Upstream's <c>scroll-to.ts</c>.</summary>
internal static class ScrollTo
{
    /// <summary>Upstream's <c>MAX_EDGE_DRAGS</c>.</summary>
    private const int MaxEdgeDrags = 3;

    /// <summary>Upstream's <c>MOST_BOUNCE</c>.</summary>
    private const double MostBounce = 0.55;

    /// <summary>Upstream's <c>BOUNCE_CAP_MS</c>.</summary>
    private const double BounceCapMs = 1_500;

    /// <summary>Upstream's <c>BOUNCE_POLL_MS</c>.</summary>
    private const double BouncePollMs = 100;

    /// <summary>Upstream's <c>REST_CAP_MS</c>.</summary>
    private const double RestCapMs = 2_000;

    /// <summary>Upstream's <c>RESTLESS_ROLES</c>.</summary>
    private static readonly HashSet<string> s_restlessRoles = ["progressbar", "status"];

    /// <summary>Upstream's <c>EDGE_DIRECTION</c>.</summary>
    public static ScrollDirection EdgeDirection(ScrollEdge edge) =>
        edge switch
        {
            ScrollEdge.Top => ScrollDirection.Up,
            ScrollEdge.Bottom => ScrollDirection.Down,
            ScrollEdge.Left => ScrollDirection.Left,
            _ => ScrollDirection.Right,
        };

    public static async Task DragToEdge(IEdgeDevice device, string? before, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        var clock = time ?? TimeProvider.System;
        var last = before;
        var drags = 0;
        var readMs = 0.0;
        var dragMs = device.HoldMs;
        var doubted = false;
        for (var passes = 0; ; passes++)
        {
            var count = doubted ? 1 : Math.Min(passes + 1, MaxEdgeDrags);
            if (passes > 0 && device.RemainingMs() < readMs + (dragMs * count))
            {
                var reason = last is null
                    ? FormattableString.Invariant(
                        $"the screen was read with nodes left out (the tree was cut) after {drags} drags, so the edge could not be confirmed"
                    )
                    : FormattableString.Invariant(
                        $"the content was still moving after {drags} drags when the budget ran out"
                    );
                throw new EngineException(EngineErrorCodes.OperationTimeout, reason, retryable: false);
            }

            var dragStarted = clock.GetTimestamp();
            await device.Drag(count).ConfigureAwait(false);
            drags += count;
            var readStarted = clock.GetTimestamp();
            dragMs = Math.Max(device.HoldMs, clock.GetElapsedTime(dragStarted, readStarted).TotalMilliseconds / count);
            var after = await device.Read().ConfigureAwait(false);
            var still = true;
            readMs = clock.GetElapsedTime(readStarted).TotalMilliseconds;
            var frames = device.Frames;
            var atEdge = frames?.ShowsEdge();
            var moreAhead = !device.Springs && atEdge == false;
            if (
                after == last
                    ? !moreAhead || doubted
                    : atEdge == true || (!moreAhead && Bounces(last, after, device.DragLength * MostBounce))
            )
            {
                var waitMs = Math.Min(RestCapMs, device.RemainingMs() - readMs);
                if (frames is not null && waitMs > 0 && await frames.CameToRest(waitMs).ConfigureAwait(false))
                {
                    after = await device.Read().ConfigureAwait(false);
                }
                else if (frames is not null || after != last)
                {
                    (after, still) = await ReadStill(device, after, readMs, clock).ConfigureAwait(false);
                }
            }

            if (still && after is not null && after == last)
            {
                if (doubted || frames?.ShowsEdge() != false)
                {
                    return;
                }

                doubted = true;
            }
            else
            {
                doubted = false;
            }

            last = after;
        }
    }

    public static string RegionSignature(IReadOnlyList<ProjectedNode> index, Rect region)
    {
        ArgumentNullException.ThrowIfNull(index);
        var lines = new List<string>();
        foreach (var entry in index)
        {
            var node = entry.Node;
            if (Nodes.RectOf(node) is not { } rect || (node.Role is not null && s_restlessRoles.Contains(node.Role)))
            {
                continue;
            }

            if (rect.X >= region.X + region.Width || rect.X + rect.Width <= region.X)
            {
                continue;
            }

            if (rect.Y >= region.Y + region.Height || rect.Y + rect.Height <= region.Y)
            {
                continue;
            }

            var box = string.Join(
                ',',
                new[] { rect.X, rect.Y, rect.Width, rect.Height }.Select(value =>
                    Math.Floor(value + 0.5).ToString(CultureInfo.InvariantCulture)
                )
            );
            lines.Add(
                string.Join(
                    '\0',
                    node.Role ?? "",
                    node.Name ?? "",
                    node.Text ?? "",
                    node.Value ?? "",
                    node.TestId ?? "",
                    box
                )
            );
        }

        return string.Join('\n', lines);
    }

    public static bool? ShowsEdge(IReadOnlyList<ProjectedNode> index, Rect region, ScrollEdge edge)
    {
        if (edge is ScrollEdge.Left or ScrollEdge.Right)
        {
            return null;
        }

        var box = Nodes.ScrollBoxAt(index, Support.CentreOf(region), EdgeDirection(edge));
        if (box is null)
        {
            return null;
        }

        return edge == ScrollEdge.Top ? !box.HiddenAbove : !box.HiddenBelow;
    }

    public static Rect ClipTo(Rect rect, ViewportSize size)
    {
        var x = Math.Max(0, rect.X);
        var y = Math.Max(0, rect.Y);
        return new Rect(
            x,
            y,
            Math.Max(0, Math.Min(size.Width, rect.X + rect.Width) - x),
            Math.Max(0, Math.Min(size.Height, rect.Y + rect.Height) - y)
        );
    }

    public static Rect Above(Rect region, double? top) =>
        top is not { } edge || edge >= region.Y + region.Height
            ? region
            : region with
            {
                Height = Math.Max(0, edge - region.Y),
            };

    private static async Task<(string? Last, bool Still)> ReadStill(
        IEdgeDevice device,
        string? first,
        double readMs,
        TimeProvider clock
    )
    {
        var started = clock.GetTimestamp();
        var last = first;
        while (
            clock.GetElapsedTime(started).TotalMilliseconds < BounceCapMs
            && device.RemainingMs() > BouncePollMs + readMs
        )
        {
            await device.Wait(BouncePollMs).ConfigureAwait(false);
            var next = await device.Read().ConfigureAwait(false);
            if (next == last)
            {
                return (last, true);
            }

            last = next;
        }

        return (last, false);
    }

    private static bool Bounces(string? before, string? after, double furthest)
    {
        if (before is null || after is null || before == after)
        {
            return false;
        }

        var places = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        foreach (var line in before.Split('\n'))
        {
            var (content, place) = ContentAndPlace(line);
            places[content] = place;
        }

        var moves = new List<double>();
        foreach (var line in after.Split('\n'))
        {
            var (content, (x, y)) = ContentAndPlace(line);
            var moved = places.TryGetValue(content, out var from)
                ? Math.Max(Math.Abs(x - from.X), Math.Abs(y - from.Y))
                : 0;
            if (moved > 0)
            {
                moves.Add(moved);
            }
        }

        return moves.Count(moved => moved <= furthest) * 2 > moves.Count;
    }

    private static (string Content, (double X, double Y) Place) ContentAndPlace(string line)
    {
        var at = line.LastIndexOf('\0');
        var numbers = line[(at + 1)..].Split(',');
        return (line[..Math.Max(at, 0)], (Number(numbers, 0), Number(numbers, 1)));
    }

    private static double Number(string[] numbers, int position) =>
        position < numbers.Length && double.TryParse(numbers[position], CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
}
