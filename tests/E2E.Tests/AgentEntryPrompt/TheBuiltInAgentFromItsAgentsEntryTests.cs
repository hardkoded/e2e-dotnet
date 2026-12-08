// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.AgentEntryPrompt;

public sealed class TheBuiltInAgentFromItsAgentsEntryTests
{
    [Fact]
    public async Task Puts_system_and_context_in_the_act_prompt()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(model, system: "Be careful.", context: "Plans are called tiers.");

        await session.Agent.ActAsync("open billing");

        var system = model.Requests[0].System;
        Assert.Contains("Be careful.", system, StringComparison.Ordinal);
        Assert.Contains("Project context:\nPlans are called tiers.", system, StringComparison.Ordinal);
        session.Complete();
    }

    [Fact]
    public async Task Tells_the_act_loop_to_check_a_commit_before_it_presses_the_control_again()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(model);

        await session.Agent.ActAsync("save the product");

        var system = model.Requests[0].System;
        Assert.Contains(
            "Never repeat a commit, by any route (the same control, Enter in a field, another submit button), before you check whether the first press committed.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Press it again only when the check shows that the first press did not commit, such as an error you corrected,",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "or when the result reports only the keyboard closing: then the tap was spent closing the keyboard, so press again without that check.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "A step that asks for several commits (add two items, send two messages) presses once for each.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "while the check still shows the commit in progress, observe again instead of pressing.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "When the check shows neither and nothing in progress, do not press it again: do any check the step itself asks for, then conclude.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Do not leave the screen (navigate, go back, open another page) to confirm a commit unless the step asks for that.",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "or to check whether a press that commits something went through (see below).",
            system,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "or when a press that commits something (a save, a submit, a delete) showed no confirmation.",
            system,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("means the decisive action did not land: act again", system, StringComparison.Ordinal);
        session.Complete();
    }

    [Fact]
    public async Task Joins_the_context_with_the_test_level_agentContext()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(
            model,
            context: "Plans are called tiers.",
            testContext: "Billing lives under Settings."
        );

        await session.Agent.ActAsync("open billing");

        Assert.Contains(
            "Project context:\nPlans are called tiers.\nBilling lives under Settings.",
            model.Requests[0].System,
            StringComparison.Ordinal
        );
        session.Complete();
    }

    [Fact]
    public async Task Opens_the_act_prompt_with_the_test_title_path_and_keeps_the_system_message_the_same_across_tests()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        // The port's test title is one string that stands for upstream's title path, so it arrives already joined. The file makes the
        // session a test, as upstream's `test` does.
        await using var first = await StartAsync(
            model,
            context: "Plans are called tiers.",
            testContext: "Billing lives under Settings.",
            file: "BillingTests",
            title: "billing > upgrades the plan"
        );
        await first.Agent.ActAsync("open billing");
        first.Complete();
        await using var second = await StartAsync(
            model,
            context: "Plans are called tiers.",
            testContext: "Billing lives under Settings.",
            file: "BillingTests",
            title: "billing > downgrades the plan"
        );
        await second.Agent.ActAsync("open billing");
        second.Complete();

        Assert.StartsWith(
            "Test: billing > upgrades the plan\n\n",
            model.Requests[0].Messages[0].Content,
            StringComparison.Ordinal
        );
        Assert.StartsWith(
            "Test: billing > downgrades the plan\n",
            model.Requests[1].Messages[0].Content,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "Project context:\nPlans are called tiers.\nBilling lives under Settings.",
            model.Requests[0].System,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("Test:", model.Requests[0].System, StringComparison.Ordinal);
        Assert.Equal(model.Requests[0].System, model.Requests[1].System);
    }

    [Fact]
    public async Task Redacts_the_title_per_step_so_a_secret_the_collection_missed_never_reaches_the_act_prompt()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(model, file: "BillingTests", title: "uses hunter2-probe-value");
        session.Remember([Secret.Create("probe", "hunter2-probe-value")]);

        await session.Agent.ActAsync("open billing");

        Assert.StartsWith(
            "Test: uses <secret:probe>\n",
            model.Requests[0].Messages[0].Content,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            "hunter2-probe-value",
            string.Join(
                '\n',
                model.Requests.SelectMany(request =>
                    request.Messages.Select(message => message.Content).Prepend(request.System)
                )
            ),
            StringComparison.Ordinal
        );
        session.Complete();
    }

    [Fact]
    public async Task Puts_the_title_in_a_judgment_prompt_after_its_fixed_request_outside_its_system_message()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "shown"));
        await using var first = await StartAsync(model, file: "BillingTests", title: "billing > upgrades the plan");
        await first.Agent.AssertAsync("the plan is upgraded");
        first.Complete();
        await using var second = await StartAsync(model, file: "BillingTests", title: "billing > downgrades the plan");
        await second.Agent.AssertAsync("the plan is downgraded");
        second.Complete();

        var (firstPrompt, secondPrompt) = (
            model.Requests[0].Messages[0].Content!,
            model.Requests[1].Messages[0].Content!
        );
        Assert.Matches(@"\n\nTest: billing > upgrades the plan\n\n<instruction>\n", firstPrompt);
        // Two tests share every line before their titles, so a provider can cache them.
        Assert.Equal(
            firstPrompt[..firstPrompt.IndexOf("Test:", StringComparison.Ordinal)],
            secondPrompt[..secondPrompt.IndexOf("Test:", StringComparison.Ordinal)]
        );
        Assert.True(firstPrompt.IndexOf("Test:", StringComparison.Ordinal) > 1000);
        Assert.DoesNotContain("Test:", model.Requests[0].System, StringComparison.Ordinal);
    }

    /// <summary>
    /// .NET-only: upstream's standalone attempt (an <c>e2e mcp</c> session) passes no <c>test</c> to its fixtures, and the port's
    /// session says the same with no <c>TestFile</c>. Upstream has no test for the absence.
    /// </summary>
    [Fact]
    public async Task Opens_no_title_line_for_a_session_with_no_test_file()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(
            model,
            context: "Plans are called tiers.",
            title: "e2e mcp session 1"
        );

        await session.Agent.ActAsync("open billing");
        await session.Agent.AssertAsync("the plan is shown");

        Assert.Equal(2, model.Requests.Count);
        Assert.All(model.Requests, request =>
            Assert.DoesNotContain("Test: ", request.System, StringComparison.Ordinal)
        );
        Assert.All(model.Requests, request =>
            Assert.DoesNotContain("Test: ", request.Messages[0].Content, StringComparison.Ordinal)
        );
        Assert.Contains(
            "Project context:\nPlans are called tiers.",
            model.Requests[0].System,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "<project-context>\nPlans are called tiers.\n</project-context>",
            model.Requests[1].System,
            StringComparison.Ordinal
        );
        session.Complete();
    }

    [Fact]
    public async Task Builds_each_agent_from_its_own_entry_another_agents_system_never_leaks_in()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "done"));
        await using var session = await StartAsync(
            model,
            system: "Be careful.",
            agents: new Dictionary<string, AgentOptions>
            {
                ["ux"] = new() { Model = model, System = "Review the layout." },
            }
        );

        await session.Agent.ActAsync("open billing", new ActOptions { Agent = "ux" });

        Assert.Contains("Review the layout.", model.Requests[0].System, StringComparison.Ordinal);
        Assert.DoesNotContain("Be careful.", model.Requests[0].System, StringComparison.Ordinal);
        session.Complete();
    }

    private static async Task<E2ESession> StartAsync(
        ScriptedModel model,
        string? system = null,
        string? context = null,
        Dictionary<string, AgentOptions>? agents = null,
        string? testContext = null,
        string? file = null,
        string title = "entry prompt"
    )
    {
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(BillingWorld.Create())),
                Model = model,
                AgentSystem = system,
                AgentContext = context,
                TestAgentContext = testContext,
                Agents = agents,
                BaseUrl = "https://billing.test",
                TestFile = file,
                TestTitle = title,
            }
        );
        await session.App.OpenAsync("/settings/billing");
        return session;
    }
}
