// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;

namespace E2E;

/// <summary>
/// What <see cref="ScreenFold.FoldListing"/> returns (upstream's <c>FoldedListing</c>): the text to show, how many of the listing's nodes it
/// shows, and whether the listing it was given passes the limits.
/// </summary>
internal sealed record FoldedListing(string Text, int Shown, int Total, bool OverLimit);

/// <summary>
/// A large screen folded to what a coding agent needs to see to act (upstream's <c>screen-fold.ts</c>).
/// <para>
/// A desktop app's screen can list over a thousand nodes (a file panel's rows, a table's cells), and a coding agent's every later turn
/// sends the listing again with the conversation. Folding keeps the listing small and leaves the rest to code, which reads anything it
/// needs (<c>allTextContents()</c>, <c>count()</c>, <c>screen.tree()</c>):
/// </para>
/// <list type="bullet">
/// <item>A node the app reports hidden (scrolled out, collapsed) is counted, not listed, with what is under it.</item>
/// <item>
/// A run of more than <c>FoldRun</c> siblings of one role keeps its first <c>FoldHead</c> and its last <c>FoldTail</c>, and one line
/// counts the rest. A member that holds the focus or a selection stays listed, since the whole screen is the only place focus shows
/// (diffs leave it out): the stretches on either side of it fold on their own. A state on more than <c>MaxMarked</c> visible nodes marks
/// nothing (the desktop engine can report every cell of a focused outline focused), so it keeps nothing listed.
/// </item>
/// <item>A run of controls folds only past <c>FoldControlRun</c>: each control is something to act on, and a keypad folded at twelve hides the keys.</item>
/// <item>The whole listing stops at <c>MaxLines</c> lines or <c>MaxChars</c> characters, with a line that counts the lines left out.</item>
/// </list>
/// <para>
/// Folding changes only what is shown. Node ids, the diffs later screens are compared by, and locators read the whole listing. The
/// structure is read off the indentation, which the node formatter caps at a depth: nodes past it read as siblings of each other, so a
/// run there can fold across levels.
/// </para>
/// </summary>
internal static partial class ScreenFold
{
    // A run of siblings of one role longer than this is folded.
    private const int FoldRun = 12;

    // A run of controls is folded only past this.
    private const int FoldControlRun = 60;

    // How many nodes of a folded run are listed at its start.
    private const int FoldHead = 6;

    // How many nodes of a folded run are listed at its end.
    private const int FoldTail = 2;

    // The most lines a folded listing has, its notes included.
    private const int MaxLines = 250;

    // The most characters a folded listing has: a line holds up to a few hundred characters of text.
    private const int MaxChars = 24_000;

    // A marking state carried by more visible nodes than this picks out none of them.
    private const int MaxMarked = 3;

    // The roles of controls, which fold only in far longer runs. `key` is a key of the iOS soft keyboard, as the mobile engine lists it.
    private static readonly HashSet<string> Controls = new(StringComparer.Ordinal)
    {
        "button",
        "checkbox",
        "radio",
        "switch",
        "textbox",
        "searchbox",
        "combobox",
        "listbox",
        "slider",
        "spinbutton",
        "link",
        "menuitem",
        "menuitemcheckbox",
        "menuitemradio",
        "tab",
        "option",
        "disclosure",
        "menubutton",
        "colorwell",
        "incrementor",
        "key",
    };

    // States that keep a node of a folded run listed: where typing goes, and what the app has chosen.
    private static readonly string[] MarkedStates = ["focused", "selected"];

    private sealed class ListedNode(int depth, string role, string line, bool hidden, string[] marks)
    {
        public int Depth { get; } = depth;

        public string Role { get; } = role;

        public string Line { get; } = line;

        public bool Hidden { get; } = hidden;

        // The marking states the node itself carries.
        public string[] Marks { get; } = marks;

        public List<ListedNode> Children { get; } = [];
    }

    private readonly record struct Entry(string Line, bool Node);

    /// <summary>
    /// The listing folded: hidden nodes counted, long runs of siblings cut to their ends, and the whole capped. Lines that name no node
    /// (a truncation marker) stay at the end.
    /// </summary>
    public static FoldedListing FoldListing(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (roots, notes) = ParseListing(text);
        var marks = MarkingStates(roots);
        var output = new List<Entry>();

        void RenderSiblings(List<ListedNode> siblings, int depth)
        {
            var shown = siblings.Where(sibling => !sibling.Hidden).ToList();
            var index = 0;
            while (index < shown.Count)
            {
                var role = shown[index].Role;
                var end = index;
                while (end < shown.Count && shown[end].Role == role)
                {
                    end++;
                }

                var run = shown.GetRange(index, end - index);
                if (run.Count > (Controls.Contains(role) ? FoldControlRun : FoldRun))
                {
                    var folded = new List<ListedNode>();

                    void Flush()
                    {
                        if (folded.Count == 0)
                        {
                            return;
                        }

                        var lines = folded.Sum(SubtreeSize);
                        output.Add(
                            new Entry(
                                new string(' ', depth)
                                    + "… "
                                    + Plural(folded.Count, "more " + (role.Length == 0 ? "node" : role))
                                    + " like these ("
                                    + Plural(lines, "line")
                                    + " folded)",
                                false
                            )
                        );
                        folded.Clear();
                    }

                    for (var at = 0; at < run.Count; at++)
                    {
                        var node = run[at];
                        if (at < FoldHead || at >= run.Count - FoldTail || HoldsMark(node, marks))
                        {
                            Flush();
                            Render(node);
                        }
                        else
                        {
                            folded.Add(node);
                        }
                    }

                    Flush();
                }
                else
                {
                    foreach (var node in run)
                    {
                        Render(node);
                    }
                }

                index = end;
            }

            var hidden = siblings.Where(sibling => sibling.Hidden).Sum(SubtreeSize);
            if (hidden > 0)
            {
                output.Add(
                    new Entry(
                        new string(' ', depth) + "… " + Plural(hidden, "hidden node") + " (scrolled out or collapsed)",
                        false
                    )
                );
            }
        }

        void Render(ListedNode node)
        {
            output.Add(new Entry(node.Line, true));
            RenderSiblings(node.Children, node.Depth + 1);
        }

        RenderSiblings(roots, 0);
        var total = roots.Sum(SubtreeSize);

        // The cap line and the notes count toward the limits, so they are taken off the budget first.
        static string CapLine(int left) => "… " + Plural(left, "more line") + " not shown.";
        var noteChars = notes.Sum(note => note.Length + 1);
        bool Fits(int lines, int chars) => lines + notes.Count <= MaxLines && chars + noteChars <= MaxChars;
        var kept = 0;
        var chars = 0;
        while (kept < output.Count && Fits(kept + 1, chars + output[kept].Line.Length + 1))
        {
            chars += output[kept].Line.Length + 1;
            kept++;
        }

        if (kept < output.Count)
        {
            while (kept > 0 && !Fits(kept + 1, chars + CapLine(output.Count - kept).Length + 1))
            {
                kept--;
                chars -= output[kept].Line.Length + 1;
            }
        }

        var listed = output.GetRange(0, kept);
        var result = listed.Select(entry => entry.Line).ToList();
        if (kept < output.Count)
        {
            result.Add(CapLine(output.Count - kept));
        }

        result.AddRange(notes);
        return new FoldedListing(
            string.Join('\n', result),
            listed.Count(entry => entry.Node),
            total,
            text.Split('\n').Length > MaxLines || text.Length > MaxChars
        );
    }

    // The role a node line names: the token after the id, unless that token is the name, a field, or the states (a role-less text holder lists none).
    private static string RoleOf(string? token) =>
        token is null || token.StartsWith('"') || token.StartsWith('[') || token.Contains('=') ? "" : token;

    // The node lines as a forest, and the lines that name no node (the truncation markers), in order.
    private static (List<ListedNode> Roots, List<string> Notes) ParseListing(string text)
    {
        var roots = new List<ListedNode>();
        var notes = new List<string>();
        var stack = new List<ListedNode>();
        foreach (var line in text.Split('\n'))
        {
            var match = NodeLine().Match(line);
            if (!match.Success)
            {
                if (line.Trim().Length != 0)
                {
                    notes.Add(line);
                }

                continue;
            }

            var statesMatch = States().Match(line);
            var states = statesMatch.Success ? statesMatch.Groups[1].Value.Split(' ') : [];
            var node = new ListedNode(
                match.Groups[1].Length,
                RoleOf(match.Groups[3].Success ? match.Groups[3].Value : null),
                line,
                states.Contains("hidden"),
                MarkedStates.Where(state => states.Contains(state)).ToArray()
            );
            while (stack.Count > 0 && stack[^1].Depth >= node.Depth)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (stack.Count == 0)
            {
                roots.Add(node);
            }
            else
            {
                stack[^1].Children.Add(node);
            }

            stack.Add(node);
        }

        return (roots, notes);
    }

    // The node and every node under it.
    private static int SubtreeSize(ListedNode node) => 1 + node.Children.Sum(SubtreeSize);

    // Whether the node or a shown node under it carries one of `marks`.
    private static bool HoldsMark(ListedNode node, HashSet<string> marks) =>
        node.Marks.Any(marks.Contains) || node.Children.Any(child => !child.Hidden && HoldsMark(child, marks));

    // The marking states few enough nodes carry to pick them out.
    private static HashSet<string> MarkingStates(List<ListedNode> roots)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        void Count(ListedNode node)
        {
            if (node.Hidden)
            {
                return;
            }

            foreach (var mark in node.Marks)
            {
                counts[mark] = counts.GetValueOrDefault(mark) + 1;
            }

            foreach (var child in node.Children)
            {
                Count(child);
            }
        }

        foreach (var root in roots)
        {
            Count(root);
        }

        return counts
            .Where(entry => entry.Value <= MaxMarked)
            .Select(entry => entry.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string Plural(int count, string word) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + word + (count == 1 ? "" : "s");

    // A node line: indent, id, and the token after the id, which is the role unless the node has none.
    [GeneratedRegex(@"^( *)#(\S+)(?: (\S+))?", RegexOptions.CultureInvariant)]
    private static partial Regex NodeLine();

    // The states bracket, always a line's last token.
    [GeneratedRegex(@"\[([^\]]*)\]\z", RegexOptions.CultureInvariant)]
    private static partial Regex States();
}
