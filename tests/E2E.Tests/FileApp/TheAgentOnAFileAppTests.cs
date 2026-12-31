// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.FileApp.FileAppSite;

namespace E2E.Tests.FileApp;

/// <summary>Upstream's <c>describe('the agent on a file app')</c> (<c>file-app.test.ts</c>).</summary>
[Collection(BrowserCollection.Name)]
public sealed class TheAgentOnAFileAppTests
{
    [Fact]
    public async Task Gets_the_screenshot_it_asks_for_and_is_refused_a_file_outside_the_directory_by_URL()
    {
        var calls = new List<(string Prompt, bool Images, string LastToolResult)>();
        var model = new ScriptedModel(request =>
        {
            var turn = calls.Count + 1;
            var prompt = string.Join('\n', request.Messages.Select(message => message.Content ?? ""));
            var last = request.Messages.LastOrDefault(message => message.Role == "tool")?.Content ?? "";
            calls.Add((prompt, request.Messages.Any(message => message.Images?.Count > 0), last));
            return turn switch
            {
                1 => ModelResponses.Call("screenshot", new { }),
                2 => ModelResponses.Call("navigate", new { url = "../secret.html" }),
                _ => ModelResponses.Done("passed", "read the notes"),
            };
        });
        var project = CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                Options(project, [new("the agent cannot be led out of the directory", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Agent.ActAsync("Read the notes");
                        })], new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } })
            );

            Assert.Equal(3, calls.Count);
            Assert.True(calls[1].Images);
            // The typed URL is the navigation rule's: the model reads the refusal and the page has not moved.
            Assert.Contains("POLICY_DENIED", calls[2].LastToolResult, StringComparison.Ordinal);
            Assert.Contains(
                "stays in the directory of the app's file",
                calls[2].LastToolResult,
                StringComparison.Ordinal
            );
            Assert.Single(RunProject.ResultByTitle(outcome, "the agent cannot be led out of the directory").Attempts);
            foreach (var call in calls)
            {
                Assert.DoesNotContain(
                    "TOP-SECRET-NOTES",
                    call.Prompt + "\n" + call.LastToolResult,
                    StringComparison.Ordinal
                );
            }
        }
        finally
        {
            project.Cleanup();
        }
    }
}
