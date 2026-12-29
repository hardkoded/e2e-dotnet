// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using CorePoint = E2E.MobileExperimental.Core.Point;
using CoreRect = E2E.MobileExperimental.Core.Rect;
using CoreViewportSize = E2E.MobileExperimental.Core.ViewportSize;
using EnginePoint = E2E.Engine.Point;
using ReportViewportSize = E2E.Reports.ViewportSize;

namespace E2E.MobileExperimental.Tests.EngineObservation;

/// <summary>.NET-only helpers shared by the ported <c>engine-observation.test.ts</c> classes.</summary>
internal static class EngineObservationHelpers
{
    public static readonly CoreRect Nowhere = new(0, 0, 0, 0);

    public static LocatorExpression TextQuery(string value) =>
        new()
        {
            Kind = "text",
            Value = TextMatch.FromString(value),
            Exact = true,
        };

    public static LocatorExpression RoleQuery(string role, string? name = null) =>
        new()
        {
            Kind = "role",
            Role = role,
            Value = name is null ? null : TextMatch.FromString(name),
            Exact = true,
        };

    public static Task<EngineSnapshot> Observe(Harness h, ObserveOptions? options = null, EngineCall? call = null) =>
        h.Handle.Observe!(options ?? new ObserveOptions(), call ?? Harness.Operation());

    public static Task<IReadOnlyList<SemanticNode>> LocateNodes(
        Harness h,
        LocatorExpression query,
        EngineCall? call = null
    ) => h.Handle.Locate!(query, call ?? Harness.Operation());

    public static Task Perform(Harness h, NodeRef reference, LocatorAction action, EngineCall? call = null) =>
        h.Handle.Perform!(reference, action, call ?? Harness.Operation());

    public static Task PerformAt(Harness h, EnginePoint point, PointerAction action, EngineCall? call = null) =>
        h.Handle.PerformAt!(point, action, call ?? Harness.Operation());

    public static Task<Blob> Screenshot(Harness h, EngineCall? call = null) =>
        h.Handle.Artifacts!.Screenshot!(new EngineScreenshotOptions(), call ?? Harness.Operation());

    public static async Task<byte[]> BytesOf(Blob blob) => await blob.ToArrayAsync().ConfigureAwait(false);

    public static void Shoot(Harness h, byte[] data, int width = 0, int height = 0, double scale = 3) =>
        h.Fake.Respond("screenshot", () =>
            new ScreenshotResult(data, (uint)width, (uint)height, scale, ImageFormat.Png)
        );

    public static byte[] SolidPng(int width, int height, int channels, byte fill = 255)
    {
        var pixels = new byte[width * height * channels];
        Array.Fill(pixels, fill);
        return PngHelpers.EncodePng(new DecodedPng(width, height, channels, pixels));
    }

    public static void ScreenshotOf(Harness h, int width, int height, double scale = 1) =>
        Shoot(h, SolidPng(width, height, 3), width, height, scale);

    public static int[] PixelAt(DecodedPng image, int x, int y)
    {
        var at = ((y * image.Width) + x) * image.Channels;
        return [image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]];
    }

    public static double ResolvedScale(EngineSnapshot snapshot)
    {
        var pixels = snapshot.Pixels!;
        return pixels.Scale != 0
            ? pixels.Scale
            : (double)PngHelpers.DecodePng(pixels.Data).Width / snapshot.Viewport.Width;
    }

    public static CoreRect Dp(CoreRect rect, double density) =>
        new(rect.X / density, rect.Y / density, rect.Width / density, rect.Height / density);

    public static ScreenFixture Screen(int width, int height, double density, params Node[] nodes) =>
        new()
        {
            Nodes =
            [
                new Node("android.widget.FrameLayout")
                {
                    Depth = 0,
                    Rect = Dp(new CoreRect(0, 0, width, height), density),
                },
                .. nodes,
            ],
            Viewport = new CoreViewportSize(width / density, height / density),
            Unit = CoordinateUnit.Dp,
            Scale = density,
        };

    public static void PasswordAt(Harness h, int width, int height, double density, CoreRect rect) =>
        h.Fake.Respond("snapshot", () => Screen(
                width,
                height,
                density,
                new Node("android.widget.EditText")
                {
                    Depth = 1,
                    Label = "Password",
                    Secure = true,
                    Rect = Dp(rect, density),
                }
            ));

    public static void TapPad(Harness h) => h.Fake.Respond("snapshot", () => Screen(
                1080,
                2400,
                2.625,
                new Node("android.widget.Button")
                {
                    Depth = 1,
                    Label = "Pad",
                    Rect = Dp(new CoreRect(105, 1050, 630, 263), 2.625),
                }
            ));

    public static List<string?> Tapped(Harness h) =>
        [
            .. h
                .Fake.Of("tap")
                .Select(args =>
                    args.FirstOrDefault() is TapParams { Target: { } target }
                        ? target.Label ?? target.Identifier ?? target.Role
                        : null
                ),
        ];

    public static string MessageChain(Exception error)
    {
        var parts = new List<string>();
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            parts.Add(current.Message);
        }

        return string.Join("\n", parts);
    }

    public static async Task WaitFor(Func<bool> condition, string because, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException(because);
            }

            await Task.Delay(5).ConfigureAwait(false);
        }
    }

    /// <summary>Drives a manual <see cref="TestClock"/> in small steps until <paramref name="task"/> settles.</summary>
    public static async Task DriveUntil(Task task, TestClock clock, int maxMs = 10_000, int stepMs = 10)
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
}
