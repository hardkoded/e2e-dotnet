// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.FileApp.FileAppSite;

namespace E2E.Tests.FileApp;

/// <summary>Upstream's <c>describe('a judgment on a file app')</c> (<c>file-app.test.ts</c>).</summary>
[Collection(BrowserCollection.Name)]
public sealed class AJudgmentOnAFileAppTests : IAsyncLifetime
{
    private readonly List<ModelRequest> _calls = [];
    private FixtureProject _project = null!;
    private RunOutcome _outcome = null!;

    public async Task InitializeAsync()
    {
        var judge = new ScriptedModel(request =>
        {
            _calls.Add(request);
            return ModelResponses.Judgment("holds", "the heading reads Home");
        });
        _project = CreateProject();
        _outcome = await RunProject.RunExistingAsync(
            _project,
            Options(_project, [new("judges from the tree", async session =>
                    {
                        await session.App.OpenAsync();
                        await session.Agent.AssertAsync("the page shows Home");
                    }), new("judges with vision on", async session =>
                    {
                        await session.App.OpenAsync();
                        await session.Agent.AssertAsync(
                            "the page shows Home",
                            new AssertOptions { Vision = VisionMode.On }
                        );
                    }), new("judges from pixels alone", async session =>
                    {
                        await session.App.OpenAsync();
                        await session.Agent.AssertAsync(
                            "the page shows Home",
                            new AssertOptions { Vision = VisionMode.Only }
                        );
                    })], new Dictionary<string, AgentOptions> { ["default"] = new() { Model = judge } })
        );
    }

    public Task DisposeAsync()
    {
        _project.Cleanup();
        return Task.CompletedTask;
    }

    [Fact]
    public void Sends_the_judge_a_screenshot_when_vision_asks_for_one()
    {
        Assert.All(_outcome.Report.Run.Results, result =>
            Assert.Equal(E2E.Reports.AttemptStatus.Passed, result.Attempts[^1].Status)
        );
        Assert.Equal([0, 1, 1], _calls.Select(call => call.Messages.Sum(message => message.Images?.Count ?? 0)));
    }
}
