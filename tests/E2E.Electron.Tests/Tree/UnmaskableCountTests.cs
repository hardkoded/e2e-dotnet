// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Electron.Tests.Tree.TreeTestHelpers;

namespace E2E.Electron.Tests.Tree;

/// <summary>Ported from <c>describe('unmaskableCount')</c> in upstream's <c>packages/electron/tests/unit/tree.test.ts</c>.</summary>
public sealed class UnmaskableCountTests
{
    // strings: 0 '#document', 1 'BODY', 2 'DIV', 3 'INPUT', 4 'type', 5 'password', 6 'closed', 7 'open', 8 'IFRAME', 9 'text'
    private static readonly List<string> Strings =
    [
        "#document",
        "BODY",
        "DIV",
        "INPUT",
        "type",
        "password",
        "closed",
        "open",
        "IFRAME",
        "text",
    ];

    /// <summary>A document of <c>#document &gt; BODY &gt; DIV(host) &gt; child</c>, the child inside a shadow root of the given type, laid out or not.</summary>
    private static SnapshotDocument DocumentWith(
        int name,
        int[]? attributes = null,
        int? shadow = null,
        bool? rendered = null,
        int? nested = null
    )
    {
        List<int> names = [0, 1, 2, name];
        List<int> parents = [-1, 0, 1, 2];
        List<int> shadowIndex = [];
        List<int> shadowValue = [];
        if (nested is null)
        {
            if (shadow is not null)
            {
                shadowIndex.Add(3);
                shadowValue.Add(shadow.Value);
            }
        }
        else
        {
            // The child sits in a shadow root of its own (`nested`), under a host that is itself inside a `shadow` root.
            names.Insert(3, 2);
            parents.Add(3);
            shadowIndex.AddRange([3, 4]);
            shadowValue.AddRange([shadow!.Value, nested.Value]);
        }

        var last = names.Count - 1;
        return new SnapshotDocument
        {
            Nodes = new SnapshotNodes
            {
                NodeName = names,
                ParentIndex = parents,
                Attributes = [.. names.Select((_, at) => (IReadOnlyList<int>)(at == last ? attributes ?? [] : []))],
                ShadowRootType = new RareStrings(shadowIndex, shadowValue),
            },
            Layout = new SnapshotLayout
            {
                NodeIndex = rendered == false ? [0, 1, 2] : [.. names.Select((_, at) => at)],
                Bounds = [],
            },
        };
    }

    [Fact]
    public void Counts_a_rendered_password_field_or_nested_document_inside_a_closed_shadow_root()
    {
        Assert.Equal(1, new DomSnapshot(DocumentWith(3, [4, 5], shadow: 6), Strings).UnmaskableCount());
        Assert.Equal(1, new DomSnapshot(DocumentWith(8, shadow: 6), Strings).UnmaskableCount());
    }

    [Fact]
    public void Counts_one_inside_an_open_shadow_root_that_a_closed_one_holds()
    {
        Assert.Equal(1, new DomSnapshot(DocumentWith(3, [4, 5], shadow: 6, nested: 7), Strings).UnmaskableCount());
    }

    [Fact]
    public void Leaves_out_what_a_selector_reaches_what_is_not_rendered_and_what_holds_no_secret()
    {
        Assert.Equal(0, new DomSnapshot(DocumentWith(3, [4, 5], shadow: 7), Strings).UnmaskableCount());
        Assert.Equal(0, new DomSnapshot(DocumentWith(3, [4, 5]), Strings).UnmaskableCount());
        Assert.Equal(
            0,
            new DomSnapshot(DocumentWith(3, [4, 5], shadow: 6, rendered: false), Strings).UnmaskableCount()
        );
        Assert.Equal(0, new DomSnapshot(DocumentWith(3, [4, 9], shadow: 6), Strings).UnmaskableCount());
    }

    [Fact]
    public void Names_a_control_by_its_text_not_its_icon_fonts_glyph_and_keeps_a_name_of_glyphs_alone()
    {
        List<AXNode> Renamed(string from, string to) =>
            [
                .. Captured.Ax.Select(node =>
                    Fields.StringOf(node.Name) == from && Fields.StringOf(node.Role) == "button"
                        ? node with
                        {
                            Name = new AXValue(to),
                        }
                        : node
                ),
            ];
        foreach (var mode in new[] { ProjectionMode.Tree, ProjectionMode.Node })
        {
            Assert.Contains("Sign in", ButtonNames(Project(mode, ax: Renamed("Sign in", " Sign in")).Root));
            Assert.Contains("Save all", ButtonNames(Project(mode, ax: Renamed("Sign in", "Save  all")).Root));
            Assert.Contains("", ButtonNames(Project(mode, ax: Renamed("Sign in", "")).Root));
        }
    }

    private static List<string?> ButtonNames(E2E.Engine.SemanticNode root) =>
        [.. All(root).Where(node => node.Role == "button").Select(node => node.Name)];
}
