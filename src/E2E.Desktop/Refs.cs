// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Desktop;

/// <summary>What every driver keeps of an element a ref names: the process it belongs to. .NET-only: each driver has its own <c>Entry</c>, where Rust compiles one with <c>cfg</c> fields.</summary>
internal interface IRefEntry
{
    int Pid { get; }
}

/// <summary>
/// Where an element was read: in a window, or among the app's status items in the menu bar, with their menus and popovers, which are
/// in no window. Upstream's <c>Home</c>.
/// </summary>
internal readonly record struct Home
{
    private Home(uint? window) => Window = window;

    /// <summary>The window an element was read in; null for a status item and what it shows.</summary>
    public uint? Window { get; }

    /// <summary>The app's status items in the menu bar, with their menus and popovers: in no window.</summary>
    public static Home StatusItems => default;

    /// <summary>Whether this is <see cref="StatusItems"/>.</summary>
    public bool IsStatusItems => Window is null;

    /// <summary>A window's elements. Upstream's <c>Home::Window</c>.</summary>
    public static Home InWindow(uint window) => new(window);
}

/// <summary>
/// The elements snapshots handed out refs for, held in this process: an action names a ref, and acts on that very element. An
/// element whose control is gone answers <c>AX_INVALID_ELEMENT</c> on macOS and <c>UIA_E_ELEMENTNOTAVAILABLE</c> on Windows, a
/// stale ref. The oldest refs are dropped first once there are too many. Rust's <c>refs.rs</c>.
/// </summary>
internal static class Refs
{
    /// <summary>How many refs stay usable, across every snapshot.</summary>
    private const int MaxRefs = 100_000;

    private static readonly Lock s_lock = new();
    private static readonly Dictionary<string, IRefEntry> s_entries = [];
    private static readonly Queue<string> s_order = new();
    private static readonly ulong s_base = (ulong)DateTime.UtcNow.Ticks ^ ((ulong)Environment.ProcessId << 32);
    private static long s_next;

    /// <summary>A snapshot id no other snapshot of this process has: a ref from another run or process never resolves here.</summary>
    public static string SnapshotId()
    {
        var next = (ulong)Interlocked.Increment(ref s_next);
        unchecked
        {
            return "s" + Radix36(s_base + next * 0x9E37_79B9_7F4A_7C15UL);
        }
    }

    private static string Radix36(ulong value)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var text = new StringBuilder();
        do
        {
            text.Insert(0, digits[(int)(value % 36)]);
            value /= 36;
        } while (value != 0);
        return text.ToString();
    }

    /// <summary>Keeps a snapshot's refs, dropping the oldest beyond the cap.</summary>
    public static void InsertAll<TEntry>(IEnumerable<(string Reference, TEntry Entry)> entries)
        where TEntry : IRefEntry
    {
        lock (s_lock)
        {
            foreach (var (reference, entry) in entries)
            {
                s_order.Enqueue(reference);
                s_entries[reference] = entry;
            }

            while (s_order.Count > MaxRefs)
            {
                s_entries.Remove(s_order.Dequeue());
            }
        }
    }

    /// <summary>The entry a ref names; null for one this driver does not hold.</summary>
    public static TEntry? Get<TEntry>(string reference)
        where TEntry : class, IRefEntry
    {
        lock (s_lock)
        {
            return s_entries.GetValueOrDefault(reference) as TEntry;
        }
    }

    /// <summary>Drops every ref of a process, once it quit.</summary>
    public static void ForgetProcess(int pid)
    {
        lock (s_lock)
        {
            foreach (var reference in s_entries.Where(pair => pair.Value.Pid == pid).Select(pair => pair.Key).ToList())
            {
                s_entries.Remove(reference);
            }

            var kept = s_order.Where(s_entries.ContainsKey).ToList();
            s_order.Clear();
            foreach (var reference in kept)
            {
                s_order.Enqueue(reference);
            }
        }
    }
}
