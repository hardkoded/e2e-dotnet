// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.Desktop;

/// <summary>
/// What both drivers do around a native call: the deadline, the window id, and the thread a call runs on with its envelope.
/// .NET-only holder name (C# has no free functions): upstream's `deadline`, `window_id`, and `blocking` in the addon's <c>lib.rs</c>.
/// </summary>
internal static class NativeCalls
{
    public static Instant Deadline(double timeoutMs) =>
        Instant.After(TimeSpan.FromMilliseconds(Math.Max(timeoutMs, 0.0)));

    /// <summary>
    /// Runs <paramref name="work"/> on a thread of its own and answers its envelope. <paramref name="work"/> readies the thread
    /// for its driver first.
    /// </summary>
    public static Task<Envelope<T>> Blocking<T>(Func<T> work) =>
        // A thread of its own, as Rust's blocking pool gives: a call sleeps and polls the app for a second or more, and a pool of
        // few threads would starve under the engine's concurrent calls.
        Task.Factory.StartNew(
            () =>
            {
                try
                {
                    return Envelope<T>.Success(work());
                }
                catch (Failure failure)
                {
                    return Envelope<T>.Failure(failure.ToError());
                }
                catch (Exception error)
                {
                    return Envelope<T>.Failure(
                        Failure.Unconfirmed(Codes.Internal, $"the native call failed: {error.Message}").ToError()
                    );
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );

    public static uint WindowId(string id) =>
        uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var window)
            ? window
            : throw Failure.Refused(Codes.WindowNotFound, $"\"{id}\" is not a window id");
}
