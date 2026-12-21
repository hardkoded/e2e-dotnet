// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests.AiTrace;

// The other two tests of upstream's describe isolate runs that share one process with the host's own AI SDK calls. The port has no AI SDK
// and a recorder per session, so there is no process-wide registration to isolate. Tracked in #4225.
/// <summary>Upstream's <c>AiTraceCollector</c> describe.</summary>
public sealed class AiTraceCollectorTests
{
    [Fact]
    public void Withholds_a_partial_trace_if_any_worker_failed_to_serialize()
    {
        var collector = new AiTraceCollector();

        collector.Merge(new AiTraceDocument { Failed = true });
        collector.Merge(new AiTraceDocument { ResourceSpans = [new JsonObject { ["scopeSpans"] = "ok" }] });

        var error = Assert.Throws<InvalidOperationException>(() => collector.Document());
        Assert.Equal("could not serialize the AI trace", error.Message);
    }
}
