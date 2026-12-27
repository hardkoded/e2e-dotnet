// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentTraceCache;

/// <summary>
/// Partial port of upstream's <c>describe('trace cache: edited checks guard the original actions')</c> of
/// <c>agent-trace-cache.test.ts</c>: the other <c>it</c>s of the describe belong to the edited-recording issue (#4493), while this one
/// checks the built-in agent's verify-only hand-off after a full replay misses its end state.
/// </summary>
public sealed class TraceCacheEditedChecksGuardTheOriginalActionsTests
{
    [Fact]
    public async Task Lets_the_built_in_agent_only_inspect_the_screen_after_a_full_replay_misses_its_end_state()
    {
        var directory = TwoTapCounter.NewDirectory();
        var dispatched = 0;
        var world = new DocumentWorld().Map("/", page =>
        {
            var count = 0;
            var counter = page.Status("Counter");
            counter.Text = "0";
            page.Button("Increment", () =>
            {
                dispatched++;
                counter.Text = (++count).ToString(CultureInfo.InvariantCulture);
            });
        });
        await using (
            var recording = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = DocumentEngine.Create(world),
                    AgentExecutor = TwoTapCounter.Executor(new TwoTapCounter.ExecutorRecord()),
                    BaseUrl = "https://counter.test",
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    CacheMode = CacheMode.ReadWrite,
                    TestTitle = TwoTapCounter.Title,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    AssertionTimeout = TimeSpan.FromMilliseconds(300),
                    StepTimeout = TimeSpan.FromSeconds(30),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            )
        )
        {
            await recording.Screen.NavigateAsync("/");
            await recording.Agent.ActAsync(TwoTapCounter.Instruction);
            await Expect.That(recording.Screen.GetByRole("status")).ToHaveTextAsync("2");
            recording.Complete();
        }

        var cache = new FileStepCache(directory);
        var key = Path.GetFileNameWithoutExtension(Directory.GetFiles(directory).Single());
        var entry = cache.Read(key).Entry!;
        entry.Verify = [.. entry.Verify!.Select(check => check with { Expected = "3" })];
        cache.Write(key, entry);

        dispatched = 0;
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "the counter shows 2"));
        ActResult result;
        await using (
            var replay = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = DocumentEngine.Create(world),
                    Model = model,
                    BaseUrl = "https://counter.test",
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    CacheMode = CacheMode.ReadWrite,
                    TestTitle = TwoTapCounter.Title,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    AssertionTimeout = TimeSpan.FromMilliseconds(300),
                    StepTimeout = TimeSpan.FromSeconds(30),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            )
        )
        {
            await replay.Screen.NavigateAsync("/");
            result = await replay.Agent.ActAsync(TwoTapCounter.Instruction);
            replay.Complete();
        }

        Assert.Equal(2, dispatched);
        Assert.Equal(
            ("agent-concluded", "end-mismatch", 2, 2),
            (result.Cache?.Mode, result.Cache?.Reason, result.Cache?.ReplayedActions, result.Cache?.TotalActions)
        );
        var tools = model.Requests[0].Tools.Select(tool => tool.Name).ToList();
        Assert.Contains("complete_step", tools);
        Assert.DoesNotContain("tap", tools);
        var prompt = model.Requests[0].Messages[0].Content!;
        Assert.Contains("Every recorded action ran", prompt, StringComparison.Ordinal);
        Assert.Contains("without acting", prompt, StringComparison.Ordinal);
    }
}
