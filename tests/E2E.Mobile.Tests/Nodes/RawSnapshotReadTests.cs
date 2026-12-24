// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile;

namespace E2E.Mobile.Tests.Nodes;

public sealed class RawSnapshotReadTests
{
    [Fact]
    public void Reads_a_snapshot_containing_a_mixed_checked_node()
    {
        var json = """
            {
              "nodes": [
                { "ref": "@e1", "type": "application", "label": "Shop" },
                { "ref": "@e2", "type": "checkbox", "label": "All", "checked": "mixed" }
              ],
              "viewport": { "width": 390, "height": 844 }
            }
            """;
        var snapshot = MobileSurface.RawSnapshot.Read(JsonNode.Parse(json));

        Assert.Equal(2, snapshot.Nodes.Count);
        var mixed = Assert.Single(snapshot.Nodes, node => node.CheckedIsMixed);
        Assert.Null(mixed.Checked);
        Assert.Equal("@e2", mixed.Ref);
    }
}
