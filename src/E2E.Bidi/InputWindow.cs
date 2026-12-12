// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi;

/// <summary>
/// The window <see cref="Budget.SendAsync{T}(Func{Task{T}})"/> opens around one input: whether the input may still go out, which stops once its
/// operation ends, and when it counts as sent. A page library call that first waits for the library's install checks the window before it
/// sends the call itself, so an action whose step timed out during the install never reaches the page after its caller stopped waiting, and is
/// not reported as one that may have reached it. Upstream's <c>InputWindow</c> in <c>input-window.ts</c>.
/// </summary>
internal interface IInputWindow
{
    /// <summary>
    /// Throws once the input may no longer go out, with the error its caller reports for that: a timeout or a cancellation. Upstream's
    /// <c>check</c>.
    /// </summary>
    void Check();

    /// <summary>
    /// Holds the input as not sent until the returned action runs. Only a step taken as the input starts can hold it: one that sends nothing
    /// yet (the library's install), before any other command of the input. Upstream's <c>hold</c>.
    /// </summary>
    Action Hold();
}

/// <summary>What a wait's own page call throws once its wait ended: the wait reads it as time up, not as a failure. Upstream's <c>WaitEnded</c>.</summary>
internal sealed class WaitEndedException : Exception
{
    /// <summary>Creates the exception.</summary>
    public WaitEndedException()
        : base("not sent: its wait ended before the page library call") { }
}

/// <summary>
/// The functions of <c>input-window.ts</c> (<c>withInputWindow</c>, <c>closingWindow</c>, <c>checkInputWindow</c>, <c>holdInput</c>). .NET-only
/// holder name: C# has no free functions. Upstream keeps the current window in an <c>AsyncLocalStorage</c>; this keeps it in an
/// <see cref="AsyncLocal{T}"/>.
/// </summary>
internal static class InputWindows
{
    private static readonly AsyncLocal<IInputWindow?> s_current = new();

    /// <summary>Runs <paramref name="work"/> with every input it sends held to <paramref name="window"/>. Upstream's <c>withInputWindow</c>.</summary>
    public static T WithInputWindow<T>(IInputWindow window, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var before = s_current.Value;
        s_current.Value = window;
        try
        {
            return work();
        }
        finally
        {
            s_current.Value = before;
        }
    }

    /// <summary>
    /// A window that only closes, with <see cref="WaitEndedException"/>: for a wait's own page calls, such as a scroll, which no budget counts.
    /// Upstream's <c>closingWindow</c>.
    /// </summary>
    public static IInputWindow ClosingWindow(Func<bool> open) => new ClosingInputWindow(open);

    /// <summary>
    /// Throws when the current async context sends for an input whose window closed; does nothing outside any input. Upstream's
    /// <c>checkInputWindow</c>.
    /// </summary>
    public static void CheckInputWindow() => s_current.Value?.Check();

    /// <summary>
    /// Holds the current input as not sent; the returned action marks it sent. Does nothing outside an input. Upstream's <c>holdInput</c>.
    /// </summary>
    public static Action HoldInput() => s_current.Value?.Hold() ?? (static () => { });

    private sealed class ClosingInputWindow(Func<bool> open) : IInputWindow
    {
        public void Check()
        {
            if (!open())
            {
                throw new WaitEndedException();
            }
        }

        public Action Hold() => static () => { };
    }
}
