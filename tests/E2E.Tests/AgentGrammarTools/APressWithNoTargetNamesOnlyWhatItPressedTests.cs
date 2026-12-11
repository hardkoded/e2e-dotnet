// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using WebFixtureApp = E2E.Tests.WebPlatform.FixtureApp;

namespace E2E.Tests.AgentGrammarTools;

/// <summary>
/// The <c>describe('a press with no target names only what it pressed')</c> of upstream's <c>agent-grammar-tools.test.ts</c>
/// (tester-army/e2e#2871). Upstream builds the tools from a fake executor context; the port has no such context, so each test runs the step
/// in a real web session and reads the tool result the model gets. The failing press is a key the web engine cannot press, where upstream's
/// fake <c>pressKey</c> throws <c>APP_NOT_OPEN: the app shows no window</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class APressWithNoTargetNamesOnlyWhatItPressedTests
{
    private static Task<E2ESession> StartAsync(string url, IAgentModel model) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new WebEngine(headless: true)),
                Model = model,
                BaseUrl = url,
                CacheEnabled = false,
                TestTitle = "press without a target",
                AssertionTimeout = TimeSpan.FromSeconds(5),
                ActionTimeout = TimeSpan.FromSeconds(10),
                StepTimeout = TimeSpan.FromSeconds(20),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );

    private static async Task<List<string>> ResultsOfAsync(params object[] calls)
    {
        using var site = await WebFixtureApp.StartAsync();
        var results = new List<string>();
        var turn = 0;
        var model = new ScriptedModel(request =>
        {
            if (request.Messages.LastOrDefault(message => message.Role == "tool")?.Content is { } result)
            {
                results.Add(result);
            }

            return turn < calls.Length
                ? ModelResponses.Call("press", calls[turn++])
                : ModelResponses.Done("passed", "done");
        });
        await using var session = await StartAsync(site.Url, model);
        await WebSemanticsTests.RunAsync(session, async () =>
        {
            await session.Context.App.OpenAsync("/");
            try
            {
                await session.Context.Agent.ActAsync("press keys");
            }
            catch (AgentException)
            {
                // The model may end the step as failed.
            }
        });
        return results;
    }

    [Fact]
    public async Task Partial_Claims_no_focused_field_when_a_key_sent_with_no_target_goes_through()
    {
        var results = await ResultsOfAsync(new { key = "Escape" }, new { key = "Tab", times = 2 });
        Assert.Matches("^Pressed Escape\\.", results[0]);
        Assert.Matches("^Pressed Tab 2 times\\.", results[1]);
        Assert.All(results, text => Assert.DoesNotContain("focused field", text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Partial_Claims_no_focused_field_for_a_key_sent_with_no_target_since_focus_may_sit_on_no_field_or_no_window()
    {
        var results = await ResultsOfAsync(new { key = "NoSuchKeyAtAll" });
        var text = Assert.Single(results);
        Assert.Matches("^press NoSuchKeyAtAll failed: ", text);
        Assert.DoesNotContain("focused field", text, StringComparison.Ordinal);
        Assert.True(global::E2E.LoopGuards.IsFailedResult("press", text));
    }
}
