// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/snapshot/deferred.rs</c>.</summary>
public sealed class DeferredTests
{
    [Fact]
    public void Puts_children_read_late_back_in_their_places()
    {
        List<string> children = ["header", "row 3", "column"];
        Snapshot.Merge(children, [0, 3, 6], [(1, "row 1"), (2, "row 2"), (4, "row 4")]);
        Assert.Equal(["header", "row 1", "row 2", "row 3", "row 4", "column"], children);

        List<string> noneEarly = [];
        Snapshot.Merge(noneEarly, [], [(0, "row 0"), (1, "row 1")]);
        Assert.Equal(["row 0", "row 1"], noneEarly);

        List<string> nothingLate = ["row 0"];
        Snapshot.Merge(nothingLate, [0], []);
        Assert.Equal(["row 0"], nothingLate);
    }
}
