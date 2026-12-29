// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop;

/// <summary>
/// The input runs a caller can cancel: every call that sends input (`act`, `press`, `pointer`, `mouseMove`, `mouseDown`, `mouseUp`, `launch`,
/// `reopen`, `focusWindow`, `closeWindow`) is given an id, and checks before each input it sends whether that id was cancelled. Rust's <c>runs.rs</c>.
/// </summary>
internal static class Runs
{
    /// <summary>How far behind the newest run a leftover cancel mark is dropped.</summary>
    private const uint StaleIds = 4096;

    /// <summary>The typing runs by the id their caller gave (from <see cref="NextInputId"/>), each marked once it is cancelled.</summary>
    private static readonly Lock s_typingLock = new();

    private static readonly Dictionary<uint, bool> s_typing = [];

    /// <summary>The last input id handed out: one counter for the process, shared by every worker.</summary>
    private static int s_lastId;

    /// <summary>Whether the live run with this id was cancelled; false for no id, or once its run ended. Upstream's <c>cancelled</c>.</summary>
    public static bool Cancelled(uint? id)
    {
        if (id is not { } value)
        {
            return false;
        }

        lock (s_typingLock)
        {
            return s_typing.TryGetValue(value, out var cancelled) && cancelled;
        }
    }

    /// <summary>A fresh input id, never 0, wrapping past <see cref="uint.MaxValue"/>.</summary>
    public static uint NextInputId()
    {
        while (true)
        {
            var id = unchecked((uint)Interlocked.Increment(ref s_lastId));
            if (id != 0)
            {
                return id;
            }
        }
    }

    /// <summary>Marks the input run <paramref name="id"/> cancelled: it sends nothing more. A cancel that comes before the run starts holds too.</summary>
    public static void CancelInput(uint id)
    {
        lock (s_typingLock)
        {
            s_typing[id] = true;
        }
    }

    /// <summary>One input run (an action, or the text it types), registered while it lives so <see cref="CancelInput"/> can reach it.</summary>
    public sealed class TypingRun : IDisposable
    {
        private readonly uint? _id;

        private TypingRun(uint? id)
        {
            _id = id;
        }

        public static TypingRun Start(uint? id)
        {
            if (id is { } value)
            {
                lock (s_typingLock)
                {
                    // A cancel that came after its run ended left a mark; ids only grow, so marks far behind this one go. A newer
                    // id stays whatever order the runs start in: its cancel may have come before it started.
                    foreach (
                        var other in s_typing
                            .Keys.Where(other => !(other >= value || value - other < StaleIds))
                            .ToList()
                    )
                    {
                        s_typing.Remove(other);
                    }

                    s_typing.TryAdd(value, false);
                }
            }

            return new TypingRun(id);
        }

        public bool Cancelled() => Runs.Cancelled(_id);

        /// <summary>The id the run's caller gave, which <see cref="Runs.Cancelled(uint?)"/> reads from another thread while the run lives.</summary>
        public uint? Id => _id;

        public void Dispose()
        {
            if (_id is { } id)
            {
                lock (s_typingLock)
                {
                    s_typing.Remove(id);
                }
            }
        }
    }
}
