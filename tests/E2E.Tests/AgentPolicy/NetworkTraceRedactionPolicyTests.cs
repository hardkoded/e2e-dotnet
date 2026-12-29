// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.AgentPolicy;

/// <summary>Upstream's <c>describe('network trace redaction policy')</c> (<c>tests/integration/agent-policy.test.ts</c>).</summary>
public sealed class NetworkTraceRedactionPolicyTests
{
    [Fact]
    public async Task Redacts_registered_secrets_in_hostnames_paths_path_into_query_URLs_statusText_and_clipped_5xx_bodies_strips_queries_and_drops_2xx_bodies_at_the_core_seam()
    {
        const string tenant = "tenantSecretXyZ9876";
        const string apiKey = "netKeyQpZmWxNvLkJhGfDsAyTrEwUiOpMnBvCx";
        const string webhookUrl = "https://hooks.shop.test/T0/B1?token=x9secretWebhook";
        var cutBody = new string('x', 980) + apiKey;
        var engine = NetworkEmittingEngine.Create(emit =>
        {
            emit(
                new EngineEvent.Network(
                    "GET",
                    $"https://{tenant}.example.test/api/session?token=unregistered-query",
                    200
                )
                {
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    DurationMs = 12,
                    ResponseBody = "{\"accessToken\":\"unregistered-2xx-body\"}",
                }
            );
            emit(new EngineEvent.Network("POST", webhookUrl, 200) { ResourceType = "fetch", DurationMs = 8 });
            emit(
                new EngineEvent.Network(
                    "GET",
                    $"//protoUser:rawProtoPass@{tenant}.example.test/api/proto?token=unregistered-query#private-frag",
                    200
                )
                {
                    ResourceType = "fetch",
                    DurationMs = 5,
                }
            );
            emit(
                new EngineEvent.Network(
                    "GET",
                    $"//cbUser:rawCbPass@{tenant}.example.test/cb/https://other/api?token=unregistered-query#private-frag",
                    200
                )
                {
                    ResourceType = "fetch",
                    DurationMs = 6,
                }
            );
            emit(
                new EngineEvent.Network(
                    "POST",
                    $"https://{tenant}.example.test/api/orders/{apiKey}?token=unregistered-query#private-frag",
                    500,
                    $"Upstream failed for {apiKey}"
                )
                {
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    DurationMs = 30,
                    ResponseBody = $"{{\"unregistered\":\"app-note\",\"detail\":\"{cutBody}\"}}",
                }
            );
        });
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("redacts network failure secrets", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
                            await Expect
                                .That(session.Screen.GetByRole("button", new() { Name = "Submit" }))
                                .ToHaveCountAsync(2, TimeSpan.FromMilliseconds(100));
                        })],
                    EngineDefinition = engine,
                    BaseUrl = NetworkEmittingEngine.FakeAppUrl,
                    Config = $$"""
                    { "secrets": { "tenant": "{{tenant}}", "apiKey": "{{apiKey}}", "webhook": "{{webhookUrl}}" }, "actionTimeout": 300 }
                    """,
                }
            );

            ReportSchema.AssertValidReport(outcome.Document!);
            var result = RunProject.ResultByTitle(outcome, "redacts network failure secrets");
            Assert.Equal(E2E.Reports.ResultStatus.Failed, result.Status);
            var netEvents = NetworkEvents(outcome.Document!);
            Assert.Equal(
                [
                    "https://<secret:tenant>.example.test/api/session",
                    "<secret:webhook>",
                    "//<secret:tenant>.example.test/api/proto",
                    "//<secret:tenant>.example.test/cb/https://other/api",
                    "https://<secret:tenant>.example.test/api/orders/<secret:apiKey>",
                ],
                netEvents.Select(each => (string)each["network"]!["url"]!)
            );
            Assert.Null(netEvents[0]["network"]!["responseBody"]);
            var reportJson = outcome.Document!.ToJsonString(
                new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
            );
            var traceMd = TraceMd(project);
            foreach (var output in new[] { reportJson, traceMd })
            {
                Assert.Contains("<secret:tenant>", output, StringComparison.Ordinal);
                Assert.Contains("<secret:apiKey>", output, StringComparison.Ordinal);
                Assert.Contains("<secret:webhook>", output, StringComparison.Ordinal);
                Assert.Contains("app-note", output, StringComparison.Ordinal);
                foreach (
                    var hidden in new[]
                    {
                        tenant,
                        apiKey,
                        apiKey[..10],
                        "hooks.shop.test",
                        "/T0/B1",
                        "x9secretWebhook",
                        "protoUser",
                        "rawProtoPass",
                        "cbUser",
                        "rawCbPass",
                        "unregistered-query",
                        "private-frag",
                        "unregistered-2xx-body",
                    }
                )
                {
                    Assert.DoesNotContain(hidden, output, StringComparison.Ordinal);
                }
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Drops_4xx_5xx_bodies_from_a_passing_attempt_whose_trace_retain_on_failure_discards_keeping_the_request_metadata()
    {
        const string url = NetworkEmittingEngine.FakeAppUrl + "/api/signup";
        var engine = NetworkEmittingEngine.Create(emit =>
            emit(
                new EngineEvent.Network("POST", url, 422)
                {
                    ResourceType = "fetch",
                    ContentType = "application/json",
                    DurationMs = 20,
                    ResponseBody = "{\"error\":\"taken\",\"email\":\"unregistered-user@example.test\"}",
                }
            )
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("expects a taken email to be refused", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.GetByRole("button", new() { Name = "Submit" }).TapAsync();
                        })],
                    EngineDefinition = engine,
                    BaseUrl = NetworkEmittingEngine.FakeAppUrl,
                }
            );

            ReportSchema.AssertValidReport(outcome.Document!);
            var result = RunProject.ResultByTitle(outcome, "expects a taken email to be refused");
            Assert.Equal(E2E.Reports.ResultStatus.Passed, result.Status);
            var network = Assert.Single(NetworkEvents(outcome.Document!));
            Assert.True(
                JsonNode.DeepEquals(
                    new JsonObject
                    {
                        ["method"] = "POST",
                        ["url"] = url,
                        ["status"] = 422,
                        ["resourceType"] = "fetch",
                        ["contentType"] = "application/json",
                    },
                    network["network"]
                ),
                network["network"]!.ToJsonString()
            );
            Assert.DoesNotContain(
                "unregistered-user@example.test",
                outcome.Document!.ToJsonString(),
                StringComparison.Ordinal
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static List<JsonObject> NetworkEvents(JsonObject report) =>
        [
            .. report["run"]!["results"]![0]!["attempts"]![0]!["steps"]!
                .AsArray()
                .SelectMany(step => step!["events"]!.AsArray())
                .Select(each => each!.AsObject())
                .Where(each => (string?)each["kind"] == "network"),
        ];

    private static string TraceMd(FixtureProject project) =>
        File.ReadAllText(Assert.Single(Directory.GetFiles(project.Dir, "trace.md", SearchOption.AllDirectories)));
}
