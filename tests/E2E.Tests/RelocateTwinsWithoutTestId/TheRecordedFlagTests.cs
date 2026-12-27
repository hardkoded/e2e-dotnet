// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Internal;
using E2E.Tests.StepCache;
using static E2E.Tests.RelocateTwinsWithoutTestId.HasTwinsWithoutTestIdTests;
using Recorder = E2E.Cache.TraceRecorder;

namespace E2E.Tests.RelocateTwinsWithoutTestId;

/// <summary>
/// Ports the <c>the recorded flag</c> describe of upstream's <c>relocate-twins-without-test-id.test.ts</c>. Upstream's first test calls
/// <c>describeAction</c> with the flag; the port records the action through the recorder, which describes the node the same way.
/// </summary>
public sealed class TheRecordedFlagTests
{
    [Fact]
    public void Rides_on_the_target_from_the_placement()
    {
        var a = Button("a", "setup-primary");
        var recorder = new Recorder(() => Redactor.None);

        var recorded = recorder.Record("tap", a, twinsWithoutTestId: true);

        var target = Recorder.TargetOf(recorded);
        Assert.Equal(
            ("button", "Set up", "setup-primary", true),
            (target.Role, target.Name, target.TestId, target.TwinsWithoutTestId)
        );
        Assert.Null(target.Position);
        Assert.Null(target.CountedOnEarlierLook);
    }

    [Fact]
    public async Task Survives_the_store_and_rejects_a_malformed_flag_or_one_without_a_test_id()
    {
        var directory = CoreTests.TempCache();
        var store = new FileStepCache(directory);
        var recorder = new Recorder(() => Redactor.None);
        recorder.Record(
            new RecordedAction
            {
                Kind = "tap",
                Role = "button",
                Name = "Set up",
                TestId = "setup-primary",
                TwinsWithoutTestId = true,
            }
        );
        store.Write(
            StepCacheHarness.Key,
            recorder.Finalize(
                StepCacheHarness.ExampleStep,
                "/integrations",
                "/integrations",
                verify: [new ReplayCheck { Text = "Saved", Check = "visible" }]
            )!
        );

        var stored = Assert.IsType<CacheEntry>(store.Read(StepCacheHarness.Key).Entry);

        Assert.True(stored.Actions[0].TwinsWithoutTestId);
        Assert.NotEqual("invalid-entry", await HasTwinsFlagStore.ReasonAsync(stored));
        var file = Directory.GetFiles(directory).Single();
        var document = File.ReadAllText(file);
        foreach (var flag in new[] { "false", "\"true\"", "1" })
        {
            var broken = JsonNode.Parse(document)!;
            broken["actions"]![0]!["twinsWithoutTestId"] = JsonNode.Parse(flag);
            File.WriteAllText(file, broken.ToJsonString());
            Assert.Equal("invalid-entry", await HasTwinsFlagStore.ReasonOfAsync(store));
        }

        var withoutTestId = JsonNode.Parse(document)!;
        withoutTestId["actions"]![0]!.AsObject().Remove("testId");
        File.WriteAllText(file, withoutTestId.ToJsonString());
        Assert.Equal("invalid-entry", await HasTwinsFlagStore.ReasonOfAsync(store));
    }
}

/// <summary>What a session reads of an entry a store returned: the step's cache reason. No upstream counterpart: upstream asserts on <c>readTraceEntry</c>.</summary>
internal static class HasTwinsFlagStore
{
    public static async Task<string?> ReasonAsync(CacheEntry entry)
    {
        var session = StepCacheHarness.MakeSession(
            StepCacheHarness.FakeContext(() => new CacheLookup { Entry = entry }),
            StepCacheHarness.MakeHost(["/"], [StepCacheHarness.Node("n1", "button", "Set up")])
        );
        await session.BeginAsync();
        return session.CacheInfo?.Reason;
    }

    public static async Task<string?> ReasonOfAsync(FileStepCache store)
    {
        var lookup = store.Read(StepCacheHarness.Key);
        return lookup.Entry is { } entry ? await ReasonAsync(entry) : lookup.Reason;
    }
}
