// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>
/// The Windows driver: UI Automation for the tree and the actions it offers, window messages for keys and text sent to an app in
/// the background, <c>SendInput</c> for physical input, and <c>CreateProcessW</c> for launches. It answers the calls the macOS
/// driver answers, in the same shapes, so the node projection and the engine read both alike.
/// Coordinates are physical pixels: every thread the driver works on is per-monitor DPI aware, so UI Automation, window
/// rectangles, captures, and the pointer share one space, and a capture's scale is 1.
/// .NET-only holder name (C# has no free functions): upstream's <c>win/mod.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Mod
{
    /// <summary><c>COINIT_MULTITHREADED</c>.</summary>
    private const uint Multithreaded = 0;

    /// <summary><c>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2</c>.</summary>
    private const nint PerMonitorAwareV2 = -4;

    /// <summary>
    /// Readies the calling thread for the driver's work: it joins COM's multithreaded apartment, which UI Automation is called
    /// from, and reads coordinates in physical pixels. Both hold for the thread's life, and a second call changes nothing.
    /// Upstream's <c>prepare_thread</c>.
    /// </summary>
    public static void PrepareThread()
    {
        // S_FALSE when the thread is in the apartment already; a thread in another apartment keeps it, and UI Automation still
        // answers there.
        _ = Native.CoInitializeEx(0, Multithreaded);
        _ = Native.SetThreadDpiAwarenessContext(PerMonitorAwareV2);
    }

    /// <summary>A caller's text as a <c>PCWSTR</c> argument, which ends at its first NUL: text with a NUL of its own is refused, not cut short there. Upstream's <c>text_arg</c>.</summary>
    public static string TextArg(string text, string what) =>
        text.Contains('\0', StringComparison.Ordinal)
            ? throw Failure.Refused(
                Codes.InvalidArgs,
                $"{what}: the text holds a NUL character, which Windows reads as its end"
            )
            : text;

    /// <summary>The text of a UTF-16 buffer up to its first NUL. Upstream's <c>from_wide</c>.</summary>
    public static string FromWide(ReadOnlySpan<char> buffer)
    {
        var end = buffer.IndexOf('\0');
        return new string(end < 0 ? buffer : buffer[..end]);
    }

    /// <summary>
    /// Runs <paramref name="call"/> on a thread of its own, prepared for the driver's work, as Rust's <c>thread::spawn</c>: a call
    /// that waits on another app's thread keeps that thread, not the caller's. .NET-only helper: an exception must not leave the
    /// thread, so the task holds it.
    /// </summary>
    public static Task<T> Spawn<T>(Func<T> call)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                PrepareThread();
                answer.SetResult(call());
            }
            catch (Exception error)
            {
                answer.SetException(error);
                // Observed here: a caller that stopped waiting never reads it.
                _ = answer.Task.Exception;
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        return answer.Task;
    }
}
