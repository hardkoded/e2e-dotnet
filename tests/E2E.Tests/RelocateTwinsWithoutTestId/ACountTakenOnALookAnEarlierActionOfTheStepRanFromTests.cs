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

/// <summary>Ports the <c>a count taken on a look an earlier action of the step ran from</c> describe of upstream's <c>relocate-twins-without-test-id.test.ts</c>.</summary>
public sealed class ACountTakenOnALookAnEarlierActionOfTheStepRanFromTests
{
    [Fact]
    public void Does_not_stop_a_lone_match_so_the_step_replays_as_main_replays_it()
    {
        Assert.Equal(
            new RelocationResult.Found("b"),
            Relocate.RelocateDescriptor(
                new RecordedTarget
                {
                    Role = "button",
                    Name = "Set up",
                    Position = new TracePosition { Index = 1, Of = 2 },
                    CountedOnEarlierLook = true,
                },
                Screen(Button("b")),
                Redactor.None
            )
        );
        Assert.Equal(
            new RelocationResult.Found("b"),
            Relocate.RelocateDescriptor(
                new RecordedTarget
                {
                    Role = "button",
                    Name = "Set up",
                    TestId = "setup-a",
                    TwinsWithoutTestId = true,
                    CountedOnEarlierLook = true,
                },
                Screen(Button("b", "setup-b")),
                Redactor.None
            )
        );
    }

    [Fact]
    public void Still_picks_by_a_count_that_matches_as_main_does()
    {
        var result = Relocate.RelocateDescriptor(
            new RecordedTarget
            {
                Role = "button",
                Name = "Set up",
                Position = new TracePosition { Index = 1, Of = 2 },
                CountedOnEarlierLook = true,
            },
            Screen(Button("a"), Button("b")),
            Redactor.None
        );

        Assert.Equal(new RelocationResult.Found("b"), result);
    }

    [Fact]
    public async Task Survives_the_store_and_is_refused_without_a_count_to_qualify()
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
                Position = new TracePosition { Index = 1, Of = 2 },
                CountedOnEarlierLook = true,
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

        Assert.True(stored.Actions[0].CountedOnEarlierLook);
        Assert.NotEqual("invalid-entry", await HasTwinsFlagStore.ReasonAsync(stored));
        var file = Directory.GetFiles(directory).Single();
        var document = File.ReadAllText(file);

        var bare = JsonNode.Parse(document)!;
        bare["actions"]![0]!.AsObject().Remove("position");
        File.WriteAllText(file, bare.ToJsonString());
        Assert.Equal("invalid-entry", await HasTwinsFlagStore.ReasonOfAsync(store));

        var wrong = JsonNode.Parse(document)!;
        wrong["actions"]![0]!["countedOnEarlierLook"] = "yes";
        File.WriteAllText(file, wrong.ToJsonString());
        Assert.Equal("invalid-entry", await HasTwinsFlagStore.ReasonOfAsync(store));
    }
}
