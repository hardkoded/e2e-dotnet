// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace E2E.Desktop.MacOs;

/// <summary>What a pasteboard held: each item's types and their data, in order. Upstream's <c>Contents</c>. No <c>ToString</c>: the items can hold a password, and nothing may print them.</summary>
internal sealed class Contents(IReadOnlyList<IReadOnlyList<(string Type, byte[] Data)>> items)
{
    public static Contents Empty { get; } = new([]);

    public IReadOnlyList<IReadOnlyList<(string Type, byte[] Data)>> Items { get; } = items;

    public override string ToString() => nameof(Contents);
}

/// <summary>A pasteboard the keeper saves and restores. Upstream's <c>Board</c>.</summary>
internal interface IBoard
{
    /// <summary>A number that changes with every write.</summary>
    long ChangeCount();

    Contents Save();

    /// <summary>Replaces what the pasteboard holds with <paramref name="contents"/>; false when it took none of it.</summary>
    bool Restore(Contents contents);
}

/// <summary>What <see cref="Keeper.Release"/> did. Upstream's <c>Released</c>.</summary>
internal enum Released
{
    /// <summary>Nothing was saved, or another session still holds the pasteboard.</summary>
    Kept,

    /// <summary>The saved items are back on the pasteboard.</summary>
    Restored,

    /// <summary>No session's key wrote the pasteboard, so it still holds the user's items.</summary>
    Unchanged,

    /// <summary>Something other than a session's key wrote the pasteboard last, and its items stay.</summary>
    Replaced,
}

/// <summary>What <see cref="Keeper.Before"/> did for a holder. Upstream's <c>Hold</c>.</summary>
/// <param name="Count">The change count to watch for the app's write.</param>
/// <param name="Added">Whether the holder was not holding the pasteboard before.</param>
internal readonly record struct Hold(long Count, bool Added);

/// <summary>
/// The user's pasteboard while sessions hold it. Upstream's <c>Keeper</c> of <c>clipboard.rs</c>: every item on the general pasteboard is
/// saved with each of its types before a session's Copy or Cut, and when the last session that pressed one ends, the saved items go back,
/// unless something other than a session's key wrote the pasteboard since (the user copied something new, which stays). The pasteboard's
/// change count tells the writes apart.
/// </summary>
internal sealed class Keeper
{
    private Kept? _kept;

    /// <summary>Whether the keeper holds saved items.</summary>
    public bool IsKeeping => _kept is not null;

    /// <summary>
    /// Before a Copy or Cut from <paramref name="holder"/>: saves the pasteboard unless it still holds what a session's key wrote there,
    /// or the items saved before.
    /// </summary>
    public Hold Before(IBoard board, uint holder)
    {
        var now = board.ChangeCount();
        bool added;
        if (_kept is { } kept && kept.Count == now)
        {
            added = kept.Holders.Add(holder);
        }
        else
        {
            // The pasteboard changed since the last save or write a session made: the user copied something, and that is what goes
            // back. Sessions that held the old items hold the new ones.
            // Saved before the holder is added: a save that throws leaves the sessions that held the old items as they were.
            var contents = board.Save();
            var holders = _kept?.Holders ?? [];
            added = holders.Add(holder);
            _kept = new Kept(contents, now, false, holders);
        }

        return new Hold(now, added);
    }

    /// <summary>
    /// Takes back the hold <see cref="Before"/> added for a key that was then not sent: the session's release may have run already. Items no
    /// one holds and no key wrote over are dropped, so the user's data does not stay in memory for nothing.
    /// </summary>
    public void Unhold(uint holder)
    {
        if (_kept is not { } kept)
        {
            return;
        }

        kept.Holders.Remove(holder);
        if (kept.Holders.Count == 0 && !kept.Written)
        {
            _kept = null;
        }
    }

    /// <summary>The app wrote the pasteboard after the key: <paramref name="after"/> is its change count then.</summary>
    public void Wrote(long before, long after)
    {
        if (_kept is { } kept && kept.Count == before)
        {
            kept.Count = after;
            kept.Written = true;
        }
    }

    /// <summary>
    /// Ends <paramref name="holder"/>'s hold. The last holder restores the saved items, if a session's key wrote the pasteboard last. Items
    /// a failed restore left with no holder are tried again by any session's release.
    /// </summary>
    public Released Release(IBoard board, uint holder)
    {
        if (_kept is not { } kept)
        {
            return Released.Kept;
        }

        if (kept.Holders.Count > 0 && (!kept.Holders.Remove(holder) || kept.Holders.Count > 0))
        {
            return Released.Kept;
        }

        _kept = null;
        if (!kept.Written)
        {
            return Released.Unchanged;
        }

        if (board.ChangeCount() != kept.Count)
        {
            return Released.Replaced;
        }

        if (!board.Restore(kept.Contents))
        {
            // Kept with no holder, so the next release tries again, this session's at dispose or a later session's: the failed
            // restore's own clear is not a write to keep. An ended session left as a holder would block them all.
            kept.Count = board.ChangeCount();
            _kept = kept;
            throw Failure.Refused(
                Codes.ActionFailed,
                "the clipboard held before the session's Copy or Cut could not be put back"
            );
        }

        return Released.Restored;
    }

    private sealed class Kept(Contents contents, long count, bool written, HashSet<uint> holders)
    {
        public Contents Contents { get; } = contents;

        /// <summary>The change count when the contents were saved, then after each write a session's key made.</summary>
        public long Count { get; set; } = count;

        /// <summary>Whether a session's key wrote the pasteboard since it was saved.</summary>
        public bool Written { get; set; } = written;

        public HashSet<uint> Holders { get; } = holders;
    }
}

/// <summary>
/// Keeps the user's clipboard across a session's Copy and Cut. Upstream's <c>clipboard.rs</c>. One keeper serves the process, so the
/// sessions of one <c>e2e mcp</c> server or one worker share it: a session that ends while another still holds the pasteboard leaves the
/// other's copy in place, and the last one restores. The saved items are the user's data and can hold a password: nothing here logs,
/// reports, or returns them.
/// </summary>
internal static class Clipboard
{
    /// <summary>How long a press waits for the app to write the pasteboard after its Copy or Cut.</summary>
    private static readonly TimeSpan s_writeWait = TimeSpan.FromMilliseconds(1000);

    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(10);

    /// <summary>Guards <see cref="s_keeper"/>: upstream's <c>KEEPER</c> is a <c>Mutex&lt;Keeper&gt;</c>, and C# keeps the lock beside the keeper.</summary>
    private static readonly object s_keeperLock = new();

    private static readonly Keeper s_keeper = new();

    /// <summary>
    /// One Copy or Cut at a time in the process, from the save to the end of the watch. Two that overlap would see each other's writes: a
    /// save could take the other session's copy for the user's, and a watch could miss its own app's write.
    /// </summary>
    private static readonly object s_keys = new();

    /// <summary>
    /// Runs <paramref name="press"/> for a Copy or Cut from <paramref name="holder"/>, after any other in the process ends. <paramref name="press"/>
    /// calls its <c>beforeSend</c> after its menu scan, which saves the pasteboard, and again just before the key, which refuses the key when
    /// the pasteboard changed in between: a copy the user made during the press's last checks would be taken for the app's. Once a key that may
    /// have landed went out, the app's write is watched; a key refused after the save takes back the hold it added. A press that never calls
    /// <c>beforeSend</c> saves and watches nothing. Upstream's <c>around_press</c>.
    /// </summary>
    public static T AroundPress<T>(uint holder, Instant deadline, Func<Action, T> press)
    {
        Turn(deadline);
        try
        {
            Hold? hold = null;
            Exception? failed = null;
            T? pressed = default;
            try
            {
                pressed = press(() =>
                {
                    if (hold is { } saved)
                    {
                        // A read only: nothing slow may come between the press's last check on the app and its key.
                        if (new General().ChangeCount() != saved.Count)
                        {
                            throw Failure.Refused(
                                Codes.ActionFailed,
                                "press: the clipboard changed while the key was checked, so nothing was sent"
                            );
                        }
                    }
                    else
                    {
                        lock (s_keeperLock)
                        {
                            hold = s_keeper.Before(new General(), holder);
                        }
                    }
                });
            }
            catch (Exception error)
            {
                failed = error;
            }

            if (hold is { } kept)
            {
                if (failed is not Failure { Delivery: Delivery.NotDelivered })
                {
                    AfterKey(kept.Count, deadline);
                }
                else if (kept.Added)
                {
                    // A key refused after the save, as when its caller cut the press off and cancelled it, wrote nothing. A hold it
                    // added would outlive the session's release, which may have run already, and keep every later one from restoring.
                    lock (s_keeperLock)
                    {
                        s_keeper.Unhold(holder);
                    }
                }
            }

            if (failed is not null)
            {
                ExceptionDispatchInfo.Capture(failed).Throw();
            }

            return pressed!;
        }
        finally
        {
            Monitor.Exit(s_keys);
        }
    }

    /// <summary>
    /// Ends <paramref name="holder"/>'s hold on the general pasteboard: see <see cref="Keeper.Release"/>. Waits for a Copy or Cut in flight to
    /// end its watch first, so a write it is about to record is not dropped with the hold. Upstream's <c>release</c>.
    /// </summary>
    public static Released Release(uint holder)
    {
        lock (s_keys)
        {
            lock (s_keeperLock)
            {
                return s_keeper.Release(new General(), holder);
            }
        }
    }

    /// <summary>
    /// Waits for the Copy or Cut another session in the process is pressing to end its watch, in time for this press's refusal to reach the
    /// caller before <paramref name="deadline"/>; takes the turn, which the caller leaves with <see cref="Monitor.Exit(object)"/>.
    /// </summary>
    private static void Turn(Instant deadline)
    {
        var until = deadline.CheckedSub(Actions.AnswerMargin) ?? deadline;
        while (true)
        {
            if (Monitor.TryEnter(s_keys))
            {
                return;
            }

            if (Instant.Now >= until)
            {
                throw Failure.Refused(
                    Codes.Timeout,
                    "press: another session's Copy or Cut was still going, so nothing was sent"
                );
            }

            Thread.Sleep(s_poll);
        }
    }

    /// <summary>
    /// Waits, up to the write wait, for the app to write the pasteboard after the key, and records the write. A key that copied nothing (no
    /// selection) writes nothing, and the pasteboard keeps the user's items. The wait ends in time for the press's answer to reach the caller
    /// before <paramref name="deadline"/>: one cut off there reads as a key that may not have landed.
    /// </summary>
    private static void AfterKey(long before, Instant deadline)
    {
        var board = new General();
        var until = Instant.Min(Instant.After(s_writeWait), deadline.CheckedSub(Actions.AnswerMargin) ?? deadline);
        while (true)
        {
            var now = board.ChangeCount();
            if (now != before)
            {
                lock (s_keeperLock)
                {
                    s_keeper.Wrote(before, now);
                }

                return;
            }

            if (Instant.Now >= until)
            {
                return;
            }

            Thread.Sleep(s_poll);
        }
    }

    /// <summary>The general pasteboard. Upstream's <c>General</c>.</summary>
    private sealed unsafe class General : IBoard
    {
        private readonly nint _board = ObjC.Send(ObjC.Class("NSPasteboard"), "generalPasteboard");

        public long ChangeCount() => ObjC.Send(_board, "changeCount");

        public Contents Save()
        {
            var items = ObjC.Send(_board, "pasteboardItems");
            if (items == 0)
            {
                return Contents.Empty;
            }

            var saved = new List<IReadOnlyList<(string, byte[])>>();
            var count = ObjC.Send(items, "count");
            for (nint index = 0; index < count; index++)
            {
                var item = ObjC.Send(items, "objectAtIndex:", index);
                var types = ObjC.Send(item, "types");
                var kept = new List<(string, byte[])>();
                var typeCount = types == 0 ? 0 : ObjC.Send(types, "count");
                for (nint at = 0; at < typeCount; at++)
                {
                    var type = ObjC.Send(types, "objectAtIndex:", at);
                    // A type whose owner provides no data (it quit, or refused) is left out; the rest of the item stays.
                    var data = ObjC.Send(item, "dataForType:", type);
                    if (data == 0)
                    {
                        continue;
                    }

                    var bytes = new byte[(int)ObjC.Send(data, "length")];
                    if (bytes.Length > 0)
                    {
                        Marshal.Copy(ObjC.Send(data, "bytes"), bytes, 0, bytes.Length);
                    }

                    kept.Add((Cf.ToManaged(type), bytes));
                }

                saved.Add(kept);
            }

            return new Contents(saved);
        }

        public bool Restore(Contents contents)
        {
            ObjC.Send(_board, "clearContents");
            var written = ObjC.Send(ObjC.Class("NSMutableArray"), "array");
            var any = false;
            foreach (var types in contents.Items.Where(types => types.Count > 0))
            {
                var item = ObjC.Send(ObjC.Class("NSPasteboardItem"), "new");
                try
                {
                    foreach (var (type, bytes) in types)
                    {
                        var data = Data(bytes);
                        ObjC.WithString(type, name => ObjC.Send(item, "setData:forType:", data, name));
                    }

                    ObjC.Send(written, "addObject:", item);
                    any = true;
                }
                finally
                {
                    // The array holds the item now.
                    ObjC.Send(item, "release");
                }
            }

            // An empty pasteboard is restored by the clear alone.
            return !any || (ObjC.Send(_board, "writeObjects:", written) & 0xFF) != 0;
        }

        /// <summary>An <c>NSData</c> of <paramref name="bytes"/>: upstream's <c>NSData::with_bytes</c>, which C# writes out for an empty array and a pinned pointer.</summary>
        private static nint Data(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                return ObjC.Send(ObjC.Class("NSData"), "data");
            }

            fixed (byte* pointer = bytes)
            {
                return ObjC.Send(ObjC.Class("NSData"), "dataWithBytes:length:", (nint)pointer, bytes.Length);
            }
        }
    }
}
