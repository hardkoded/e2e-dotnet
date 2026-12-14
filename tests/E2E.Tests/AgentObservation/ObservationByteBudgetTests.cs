// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AgentObservation;

/// <summary>Upstream's <c>describe('observation byte budget')</c> (<c>tests/unit/agent-observation.test.ts</c>).</summary>
public sealed class ObservationByteBudgetTests
{
    [Fact]
    public void Counts_UTF8_bytes_for_multibyte_labels_and_either_truncation_marker()
    {
        var link = new SemanticNode(
            new NodeRef("link", ""),
            Role: "link",
            Name: string.Concat(Enumerable.Repeat("東京🧭", 12))
        );
        foreach (var truncated in new[] { false, true })
        {
            foreach (var maxBytes in new[] { 128, 512 })
            {
                var prepared = global::E2E.AgentObservation.PrepareObservation(
                    (
                        new Observation
                        {
                            Route = "/",
                            Truncated = truncated,
                            Roots = [new SemanticNode(new NodeRef("root", ""), Role: "document", Children: [link])],
                        }
                    ).ToSession(),
                    new PrepareObservationOptions { Redactor = Redactor.None, MaxBytes = maxBytes }
                );

                Assert.Equal(PreparedKind.Semantic, prepared.Kind);
                Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(prepared.Text), prepared.Bytes);
                Assert.True(prepared.Bytes <= maxBytes);
                Assert.Equal(maxBytes == 512, prepared.Text.Contains("東京", StringComparison.Ordinal));
                Assert.Equal(truncated || maxBytes == 128, prepared.Truncated);
            }
        }
    }

    [Fact]
    public void Never_exceeds_the_budget_including_the_truncation_marker()
    {
        // The budget is what keeps a request under the per-call token ceiling, so overshooting it by the marker length can tip a large page over.
        var children = Enumerable
            .Range(0, 400)
            .Select(index => new SemanticNode(
                new NodeRef("c" + index, ""),
                Role: "button",
                Name: "Button number " + index
            ))
            .ToList();
        foreach (var maxBytes in new[] { 200, 512, 2_048, 4_096 })
        {
            var prepared = global::E2E.AgentObservation.PrepareObservation(
                (
                    new Observation
                    {
                        Route = "/",
                        Roots = [new SemanticNode(new NodeRef("n1", ""), Role: "document", Children: children)],
                    }
                ).ToSession(),
                new PrepareObservationOptions { Redactor = Redactor.None, MaxBytes = maxBytes }
            );

            Assert.Equal(PreparedKind.Semantic, prepared.Kind);
            Assert.True(prepared.Bytes <= maxBytes, "within " + maxBytes);
            Assert.True(prepared.Truncated);
            Assert.Contains("[observation truncated", prepared.Text, StringComparison.Ordinal);
        }
    }
}
