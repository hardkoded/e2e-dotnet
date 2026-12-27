// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.TraceCacheReplay;

public sealed class TraceCacheStrictCacheFailsAStepWhoseKeyChangedUnderItsRecordingTests
{
    // The agent's context is part of every key, so changing it re-keys every recorded step.
    private const string Rekeyed = "The workspace starts on the free plan.";

    [Fact]
    public async Task Fails_the_step_with_REPLAY_STALE_naming_the_old_entry_without_a_model_call()
    {
        var (directory, oldKey) = await RecordedAsync();

        var calls = 0;
        await using (
            var session = await ConfigTests.StartAsync(
                directory,
                CacheMode.ReadWrite,
                strict: true,
                "Upgrade to Pro",
                () => calls++,
                context: Rekeyed
            )
        )
        {
            await session.Screen.NavigateAsync("/settings/billing");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync("upgrade the workspace to the Pro plan")
            );
            Assert.Equal("REPLAY_STALE", error.Code);
            Assert.Contains(
                "holds it under another cache key (key " + oldKey + ")",
                error.Message,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "since the agent's context (its context, or the test's agentContext) changed after it was recorded",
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
    public async Task Runs_the_step_live_without_the_flag_and_a_strict_run_then_replays_the_new_recording()
    {
        var (directory, _) = await RecordedAsync();

        var calls = 0;
        var lenient = await UpgradeAsync(directory, strict: false, () => calls++, Rekeyed);
        Assert.True(calls > 0);
        Assert.Equal("missed", lenient.Cache?.Mode);
        Assert.Equal("no-entry", lenient.Cache?.Reason);
        Assert.Equal(2, Directory.GetFiles(directory, RecordingFiles.Pattern).Length);

        calls = 0;
        var strict = await UpgradeAsync(directory, strict: true, () => calls++, Rekeyed);
        Assert.Equal(0, calls);
        Assert.Equal("self-finalized", strict.Cache?.Mode);
        Assert.Equal(0, strict.ModelCalls);
        Assert.Equal(1, strict.Actions);
    }

    // Upstream's beforeAll: records the step, checks its provenance, lets a read-write replay
    // complete an entry from before the occurrence fields, and returns the directory and the entry's key.
    private static async Task<(string Directory, string Key)> RecordedAsync()
    {
        var directory = ConfigTests.TempCache();
        var recorded = await RecordWithChecksAsync(directory);
        Assert.Matches("^[a-f0-9]{64}$", recorded.CallDigest);
        Assert.Equal(0, recorded.CallIndex);

        var cache = new FileStepCache(directory);
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        // The test's title reaches the prompt, not the context, so the key digests an empty context, as upstream's
        // keyedBy.agentContextDigest does, so the entry sits under the key of the step with no context at all.
        var expected = Identity.BuildTraceCacheKey(
            new TraceCacheKeyParts(
                Identity.ProjectIdentity(""),
                "billing > upgrades",
                new CacheTargetIdentity(
                    "document",
                    "document",
                    "document",
                    E2E.Internal.Ids.CanonicalDigest(new JsonObject { ["environment"] = "test" })
                ),
                Identity.TraceCallSignature("act", "upgrade the workspace to the Pro plan", null),
                0,
                new CacheAgentIdentity("default", null),
                CacheKeys.ReplayPolicyVersion
            )
        );
        Assert.Equal(Identity.TraceCacheKeyHash(expected), key);
        Assert.Equal(
            Identity.ContextFingerprint(Identity.KeyContext(expected)),
            cache.Read(key).Entry!.KeyedByFingerprint
        );
        var legacy = cache.Read(key).Entry!;
        legacy.Engine = null;
        legacy.ParamsDigest = null;
        legacy.CallIndex = null;
        legacy.Agent = null;
        legacy.CallDigest = null;
        cache.Write(key, legacy);
        var replayed = await UpgradeAsync(directory, strict: false, () => { });
        Assert.Equal("self-finalized", replayed.Cache?.Mode);
        Assert.Equal(0, replayed.ModelCalls);
        Assert.Equal(JsonSerializer.Serialize(recorded), JsonSerializer.Serialize(cache.Read(key).Entry));

        return (directory, key);
    }

    private static async Task<CacheEntry> RecordWithChecksAsync(string directory)
    {
        var model = new ScriptedModel(request =>
        {
            var text = string.Join('\n', request.Messages.Select(message => message.Content));
            if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
            {
                return text.Contains("Prorated", StringComparison.Ordinal)
                    ? ModelResponses.Done("passed", "The invoice is prorated.")
                    : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
            }

            return text.Contains("Tapped", StringComparison.Ordinal)
                ? ModelResponses.Call(
                    E2E.VerdictTool.Name,
                    new
                    {
                        status = "passed",
                        summary = "Upgraded to Pro.",
                        verify = new object[]
                        {
                            new
                            {
                                role = "status",
                                name = "Pro",
                                check = "visible",
                            },
                        },
                    }
                )
                : ModelResponses.Tap("button", "Upgrade to Pro");
        });
        await using (
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = DocumentEngine.Create(BillingWorld.Create("Upgrade to Pro")),
                    Model = model,
                    BaseUrl = "https://billing.test",
                    Cache = new FileStepCache(directory),
                    CacheMode = CacheMode.ReadWrite,
                    Attempt = 1,
                    ActionTimeout = TimeSpan.FromMilliseconds(300),
                    TestTitle = "billing > upgrades",
                }
            )
        )
        {
            await ConfigTests.UpgradeAsync(session);
            session.Complete();
        }

        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        return new FileStepCache(directory).Read(key).Entry!;
    }

    // Runs the upgrade step in read-write mode until it passes and returns the act's result.
    private static async Task<ActResult> UpgradeAsync(
        string directory,
        bool strict,
        Action onAct,
        string? context = null
    )
    {
        await using var session = await ConfigTests.StartAsync(
            directory,
            CacheMode.ReadWrite,
            strict,
            "Upgrade to Pro",
            onAct,
            context: context
        );
        await session.Screen.NavigateAsync("/settings/billing");
        var result = await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        await session.Agent.AssertAsync("the invoice preview shows a prorated amount");
        session.Complete();
        return result;
    }
}
