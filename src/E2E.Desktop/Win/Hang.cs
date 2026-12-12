// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>What a bounded call waits on.</summary>
internal enum Kind
{
    /// <summary>A focus or activation call made as the app's own thread: keyed by that thread.</summary>
    Focus,

    /// <summary>A window brought forward through the front app's input state: one at a time, whichever app is in front.</summary>
    Forward,

    /// <summary>A window drawn into a bitmap for a capture: keyed by the window.</summary>
    Capture,
}

/// <summary>How a bounded call ended.</summary>
internal abstract record Bounded<T>
{
    /// <summary>It answered in time.</summary>
    public sealed record Done(T Answer) : Bounded<T>;

    /// <summary>An earlier call of its kind still waits on the same app, so this one was not made.</summary>
    public sealed record Busy : Bounded<T>;

    /// <summary>It did not answer in time; it still runs, and may yet take effect.</summary>
    public sealed record TimedOut : Bounded<T>;
}

/// <summary>
/// Calls that wait on another app's thread with no time limit of their own: a focus change made as the app's own thread, a
/// window brought forward through the front app's input state, a window asked to draw itself. An app that stops responding never
/// answers them, so each runs on a thread of its own and is waited for up to a time. A call still running then is left to
/// finish, and holds its key until it does: no second call of its kind waits on the same app meanwhile, so an app that stays
/// hung holds one thread per kind, not one per attempt. Rust's <c>win/hang.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Hang
{
    private static readonly Lock s_lock = new();

    /// <summary>The calls still running, by kind and key.</summary>
    private static readonly HashSet<(Kind Kind, nint Key)> s_running = [];

    /// <summary>Runs <paramref name="call"/> on a thread of its own and waits up to <paramref name="wait"/> for it, unless a call of the same kind and key still runs.</summary>
    public static Bounded<T> Bounded<T>(Kind kind, nint key, TimeSpan wait, Func<T> call)
    {
        lock (s_lock)
        {
            if (!s_running.Add((kind, key)))
            {
                return new Bounded<T>.Busy();
            }
        }

        var answer = Mod.Spawn(() =>
        {
            // The key is given back before the answer is sent, so a caller that has the answer finds it free.
            try
            {
                return call();
            }
            finally
            {
                lock (s_lock)
                {
                    s_running.Remove((kind, key));
                }
            }
        });
        // The wait only times the call; `GetResult` throws what the call threw, as it was.
        return ((IAsyncResult)answer).AsyncWaitHandle.WaitOne(wait)
            ? new Bounded<T>.Done(answer.GetAwaiter().GetResult())
            : new Bounded<T>.TimedOut();
    }

    /// <summary>Whether Windows reads the top-level window that holds <paramref name="window"/> as not responding: its thread has not taken a message for some seconds.</summary>
    public static bool Hung(nint window) => Native.IsHungAppWindow(WindowList.Root(window));

    /// <summary>Whether the thread of a window takes a message within <paramref name="waitMs"/>: an app inside a modal dialog does, one busy in a handler does not.</summary>
    public static unsafe bool Answers(nint window, uint waitMs)
    {
        nint result = 0;
        return Native.SendMessageTimeout(window, Native.WmNull, 0, 0, Native.SmtoAbortIfHung, waitMs, &result) != 0;
    }

    /// <summary>A refusal because the app does not respond, which is safe to try again once it does.</summary>
    public static Failure Unresponsive(string message) =>
        Failure.Refused(Codes.AppUnresponsive, message).WithDetails(Failure.Retryable);
}
