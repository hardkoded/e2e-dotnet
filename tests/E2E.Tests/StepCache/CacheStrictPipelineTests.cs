// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.StepCache.StepCachePipelineTests;

namespace E2E.Tests.StepCache;

/// <summary>
/// "fails a step whose recording diverged instead of handing it off, and keeps the cache detail" is covered by <c>ConfigTests.Strict_mode_fails_a_stale_recording</c>.
/// </summary>
public sealed class CacheStrictPipelineTests
{
    [Fact]
    public async Task Fails_a_step_with_no_recording_and_a_recording_too_long_to_replay_through_the_pipeline()
    {
        var missing = await StepAsync(
            StorageWorld(),
            new FileStepCache(CoreTests.TempCache()),
            "/storage",
            null,
            Script(ModelResponses.Tap("button", "Save marker")),
            strict: true
        );
        Assert.Equal("REPLAY_MISSING", Assert.IsType<AgentException>(missing.Error).Code);

        var truncated = new CacheEntry
        {
            Route = "/storage",
            Truncated = true,
            Verify =
            [
                new ReplayCheck
                {
                    Role = "status",
                    Name = "Marker saved",
                    Check = "exact",
                    Expected = "Marker saved",
                },
            ],
            Actions =
            [
                .. Enumerable
                    .Range(0, 50)
                    .Select(_ => new RecordedAction
                    {
                        Kind = "tap",
                        Role = "button",
                        Name = "Save marker",
                    }),
            ],
        };
        var step = await StepAsync(
            StorageWorld(),
            new FixedEntryCache(truncated),
            "/storage",
            null,
            Script(ModelResponses.Tap("button", "Save marker")),
            strict: true
        );

        var error = Assert.IsType<AgentException>(step.Error);
        Assert.Equal("REPLAY_MISSING", error.Code);
        Assert.Contains("split the step into smaller goals", error.Message, StringComparison.Ordinal);
    }

    private sealed class FixedEntryCache(CacheEntry entry) : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key) => new() { Entry = entry };

        public int? Write(string key, CacheEntry written) => 0;

        public void Delete(string key) { }
    }

    [Fact]
    public async Task Fails_an_entry_it_cannot_read_and_a_recording_made_on_another_screen_through_the_pipeline()
    {
        var unreadable = await StepAsync(
            StorageWorld(),
            new MalformedCache(),
            "/storage",
            null,
            Script(),
            strict: true
        );
        Assert.Equal("REPLAY_STALE", Assert.IsType<AgentException>(unreadable.Error).Code);

        var directory = CoreTests.TempCache();
        var world = new DocumentWorld()
            .Map("/pricing", page =>
            {
                var status = page.Status("Marker draft");
                page.Button("Upgrade", () => status.Name = status.Text = "Marker saved");
            })
            .Map("/billing", page => page.Heading("Billing"));
        Assert.Null(
            (
                await StepAsync(
                    world,
                    new FileStepCache(directory),
                    "/pricing",
                    Saved,
                    Script(ModelResponses.Tap("button", "Upgrade"), PassedWith("Done.", SavedCheckSpec))
                )
            ).Error
        );

        var elsewhere = await StepAsync(world, new FileStepCache(directory), "/billing", null, Script(), strict: true);
        var error = Assert.IsType<AgentException>(elsewhere.Error);
        Assert.Equal("REPLAY_STALE", error.Code);
        Assert.Contains("(wrong-context)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Keeps_the_stale_entry_it_failed_on_so_the_next_strict_run_fails_on_it_too_through_the_pipeline()
    {
        var directory = CoreTests.TempCache();
        await RecordCustomersAsync(directory);
        var file = Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern));
        var written = await File.ReadAllTextAsync(file);
        var cache = new CountingCache(directory);

        var first = await StepAsync(CustomersWorld(saved: false), cache, "/pricing", null, Script(), strict: true);
        Assert.Equal("REPLAY_STALE", Assert.IsType<AgentException>(first.Error).Code);
        var second = await StepAsync(CustomersWorld(saved: false), cache, "/pricing", null, Script(), strict: true);
        Assert.Equal("REPLAY_STALE", Assert.IsType<AgentException>(second.Error).Code);

        Assert.Equal((0, 0), (cache.Writes, cache.Deletes));
        Assert.Equal(written, await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task Names_the_store_not_the_recording_when_the_store_read_rejects_through_the_pipeline()
    {
        var step = await StepAsync(
            StorageWorld(),
            new ThrowingCache(),
            "/storage",
            null,
            Script(ModelResponses.Tap("button", "Save marker")),
            strict: true
        );

        var error = Assert.IsType<AgentException>(step.Error);
        Assert.Equal("REPLAY_MISSING", error.Code);
        Assert.Contains("the cache store could not be read", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Replays_a_recording_that_still_holds_as_it_always_does_through_the_pipeline()
    {
        var directory = CoreTests.TempCache();
        await RecordCustomersAsync(directory);

        var step = await StepAsync(
            CustomersWorld(),
            new FileStepCache(directory),
            "/pricing",
            null,
            Script(),
            strict: true
        );

        Assert.Null(step.Error);
        Assert.Equal(1, step.Replayed);
        Assert.Equal("self-finalized", step.Cache?.Mode);
    }
}
