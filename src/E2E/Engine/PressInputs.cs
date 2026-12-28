// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The press inputs the engine sends to one page with the mouse (upstream's <c>pressInputsSent</c> and <c>pressInputsSettled</c> on
/// <c>Mouse</c>, <c>cdp/input.ts</c>): each press and each release is one. Playwright owns the mouse, so the counts live beside it.
/// </summary>
internal sealed class PressInputs
{
    private static readonly ConditionalWeakTable<IPage, PressInputs> Pages = new();

    private int _sent;
    private int _settled;

    public int PressInputsSent => Volatile.Read(ref _sent);

    public int PressInputsSettled => Volatile.Read(ref _settled);

    /// <summary>.NET-only test seam, where upstream's tests wrap the CDP session's <c>send</c>: runs around each send.</summary>
    internal Func<Func<Task>, Task>? Send { get; set; }

    /// <summary>.NET-only test seam, where upstream's tests spy on each CDP mouse input: runs around each input.</summary>
    internal Func<string, Func<Task>, Task>? Input { get; set; }

    public static PressInputs Of(IPage page) => Pages.GetValue(page, static _ => new PressInputs());

    /// <summary>
    /// Upstream's <c>Mouse.click</c>: moves there and sends <paramref name="count"/> presses and releases, all before the page
    /// answers any, so no frame passes between the move and the press. Playwright's own click awaits the move first.
    /// </summary>
    public Task ClickAsync(IPage page, Point point, MouseButton button = MouseButton.Left, int count = 1) =>
        SendPressInputAsync(2 * count, () =>
        {
            Task One(string type, Func<Task> send) => Input is { } around ? around(type, send) : send();

            var sent = new List<Task> { One("mouseMoved", () => page.Mouse.MoveAsync((float)point.X, (float)point.Y)) };
            for (var click = 1; click <= count; click++)
            {
                var at = click;
                sent.Add(
                    One("mousePressed", () =>
                        page.Mouse.DownAsync(new MouseDownOptions { Button = button, ClickCount = at })
                    )
                );
                sent.Add(
                    One("mouseReleased", () =>
                        page.Mouse.UpAsync(new MouseUpOptions { Button = button, ClickCount = at })
                    )
                );
            }

            return Task.WhenAll(sent);
        });

    /// <summary>Counts <paramref name="inputs"/> press inputs as sent, then as settled once <paramref name="send"/> ends (upstream's <c>sendPressInput</c>).</summary>
    public async Task SendPressInputAsync(int inputs, Func<Task> send)
    {
        Interlocked.Add(ref _sent, inputs);
        try
        {
            await (Send is { } around ? around(send) : send()).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Add(ref _settled, inputs);
        }
    }
}
