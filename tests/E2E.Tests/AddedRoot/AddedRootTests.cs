// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AddedRoot;

/// <summary>
/// .NET-only (#4575): the root <see cref="EngineHandleAdapter.ToSnapshot"/> puts over an observation's roots is told apart from an engine's own
/// root. Upstream has one tree root and no added one, so no upstream <c>it</c> covers this.
/// </summary>
public sealed class AddedRootTests
{
    private static SessionObservation Observed(EngineSnapshot snapshot) =>
        new()
        {
            Kind = "semantic",
            Root = snapshot.Root.Ref,
            Revision = "1",
            CapturedAt = "",
            Viewport = snapshot.Viewport,
            Redaction = new ObservationRedaction(0, 0),
            Tree = EngineSessionFactory.StampRevision(snapshot.Root, "1"),
        };

    [Theory]
    [InlineData("root")]
    [InlineData(null)]
    public void Lists_an_engine_root_shaped_like_the_added_one(string? role)
    {
        var own = new SemanticNode(new NodeRef("root", ""), role, Children: [new(new NodeRef("a", ""), "button")]);

        var listed = Observed(new EngineSnapshot(own, new())).Roots();

        Assert.Equal(["root"], listed.Select(node => node.Ref.Id));
    }

    [Fact]
    public void Leaves_the_added_root_out_of_the_listing()
    {
        var observation = new Observation
        {
            Route = "/",
            Roots = [new(new NodeRef("a", ""), "button"), new(new NodeRef("b", ""), "link")],
        };

        var listed = Observed(EngineHandleWrap.SnapshotOf(observation)).Roots();

        Assert.Equal(["a", "b"], listed.Select(node => node.Ref.Id));
    }
}
