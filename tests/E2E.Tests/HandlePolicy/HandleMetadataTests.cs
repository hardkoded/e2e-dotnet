// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.HandlePolicy;

/// <summary>
/// Upstream's <c>describe('handle metadata')</c> (<c>handle-policy.test.ts</c>). The web engine on a real file stands in for upstream's
/// handle with a file <c>baseUrl</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class HandleMetadataTests
{
    [Fact]
    public async Task Gives_an_agent_the_screen_and_pixels_of_a_file_app()
    {
        var root = Directory.CreateTempSubdirectory("e2e-handle-").FullName;
        try
        {
            var index = Path.Combine(root, "index.html");
            await File.WriteAllTextAsync(index, "<h1>Account</h1>");
            var seen = "";
            var pixels = false;
            var reader = new AgentAct.TestExecutor("reader", async (step, token) =>
            {
                var observation = await step.ObserveAsync(new ExecutorObserveOptions { Pixels = true }, token);
                seen = observation.Text;
                pixels = observation.Pixels is not null;
                return AgentAct.ExecutorKit.Passed("read");
            });
            await using var context = (WebContext)
                await Launch.LaunchAsync(
                    new WebEngineAdapter(new WebEngineOptions { Headless = true }),
                    new LaunchOptions
                    {
                        App = new LaunchApp { Url = new Uri(index).AbsoluteUri },
                        Cwd = root,
                        Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Executor = reader } },
                    }
                );

            await context.App.OpenAsync();
            await context.Agent.ActAsync("Read this screen");
            Assert.Contains("Account", seen, StringComparison.Ordinal);
            Assert.True(pixels);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
