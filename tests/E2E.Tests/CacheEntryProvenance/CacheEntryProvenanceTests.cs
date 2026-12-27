// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.TraceCacheReplay;

namespace E2E.Tests.CacheEntryProvenance;

// .NET-only: upstream has no `it` for a malformed `recordedFor` (its `readProvenance` in cache/trace-read.ts is covered only through
// the integration runs). The port keeps the provenance fields flat on the entry, so `CacheEntry.HasValidProvenance` is checked here.
public sealed class CacheEntryProvenanceTests
{
    [Fact]
    public async Task An_entry_the_port_recorded_replays_with_its_provenance_unchanged()
    {
        var directory = ConfigTests.TempCache();
        await TraceCacheReplayHarness.RunTargetAsync(directory, "web");

        var (step, calls) = await TraceCacheReplayHarness.RunTargetAsync(directory, "web");

        Assert.Equal(0, calls);
        Assert.Equal("self-finalized", step.Cache?.Mode);
    }

    [Theory]
    [InlineData("targetId", "")]
    [InlineData("targetId", "   ")]
    [InlineData("test", "")]
    [InlineData("callIndex", -1)]
    public async Task Malformed_provenance_makes_the_entry_a_miss(string field, object value)
    {
        var directory = ConfigTests.TempCache();
        await TraceCacheReplayHarness.RunTargetAsync(directory, "web");
        Edit(directory, field, value);

        Assert.Equal("invalid-entry", ReasonOf(directory));
    }

    [Fact]
    public async Task An_over_long_target_id_makes_the_entry_a_miss()
    {
        var directory = ConfigTests.TempCache();
        await TraceCacheReplayHarness.RunTargetAsync(directory, "web");
        Edit(directory, "targetId", new string('t', 301));

        Assert.Equal("invalid-entry", ReasonOf(directory));
    }

    [Fact]
    public async Task A_non_text_target_id_makes_the_entry_a_miss()
    {
        var directory = ConfigTests.TempCache();
        await TraceCacheReplayHarness.RunTargetAsync(directory, "web");
        Edit(directory, "targetId", 7);

        Assert.Equal("invalid-entry", ReasonOf(directory));
    }

    private static string? ReasonOf(string directory)
    {
        var file = Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern));
        return new FileStepCache(directory).Read(RecordingFiles.KeyOf(file)).Reason;
    }

    private static void Edit(string directory, string field, object value)
    {
        var line = field switch
        {
            "targetId" => "target",
            "callIndex" => "  repeat",
            _ => field,
        };
        var text = value is string quoted ? "\"" + quoted + "\"" : value.ToString();
        RecordingFiles.SetLine(Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern)), line, text);
    }

    // The file holds neither the agent nor the params digest, so only a custom store can return a malformed one.
    [Theory]
    [InlineData("", null)]
    [InlineData(null, "ABC")]
    public void Malformed_agent_or_params_digest_of_a_stored_entry_is_a_miss(string? agent, string? paramsDigest)
    {
        var entry = new CacheEntry
        {
            Agent = agent,
            ParamsDigest = paramsDigest,
            Actions = [new RecordedAction { Kind = "back" }],
            Verify = [new ReplayCheck { Text = "Upgraded", Check = "visible" }],
        };

        Assert.Null(TraceRead.ReadTraceEntry(entry));
    }
}
