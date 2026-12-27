// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.StepCache;

/// <summary>
/// What became of each step's recording once the attempt settled (upstream's <c>settleStagedTraces</c> outcomes). Upstream has no
/// test of the outcomes by name, they show on the report; the port shows them on the trace page, so these tests read the step
/// records. .NET-only tests.
/// </summary>
public sealed class CacheWriteTests
{
    private static CacheWrite? WriteOf(E2ESession session) =>
        Assert.Single(session.StepRecords, step => step.Api == "agent.act").CacheWrite;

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

    private static ScriptedModel BillingModel(Action? onAct = null, bool withChecks = true)
    {
        return new ScriptedModel(request =>
        {
            var text = string.Join('\n', request.Messages.Select(message => message.Content));
            if (text.Contains("Decide whether the instruction is true", StringComparison.Ordinal))
            {
                return text.Contains("Prorated", StringComparison.Ordinal)
                    ? ModelResponses.Done("passed", "The invoice is prorated.")
                    : ModelResponses.Done("failed", "No prorated amount.", "ASSERTION_FAILED");
            }

            onAct?.Invoke();
            if (text.Contains("Tapped", StringComparison.Ordinal))
            {
                return withChecks ? UpgradedWithVerify() : ModelResponses.Done("passed", "Upgraded to Pro.");
            }

            return ModelResponses.Tap("button", "Upgrade to Pro");
        });
    }

    private static async Task RecordAsync(string directory)
    {
        await using var session = await StartAsync(new FileStepCache(directory), BillingModel(), attempt: 1);
        await BillingSession.UpgradeAsync(session);
        session.Complete();
    }

    [Fact]
    public async Task Saves_a_recording_a_later_check_confirmed_and_keeps_it_when_the_next_run_replays_it()
    {
        var directory = BillingSession.TempCache();
        await using (var recording = await StartAsync(new FileStepCache(directory), BillingModel(), attempt: 1))
        {
            await BillingSession.UpgradeAsync(recording);
            recording.Complete();
            Assert.Equal(CacheWrite.Saved, WriteOf(recording));
        }

        await using var replaying = await StartAsync(new FileStepCache(directory), BillingModel(), attempt: 1);
        await BillingSession.UpgradeAsync(replaying);
        replaying.Complete();

        Assert.Equal(CacheWrite.Kept, WriteOf(replaying));
    }

    [Fact]
    public async Task Does_not_save_a_recording_no_check_confirmed()
    {
        var directory = BillingSession.TempCache();
        await using var session = await StartAsync(
            new FileStepCache(directory),
            BillingModel(withChecks: false),
            attempt: 1
        );
        await session.Screen.NavigateAsync("/settings/billing");
        await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        session.Complete();

        Assert.Equal(CacheWrite.NoChange, WriteOf(session));
        Assert.Equal(0, BillingSession.CachedEntries(directory));
    }

    [Fact]
    public async Task Evicts_an_entry_a_failure_implicated()
    {
        var directory = BillingSession.TempCache();
        await RecordAsync(directory);

        await using var session = await StartAsync(new FileStepCache(directory), BillingModel(), attempt: 1);
        await session.Screen.NavigateAsync("/settings/billing");
        await session.Agent.ActAsync("upgrade the workspace to the Pro plan");
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Expect
                .That(session.Screen.GetByRole("status", "Enterprise"))
                .ToBeVisibleAsync(timeout: TimeSpan.FromMilliseconds(100))
        );
        session.Complete(error);

        Assert.Equal(CacheWrite.Evicted, WriteOf(session));
        Assert.Empty(BillingSession.Entries(directory));
    }

    [Fact]
    public async Task Tells_a_step_that_changed_nothing_a_replay_could_check()
    {
        var world = new DocumentWorld().Map("/", page => page.Button("Nothing", () => { }));
        var executor = new TestExecutor("taps-nothing", async (context, token) =>
        {
            var observation = await context.ObserveAsync();
            await context.Actions.TapAsync(TargetFor(observation.Text, "button \"Nothing\""), token);
            return Passed("tapped");
        }) { Version = "1" };
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(world),
                AgentExecutor = executor,
                BaseUrl = "https://nothing.test",
                Cache = new FileStepCache(BillingSession.TempCache()),
                CacheEnabled = true,
                TestTitle = "changes nothing",
            }
        );
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync("tap the button that does nothing");
        session.Complete();

        Assert.Equal(CacheWrite.NoChange, WriteOf(session));
    }

    [Fact]
    public async Task Tells_a_recording_the_store_did_not_write()
    {
        var store = new FailingWrites();
        await using var session = await StartAsync(store, BillingModel(), attempt: 1);
        await BillingSession.UpgradeAsync(session);
        session.Complete();

        Assert.Equal(CacheWrite.NotWritten, WriteOf(session));
    }

    private static Task<E2ESession> StartAsync(IStepCache cache, IAgentModel model, int attempt)
    {
        var world = new DocumentWorld()
            .Map("/", page => page.Heading("Home"))
            .Map("/home", page => page.Heading("Welcome"))
            .Map("/settings/billing", page =>
            {
                var billing = page.Heading("Billing");
                var status = page.Status("Pro", hidden: true);
                var invoice = page.Paragraph("Invoice preview");
                page.Button("Upgrade to Pro", () =>
                {
                    status.Hidden = false;
                    invoice.Text = "Prorated amount: $12";
                });
            });
        return E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(world),
                Model = model,
                BaseUrl = "https://billing.test",
                Cache = cache,
                CacheEnabled = true,
                TestTitle = "billing > upgrades",
                Attempt = attempt,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ReplayTimeout = TimeSpan.FromMilliseconds(300),
            }
        );
    }

    private sealed class FailingWrites : IStepCache
    {
        public bool Writable => true;

        public CacheLookup Read(string key) => new() { Reason = "no-entry" };

        public int? Write(string key, CacheEntry entry) => throw new IOException("the store is full");

        public void Delete(string key) { }
    }
}
