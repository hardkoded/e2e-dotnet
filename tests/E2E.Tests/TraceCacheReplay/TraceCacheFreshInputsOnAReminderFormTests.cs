// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Tests.TraceCacheReplay.TraceCacheFlows;

namespace E2E.Tests.TraceCacheReplay;

/// <summary>Upstream's <c>describe('trace cache: fresh inputs on a reminder form')</c> of <c>trace-cache-replay.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class TraceCacheFreshInputsOnAReminderFormTests
{
    private static async Task<List<FlowOutcome>> RunAsync(
        FlowsApp app,
        string directory,
        Flow[] flows,
        bool strict = false
    ) => await TraceCacheFlows.RunAsync(app, directory, flows, Variant.Record, new Counter(), strict: strict);

    private static StepRecord OnlyActStep(List<FlowOutcome> outcomes, string title) =>
        Assert.Single(outcomes.Single(outcome => outcome.Title == title).ActSteps);

    private static void ExpectPassed(List<FlowOutcome> outcomes) =>
        Assert.Equal(
            [],
            outcomes.Where(flow => flow.Error is not null).Select(flow => flow.Title + ": " + flow.Error!.Message)
        );

    [Fact]
    public async Task Keeps_a_named_receipt_live_when_the_name_also_identifies_a_fixed_option()
    {
        using var app = await FlowsApp.StartAsync();
        var directory = CoreTests.TempCache();
        const string open = "/reminders?receipt";

        var first = await RunAsync(app, directory, [SaveReminder("Daily", open)]);
        ExpectPassed(first);
        Assert.Equal("param-collision", OnlyActStep(first, "save a reminder").Cache?.NotRecorded);

        var strict = await RunAsync(app, directory, [SaveReminder("Weekly", open)], strict: true);
        Assert.Equal("REPLAY_MISSING", Assert.IsType<AgentException>(Assert.Single(strict).Error).Code);

        var live = await RunAsync(app, directory, [SaveReminder("Weekly", open)]);
        ExpectPassed(live);
        ExpectMissed(OnlyActStep(live, "save a reminder"), "no-entry", 0);
    }

    [Fact]
    public async Task Replays_only_the_bound_field_and_rejects_an_edited_target_before_the_first_action()
    {
        using var app = await FlowsApp.StartAsync();
        var directory = CoreTests.TempCache();
        Task<List<FlowOutcome>> Run(string name, string unrelated) =>
            RunAsync(app, directory, [SaveReminder(name), DeleteReminder(unrelated)]);

        ExpectPassed(await Run("Daily", "r1"));
        var (file, entry) = Assert.Single(ReadEntries(directory));
        Assert.Equal(("Reminder", "/reminders/0/name"), (entry.Actions[0].Within, entry.Actions[0].Param));
        Assert.Equal("Daily", entry.Actions[1].Value);

        var second = await Run("Weekly", "r2");
        ExpectPassed(second);
        ExpectReplayed(OnlyActStep(second, "save a reminder"), 3);
        ExpectMissed(OnlyActStep(second, "delete a fixed row"), "no-entry", 0);

        entry.Actions[^1].TestId = "{{param:/reminders/0/name}}";
        // Written again as recorded, so the step evicts and records over it rather than keeping a hand edit.
        var key = RecordingFiles.KeyOf(file);
        File.Delete(file);
        Assert.NotNull(new FileStepCache(Path.GetDirectoryName(file)!).Write(key, entry));
        var edited = await Run("Weekly", "r2");
        ExpectPassed(edited);
        ExpectMissed(OnlyActStep(edited, "save a reminder"), "invalid-entry", 0);
    }
}
