// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.StepCache;

public sealed class CacheStrictKeyChangedPipelineTests
{
    private const string OldKey = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private static object ProCheck =>
        new
        {
            role = "status",
            name = "Pro",
            check = "exact",
            expected = "Pro",
        };

    private static ModelResponse UpgradedWithVerify() =>
        ModelResponses.Call(
            "complete_step",
            new
            {
                status = "passed",
                summary = "Upgraded to Pro.",
                verify = new[] { ProCheck },
            }
        );

    private static Task<E2ESession> StartAsync(
        string directory,
        CacheMode mode,
        bool strict,
        string button,
        Action onAct,
        string title = "billing > upgrades",
        string? context = null,
        int attempt = 1
    )
    {
        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(BillingWorld.Create(button)),
                Model = new ScriptedModel(request =>
                {
                    var text = string.Join('\n', request.Messages.Select(message => message.Content));
                    if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
                    {
                        return text.Contains("Prorated", StringComparison.Ordinal)
                            ? ModelResponses.Done("passed", "The invoice is prorated.")
                            : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
                    }

                    onAct();
                    return text.Contains("Tapped", StringComparison.Ordinal)
                        ? mode == CacheMode.ReadWrite
                            ? UpgradedWithVerify()
                            : ModelResponses.Done("passed", "Upgraded to Pro.")
                        : ModelResponses.Tap("button", button);
                }),
                BaseUrl = "https://billing.test",
                Cache = new FileStepCache(directory),
                CacheMode = mode,
                CacheStrict = strict,
                Attempt = attempt,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                TestTitle = title,
                AgentContext = context,
            }
        );
    }

    private static string TempCache() => ConfigTests.TempCache();

    private static async Task UpgradeAsync(E2ESession session)
    {
        await session.Screen.NavigateAsync("/settings/billing");
        await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
    }

    private static async Task<CacheEntry> RecordAsync(string directory)
    {
        await using (
            var session = await StartAsync(directory, CacheMode.ReadWrite, strict: false, "Upgrade to Pro", () => { })
        )
        {
            await UpgradeAsync(session);
            session.Complete();
        }

        return EntryOf(directory);
    }

    private static CacheEntry EntryOf(string directory)
    {
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        return new FileStepCache(directory).Read(key).Entry!;
    }

    private static void Rekey(string directory, Action<CacheEntry> change)
    {
        var cache = new FileStepCache(directory);
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        var entry = RecordingFiles.WithCall(cache.Read(key).Entry!);
        change(entry);
        cache.Write(OldKey, entry);
        cache.Delete(key);
    }

    private static async Task AssertReadsAsMissingAsync(string directory)
    {
        var calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadOnly, strict: true, "Upgrade to Pro", () => calls++)
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync("upgrade the workspace to the Pro plan")
            );
            Assert.Equal("REPLAY_MISSING", error.Code);
            Assert.Equal(1, session.Missed);
            session.Complete(error);
        }

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Fails_with_REPLAY_STALE_naming_the_old_entry_instead_of_running_the_step_live_through_the_pipeline()
    {
        var directory = TempCache();
        await RecordAsync(directory);
        Rekey(directory, entry => { });

        var calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadOnly, strict: true, "Upgrade to Pro", () => calls++)
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync("upgrade the workspace to the Pro plan")
            );
            Assert.Equal("REPLAY_STALE", error.Code);
            Assert.Contains(
                "holds it under another cache key (key " + OldKey + ")",
                error.Message,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "re-record it with a read-write run with cache.strict set to false",
                error.Message,
                StringComparison.Ordinal
            );
            Assert.Equal(1, session.Missed);
            session.Complete(error);
        }

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Runs_the_step_live_without_cache_strict_through_the_pipeline()
    {
        var directory = TempCache();
        await RecordAsync(directory);
        Rekey(directory, entry => { });

        var calls = 0;
        await using (
            var session = await StartAsync(directory, CacheMode.ReadOnly, strict: false, "Upgrade to Pro", () =>
                calls++
            )
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var result = await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
            Assert.Equal("missed", result.Cache?.Mode);
            Assert.Equal("no-entry", result.Cache?.Reason);
        }

        Assert.True(calls > 0);
    }

    [Fact]
    public async Task Reads_as_missing_against_an_entry_recorded_before_the_occurrence_fields_were_which_could_be_another_call_of_the_instruction_through_the_pipeline()
    {
        var directory = TempCache();
        await RecordAsync(directory);
        Rekey(directory, entry =>
        {
            entry.Engine = null;
            entry.ParamsDigest = null;
            entry.CallIndex = null;
            entry.Agent = null;
        });

        await AssertReadsAsMissingAsync(directory);
    }

    [Theory]
    [InlineData("instruction")]
    [InlineData("params")]
    [InlineData("occurrence")]
    [InlineData("agent")]
    [InlineData("test")]
    [InlineData("target")]
    public async Task Reads_as_missing_a_step_the_store_holds_no_recording_of_another_instruction_params_occurrence_agent_test_or_target_through_the_pipeline(
        string change
    )
    {
        var directory = TempCache();
        await RecordAsync(directory);
        Rekey(directory, entry =>
        {
            switch (change)
            {
                case "instruction":
                    entry.Instruction = "open the billing page";
                    break;
                case "params":
                    entry.ParamsDigest = CacheKeys.ParamsDigest(new Dictionary<string, object?> { ["plan"] = "pro" });
                    break;
                case "occurrence":
                    entry.CallIndex = 1;
                    break;
                case "agent":
                    entry.Agent = "admin";
                    break;
                case "test":
                    entry.Test = "billing > downgrades";
                    break;
                case "target":
                    entry.TargetId = "ios";
                    break;
            }
        });

        await AssertReadsAsMissingAsync(directory);
    }

    [Fact]
    public async Task Reads_as_missing_when_the_only_recording_is_truncated_or_records_no_step_through_the_pipeline()
    {
        Action<CacheEntry>[] changes =
        [
            entry => entry.Truncated = true,
            entry => entry.Actions = [],
            entry =>
            {
                entry.Test = null;
                entry.Instruction = null;
                entry.Engine = null;
                entry.ParamsDigest = null;
                entry.CallIndex = null;
                entry.Agent = null;
            },
        ];
        foreach (var change in changes)
        {
            var directory = TempCache();
            await RecordAsync(directory);
            Rekey(directory, change);
            await AssertReadsAsMissingAsync(directory);
        }
    }

    [Fact]
    public async Task Compares_the_step_as_the_entry_stores_it_a_registered_secret_in_the_title_masked_and_never_names_the_secret_through_the_pipeline()
    {
        const string title = "billing > logs in with hunter2pw";
        var parameters = new Dictionary<string, object?> { ["password"] = Secret.Create("password", "hunter2pw") };
        var directory = TempCache();
        await using (
            var session = await StartAsync(
                directory,
                CacheMode.ReadWrite,
                strict: false,
                "Upgrade to Pro",
                () => { },
                title
            )
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            await session.Agent.ActAsync(
                "upgrade the workspace to the Pro plan",
                new ActOptions { Params = parameters }
            );
            await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
            session.Complete();
        }

        // Moved as it is stored: the file names the call only by its digest, which the params of this one are part of.
        var cache = new FileStepCache(directory);
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        var stored = cache.Read(key).Entry!;
        Assert.DoesNotContain("hunter2pw", stored.Test, StringComparison.Ordinal);
        cache.Write(OldKey, stored);
        cache.Delete(key);

        await using (
            var session = await StartAsync(
                directory,
                CacheMode.ReadOnly,
                strict: true,
                "Upgrade to Pro",
                () => { },
                title
            )
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync("upgrade the workspace to the Pro plan", new ActOptions { Params = parameters })
            );
            Assert.Equal("REPLAY_STALE", error.Code);
            Assert.DoesNotContain("hunter2pw", error.Message, StringComparison.Ordinal);
        }
    }
}
