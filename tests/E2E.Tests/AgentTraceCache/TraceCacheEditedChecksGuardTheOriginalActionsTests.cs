// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.AgentTraceCache;

/// <summary>
/// Upstream's <c>describe('trace cache: edited checks guard the original actions')</c> of <c>agent-trace-cache.test.ts</c>.
/// </summary>
public sealed class TraceCacheEditedChecksGuardTheOriginalActionsTests
{
    [Theory]
    [InlineData("0", 0)]
    [InlineData("3", 2)]
    public async Task Prevents_another_tap_when_a_check_for_expected_disagrees_with_the_flow(string expected, int taps)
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
        async Task<(StepRecord Step, Exception? Error)> RunAsync(IStepExecutor executor, bool strict)
        {
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = DocumentEngine.Create(world),
                    AgentExecutor = executor,
                    BaseUrl = "https://counter.test",
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    CacheMode = CacheMode.ReadWrite,
                    CacheStrict = strict,
                    TestTitle = TwoTapCounter.Title,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    AssertionTimeout = TimeSpan.FromMilliseconds(300),
                }
            );
            await session.Screen.NavigateAsync("/");
            var error = await Record.ExceptionAsync(() => session.Agent.ActAsync(TwoTapCounter.Instruction));
            if (error is null)
            {
                session.Complete();
            }
            else
            {
                session.Complete(error);
            }

            return (Assert.Single(session.StepRecords, step => step.Api == "agent.act"), error);
        }

        var original = TwoTapCounter.Executor(new TwoTapCounter.ExecutorRecord());
        Assert.Null((await RunAsync(original, strict: false)).Error);
        var file = Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern));
        var document = File.ReadAllText(file);
        Assert.Contains("prompt: increment the counter twice", document, StringComparison.Ordinal);
        var edited = Regex.Replace(
            document.Replace(
                "prompt: increment the counter twice",
                "prompt: increment the counter ten times",
                StringComparison.Ordinal
            ),
            "expected: \"2\"",
            $"expected: \"{expected}\"",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );
        Assert.Contains($"expected: \"{expected}\"", edited, StringComparison.Ordinal);
        File.WriteAllText(file, edited);

        dispatched = 0;
        var (strict, strictError) = await RunAsync(original, strict: true);
        Assert.Equal("REPLAY_STALE", Assert.IsType<AgentException>(strictError).Code);
        Assert.Equal(("end-mismatch", taps), (strict.Cache?.Reason, strict.Cache?.ReplayedActions));
        Assert.Equal(taps, dispatched);

        dispatched = 0;
        var tapsAgain = new TestExecutor("two-tap-executor", async (context, cancellationToken) =>
        {
            Assert.Equal(TwoTapCounter.Instruction, context.Step.Instruction);
            Assert.Null(context.RecordChecks);
            var screen = await context.ObserveAsync(cancellationToken: cancellationToken);
            await context.Actions.TapAsync(
                ExecutorKit.TargetFor(screen.Text, "button \"Increment\""),
                cancellationToken
            );
            return ExecutorKit.Passed("tapped again");
        }) { Version = "test" };
        var (outcome, outcomeError) = await RunAsync(tapsAgain, strict: false);
        Assert.Equal("POLICY_DENIED", Assert.IsType<AgentException>(outcomeError).Code);
        Assert.Contains("Edited recording preserved", outcome.Cache?.Detail, StringComparison.Ordinal);
        Assert.Equal(taps, dispatched);
        Assert.Equal(edited, File.ReadAllText(file));
    }

    [Fact]
    public async Task Asks_to_fix_or_delete_an_edited_recording_that_is_no_longer_valid_and_leaves_it_in_place()
    {
        var directory = TwoTapCounter.NewDirectory();
        var world = new DocumentWorld().Map("/", page =>
        {
            var count = 0;
            var counter = page.Status("Counter");
            counter.Text = "0";
            page.Button("Increment", () => counter.Text = (++count).ToString(CultureInfo.InvariantCulture));
        });
        async Task<(StepRecord Step, Exception? Error)> RunAsync(bool strict)
        {
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = DocumentEngine.Create(world),
                    AgentExecutor = TwoTapCounter.Executor(new TwoTapCounter.ExecutorRecord()),
                    BaseUrl = "https://counter.test",
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    CacheMode = CacheMode.ReadWrite,
                    CacheStrict = strict,
                    TestTitle = TwoTapCounter.Title,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    AssertionTimeout = TimeSpan.FromMilliseconds(300),
                }
            );
            await session.Screen.NavigateAsync("/");
            var error = await Record.ExceptionAsync(() => session.Agent.ActAsync(TwoTapCounter.Instruction));
            if (error is null)
            {
                await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
                session.Complete();
            }
            else
            {
                session.Complete(error);
            }

            return (Assert.Single(session.StepRecords, step => step.Api == "agent.act"), error);
        }

        Assert.Null((await RunAsync(strict: false)).Error);
        var file = Assert.Single(Directory.GetFiles(directory, RecordingFiles.Pattern));
        var edited = File.ReadAllText(file).Replace("check: exact", "check: looks-right", StringComparison.Ordinal);
        File.WriteAllText(file, edited);

        var (step, failure) = await RunAsync(strict: true);
        var stale = Assert.IsType<AgentException>(failure);
        Assert.Equal("REPLAY_STALE", stale.Code);
        Assert.Contains("fix or delete the edited recording", stale.Message, StringComparison.Ordinal);
        Assert.Equal(("missed", "invalid-entry"), (step.Cache?.Mode, step.Cache?.Reason));
        Assert.Contains("Edited recording preserved", step.Cache?.Detail, StringComparison.Ordinal);

        Assert.Null((await RunAsync(strict: false)).Error);
        Assert.Equal(edited, File.ReadAllText(file));
    }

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
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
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
