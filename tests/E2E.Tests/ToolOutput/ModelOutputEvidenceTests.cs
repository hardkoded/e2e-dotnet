// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using ToolOutputs = global::E2E.ToolOutput;

namespace E2E.Tests.ToolOutput;

/// <summary>Upstream's <c>describe('modelOutputEvidence')</c> (<c>tool-output.test.ts</c>).</summary>
public sealed class ModelOutputEvidenceTests
{
    [Fact]
    public void Keeps_the_text_and_JSON_the_model_reads_and_no_media()
    {
        Assert.Equal(
            "code TK-1",
            ToolOutputs.ModelOutputEvidence(new AgentToolModelOutput.Text("code TK-1"))!.GetValue<string>()
        );
        Assert.Equal(
            """{"id":"TK-2"}""",
            ToolOutputs
                .ModelOutputEvidence(new AgentToolModelOutput.Json(new JsonObject { ["id"] = "TK-2" }))!
                .ToJsonString()
        );
        Assert.Equal(
            """["TK-3",null]""",
            ToolOutputs
                .ModelOutputEvidence(
                    new AgentToolModelOutput.Content([
                        new AgentToolOutputPart.Text("TK-3"),
                        new AgentToolOutputPart.Media("AAAA", "image/png"),
                    ])
                )!
                .ToJsonString()
        );
    }
}
