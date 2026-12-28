// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.MacOs;

/// <summary>
/// The items of a long list that are out of view, read after the rest of the window. A window with a table of a thousand rows would otherwise spend the
/// node budget on rows no one sees, and leave out what comes after the table: its column headers, the toolbar, the search field.
/// An item is out of view when its own frame lies wholly outside the part of the screen the list shows in, so no pixel of it is drawn: leaving it out
/// of a read (<c>Elided</c>) hides nothing a screenshot shows. The rows that are on screen are read in their place, as before. Upstream's
/// <c>snapshot/deferred.rs</c>.
/// </summary>
internal static partial class Snapshot
{
    /// <summary>The number of children a list must exceed before its items out of view are read last (more than this many). A shorter list is read in order, as it always was.</summary>
    internal const int LongList = 100;

    /// <summary>The children of one long list left for the end of the read.</summary>
    private sealed record Deferred(
        RawNode Node,
        List<RawNode> Children,
        int Level,
        Rect? Clip,
        IReadOnlyList<int> Listed,
        IReadOnlyList<(int Index, Element Element)> Pending
    );

    /// <summary>What a read of one deferred child changes, so that a child cut short can be taken back whole.</summary>
    private readonly record struct Mark(
        int Refs,
        int Content,
        int Deferred,
        bool Complete,
        bool TimedOut,
        bool Truncated,
        int Lost
    );

    /// <summary>
    /// Puts the children read late back in their places among the ones listed in order. <paramref name="listed"/> holds the place of each child in
    /// <paramref name="children"/>; <paramref name="read"/> holds the late ones with theirs. Both are in order. Upstream's <c>merge</c>.
    /// </summary>
    internal static void Merge<T>(List<T> children, IReadOnlyList<int> listed, IReadOnlyList<(int Index, T Node)> read)
    {
        if (read.Count == 0)
        {
            return;
        }

        var early = children.Take(listed.Count).ToList();
        children.Clear();
        int next = 0,
            late = 0;
        while (next < early.Count || late < read.Count)
        {
            if (next < early.Count && (late >= read.Count || listed[next] < read[late].Index))
            {
                children.Add(early[next++]);
            }
            else
            {
                children.Add(read[late++].Node);
            }
        }
    }

    internal sealed partial class Walk
    {
        /// <summary>The children of long lists left for the end of the read, in the order the walk met the lists.</summary>
        private readonly List<Deferred> _deferred = [];

        /// <summary>
        /// Which of a list's children are out of view, by index; empty for a list read in order: a short one, one whose part of the screen is
        /// unknown, or one whose scan the deadline or the app stalling stopped, so the walk reads it in order and stops where it always did. A child
        /// whose frame the app did not give is read in its place: nothing proves it out of view. So is an open menu or a popover, which floats above
        /// the window and is not hidden by the list's frame, as the walk never marks one out of view: its role comes in the same call as its frame.
        /// Upstream's <c>out_of_view</c>.
        /// </summary>
        private List<bool> OutOfView(string role, IReadOnlyList<Element> children, Rect? clip)
        {
            if (clip is not { } limit || !Roles.Large(role) || children.Count <= LongList)
            {
                return [];
            }

            var outside = new List<bool>(children.Count);
            foreach (var child in children)
            {
                if (Expired)
                {
                    return [];
                }

                var read = child.Attributes(["AXPosition", "AXSize", "AXRole"]);
                if (!read.IsOk)
                {
                    if (read.Error == AxError.CannotComplete)
                    {
                        return [];
                    }

                    outside.Add(false);
                    continue;
                }

                var values = read.Value!;
                if (values[2]?.Text is { } axRole && Floats(Roles.Role(axRole, null)))
                {
                    outside.Add(false);
                }
                else if (values[0] is AxValue.PointValue point && values[1] is AxValue.SizeValue size)
                {
                    outside.Add(Outside(new Rect(point.X, point.Y, size.Width, size.Height), limit));
                }
                else
                {
                    outside.Add(false);
                }
            }

            return outside;
        }

        /// <summary>
        /// Leaves a list's children out of view for the end of the read, or out of it: <c>Elided</c> counts them until <see cref="Fill"/> reads them.
        /// Upstream's <c>defer</c>.
        /// </summary>
        private void Defer(
            RawNode node,
            List<RawNode> children,
            int level,
            Rect? clip,
            IReadOnlyList<int> listed,
            IReadOnlyList<(int Index, Element Element)> pending
        )
        {
            if (pending.Count > 0 && OffscreenItems)
            {
                _deferred.Add(new Deferred(node, children, level, clip, listed, pending));
            }
        }

        /// <summary>
        /// Reads the children left for the end, list by list, in the order the walk met them, while the node budget and the deadline allow. A child
        /// the budget, the deadline, or a stall cuts short is taken back whole and the rest stay out: they are out of view, so the read is still
        /// whole for what the window shows. Upstream's <c>fill</c>.
        /// </summary>
        public void Fill()
        {
            // The list grows while it is read: a row that is a list of its own defers its children too.
            for (var id = 0; id < _deferred.Count; id++)
            {
                var job = _deferred[id];
                var total = job.Pending.Count;
                var done = 0;
                var read = new List<(int Index, RawNode Node)>();
                foreach (var (index, element) in job.Pending)
                {
                    if (Expired || _nodes >= MaxNodes)
                    {
                        break;
                    }

                    var mark = MarkRead();
                    var child = Node(element, job.Level, false, job.Clip, true);
                    if (CutSince(mark))
                    {
                        Restore(mark);
                        break;
                    }

                    done++;
                    if (child is not null)
                    {
                        read.Add((index, child));
                    }
                }

                job.Node.Elided = total - done == 0 ? null : total - done;
                Merge(job.Children, job.Listed, read);
            }
        }

        private Mark MarkRead() =>
            new(Refs.Count, _content.Count, _deferred.Count, Complete, TimedOut, Truncated, _lost);

        /// <summary>Whether the read since <paramref name="mark"/> was cut short: by the node budget, the deadline, or an element that did not answer.</summary>
        private bool CutSince(Mark mark) =>
            Truncated != mark.Truncated || TimedOut != mark.TimedOut || Complete != mark.Complete || _lost != mark.Lost;

        /// <summary>Takes back everything read since <paramref name="mark"/>: its refs, its text, the lists found in it, and what it cut.</summary>
        private void Restore(Mark mark)
        {
            Refs.RemoveRange(mark.Refs, Refs.Count - mark.Refs);
            _content.RemoveRange(mark.Content, _content.Count - mark.Content);
            _deferred.RemoveRange(mark.Deferred, _deferred.Count - mark.Deferred);
            Complete = mark.Complete;
            TimedOut = mark.TimedOut;
            Truncated = mark.Truncated;
            _lost = mark.Lost;
        }
    }
}
