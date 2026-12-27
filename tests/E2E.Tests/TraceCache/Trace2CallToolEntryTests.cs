// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Tests.TraceCache;

/// <summary>
/// <c>describe('trace-2 callTool entry')</c> of <c>trace-cache.test.ts</c>. "An input holding a Date" and "an input holding a cycle" are not ported: a JSON
/// node holds no <c>Date</c> and cannot hold a cycle, so the port cannot build either input.
/// </summary>
public sealed class Trace2CallToolEntryTests
{
    private static RecordedAction Call() =>
        new()
        {
            Kind = "callTool",
            Summary = "tool read_inbox",
            Tool = "read_inbox",
            Input = new JsonObject { ["to"] = "ada@test" },
            OutputDigest = new string('a', 64),
        };

    private static RecordedAction Tap() =>
        new()
        {
            Kind = "tap",
            Summary = "tap button \"Save\"",
            Role = "button",
            Name = "Save",
        };

    private static CacheEntry Entry(RecordedAction call) =>
        new()
        {
            Route = "/storage",
            EndRoute = "/storage",
            Actions = [call, Tap()],
            Verify = [new ReplayCheck { Text = "Upgraded", Check = "visible" }],
        };

    [Fact]
    public void Reads_a_stored_tool_call_as_a_valid_entry()
    {
        Assert.NotNull(TraceRead.ReadTraceEntry(Entry(Call())));
    }

    /// <summary>Port of upstream's "reads a stored tool call with a path the tool cannot enforce as an invalid entry".</summary>
    [Fact]
    public void Reads_a_stored_tool_call_with_a_path_the_tool_cannot_enforce_as_an_invalid_entry()
    {
        var call = Call();
        call.OnPath = "/checkout";

        Assert.Null(TraceRead.ReadTraceEntry(Entry(call)));
    }

    [Fact]
    public void Reads_a_stored_tool_call_with_no_output_digest_as_an_invalid_entry()
    {
        var call = Call();
        call.OutputDigest = null;

        Assert.Null(TraceRead.ReadTraceEntry(Entry(call)));
    }

    [Fact]
    public void Reads_a_stored_tool_call_with_an_input_past_the_size_cap_as_an_invalid_entry()
    {
        var call = Call();
        call.Input = new JsonObject { ["body"] = new string('x', 17_000) };

        Assert.Null(TraceRead.ReadTraceEntry(Entry(call)));
    }

    [Fact]
    public void Reads_a_stored_tool_call_with_an_input_holding_NaN_as_an_invalid_entry()
    {
        var call = Call();
        call.Input = new JsonObject { ["item"] = System.Text.Json.Nodes.JsonValue.Create(double.NaN) };

        Assert.Null(TraceRead.ReadTraceEntry(Entry(call)));
    }
}
