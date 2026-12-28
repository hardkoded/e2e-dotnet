// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Point = E2E.MobileExperimental.Core.Point;

namespace E2E.MobileExperimental;

/// <summary>The part of an aim a press reaches at. Upstream's <c>Reached</c>.</summary>
internal sealed record Reached(Point Point, NodeTarget Target);

/// <summary>What a key press needs from the action that sends it. Upstream's <c>KeyTarget</c>.</summary>
internal sealed record KeyTarget
{
    public required ISurfaceHost Host { get; init; }

    public required SurfaceScroll Scroll { get; init; }

    public required NodeBinding Entry { get; init; }

    public required EngineCall Operation { get; init; }

    public required InputBudget Input { get; init; }

    public required Func<Task<Reached>> Reach { get; init; }
}

/// <summary>Upstream's <c>surface-press.ts</c>.</summary>
internal static class SurfacePress
{
    /// <summary>Upstream's <c>FOCUS_WAIT_MS</c>.</summary>
    private const double FocusWaitMs = 2_000;

    public static async Task<object?> PressKey(KeyTarget target, string key)
    {
        ArgumentNullException.ThrowIfNull(target);
        var (host, scroll, entry, operation, input, reach) = (
            target.Host,
            target.Scroll,
            target.Entry,
            target.Operation,
            target.Input,
            target.Reach
        );
        var (link, rest) = (host.Link, host.Rest);
        var driver = link.RequireDriver();
        var sent = Keyboard.SoftKeyFor(key);
        var field = Keyboard.TypesIntoNode(entry.Node, entry.TakesText);
        var node = entry.Node;
        if (
            sent is SoftKey.Delete
            && (!Keyboard.DeletesFromNode(node) || node.States?.Disabled == true || node.States?.Readonly == true)
        )
        {
            var instead =
                field && node.Role == "other"
                    ? "; an unclassified element may hold text without being a field, so use fill() or clear() on it"
                    : "";
            throw Support.Unsupported(
                $"Backspace needs an enabled, editable field; node {entry.Id} is {Keyboard.DescribeField(node)}{instead}"
            );
        }

        if (field && !(await KeepsFocus(target).ConfigureAwait(false)))
        {
            if (node.States?.Disabled == true)
            {
                throw Support.NotActionable(
                    $"node {entry.Id} is {Keyboard.DescribeField(node)}, which a tap does not focus, so the key would not reach it; nothing was sent. Wait until it is enabled (expect(locator).toBeEnabled()) before pressing"
                );
            }

            var aim = await reach().ConfigureAwait(false);
            await input
                .Send(call => driver.Tap(new TapParams { Point = aim.Point, Target = aim.Target }, call))
                .ConfigureAwait(false);
            if (operation.Origin == OperationOrigin.Agent)
            {
                await rest.SettleScreen(input, operation.Signal).ConfigureAwait(false);
            }

            await TookFocus(target, sent is SoftKey.Delete).ConfigureAwait(false);
        }

        return await input.Send(call => Keyboard.SendSoftKey(driver, sent, call)).ConfigureAwait(false);
    }

    private static async Task<bool> KeepsFocus(KeyTarget target)
    {
        if (target.Entry.Node.States?.Focused != true)
        {
            return false;
        }

        var screen = await target.Scroll.FullScreen(target.Operation, target.Input).ConfigureAwait(false);
        return Screens.FocusAfterTap(target.Entry, screen.Index) == FocusPlace.Here;
    }

    [SlopwatchSuppress("SW003", "As upstream: an unreadable screen is tried again until the wait ends")]
    private static async Task TookFocus(KeyTarget target, bool requirePositive)
    {
        var (host, entry, operation, input) = (target.Host, target.Entry, target.Operation, target.Input);
        var pollMs = host.Rest.PollMs;
        var until = host.Rest.Now() + Math.Min(FocusWaitMs, input.RemainingMs / 2);
        while (true)
        {
            Exception? unreadable = null;
            var state = FocusPlace.Unreported;
            try
            {
                var screen = await host.ReadScreen(operation, input).ConfigureAwait(false);
                state = Screens.FocusAfterTap(entry, screen.Index);
                if (state == FocusPlace.Here || (!requirePositive && state == FocusPlace.Unreported))
                {
                    return;
                }
            }
            catch (Exception cause)
            {
                if (!Errors.IsUnreadableScreen(cause))
                {
                    throw;
                }

                unreadable = cause;
            }

            if (host.Rest.Now() + pollMs >= until)
            {
                if (unreadable is not null)
                {
                    ExceptionDispatchInfo.Capture(unreadable).Throw();
                }

                var why = state == FocusPlace.Elsewhere ? ", and another field has it" : "";
                throw Support.NotActionable(
                    $"node {entry.Id} did not take the focus after a tap{why}, so the key was not sent"
                );
            }

            await Support.Sleep(pollMs, operation.Signal, host.Rest.Time).ConfigureAwait(false);
        }
    }
}
