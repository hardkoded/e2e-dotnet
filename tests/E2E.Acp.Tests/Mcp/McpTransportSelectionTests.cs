// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Acp.Tests.Mcp;

/// <summary>Upstream's <c>describe('MCP transport selection')</c> in <c>packages/acp/tests/mcp.test.ts</c>.</summary>
public sealed class McpTransportSelectionTests
{
    private const string ModernRevision = "2026-07-28";

    private static readonly JsonObject ModernMeta = new()
    {
        ["io.modelcontextprotocol/protocolVersion"] = ModernRevision,
        ["io.modelcontextprotocol/clientCapabilities"] = new JsonObject(),
        ["io.modelcontextprotocol/clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" },
    };

    [Fact]
    public async Task Serves_an_HTTP_client_that_offers_an_h2c_upgrade()
    {
        using var server = E2E.Acp.McpToolServer.Start([]);
        using var http = new HttpClient();
        // .NET-only: the port's server answers POST only, so the upgrade headers ride on a POST instead of a GET.
        using var request = new HttpRequestMessage(HttpMethod.Post, server.Url)
        {
            Content = new StringContent(
                """{"jsonrpc":"2.0","id":1,"method":"ping"}""",
                Encoding.UTF8,
                "application/json"
            ),
        };
        request.Headers.TryAddWithoutValidation("Connection", "Upgrade");
        request.Headers.TryAddWithoutValidation("Upgrade", "h2c");

        using var response = await http.SendAsync(request);

        Assert.Equal(200, (int)response.StatusCode);
    }

    [Fact]
    public async Task Answers_a_revision_probe_and_lets_the_stdio_relay_exit_on_EOF()
    {
        using var server = E2E.Acp.McpToolServer.Start([]);
        using var relay = OpenRelay(server);
        var discover = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "server/discover",
            ["params"] = new JsonObject { ["_meta"] = Meta("2099-01-01") },
        };
        var initialize = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 2,
            ["method"] = "initialize",
            ["params"] = new JsonObject
            {
                ["protocolVersion"] = "2025-11-25",
                ["capabilities"] = new JsonObject(),
                ["clientInfo"] = new JsonObject { ["name"] = "test", ["version"] = "1" },
            },
        };

        await relay.Process.StandardInput.WriteLineAsync(discover.ToJsonString());
        var probe = JsonNode.Parse(await relay.ReadAsync())!;
        Assert.Equal(1, (int)probe["id"]!);
        Assert.Equal(-32022, (int)probe["error"]!["code"]!);
        await relay.Process.StandardInput.WriteLineAsync(initialize.ToJsonString());
        var answer = JsonNode.Parse(await relay.ReadAsync())!;
        Assert.Equal(2, (int)answer["id"]!);
        Assert.Equal("2025-11-25", (string)answer["result"]!["protocolVersion"]!);
        relay.Process.StandardInput.Close();
        Assert.Equal(0, await relay.ExitAsync());
    }

    [Fact]
    public async Task Closes_the_stdio_relay_with_an_outstanding_tool_subscription()
    {
        var server = E2E.Acp.McpToolServer.Start([]);
        using var relay = OpenRelay(server);
        var listen = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = 1,
            ["method"] = "subscriptions/listen",
            ["params"] = new JsonObject
            {
                ["notifications"] = new JsonObject { ["toolsListChanged"] = true },
                ["_meta"] = ModernMeta.DeepClone(),
            },
        };

        await relay.Process.StandardInput.WriteLineAsync(listen.ToJsonString());
        var acknowledged = JsonNode.Parse(await relay.ReadAsync())!;
        Assert.Equal("notifications/subscriptions/acknowledged", (string)acknowledged["method"]!);
        server.Dispose();
        Assert.Equal(0, await relay.ExitAsync());
    }

    private static JsonObject Meta(string revision)
    {
        var meta = (JsonObject)ModernMeta.DeepClone();
        meta["io.modelcontextprotocol/protocolVersion"] = revision;
        return meta;
    }

    /// <summary>Opens the same bundled relay that an ACP agent launches.</summary>
    private static Relay OpenRelay(E2E.Acp.McpToolServer server)
    {
        var config = server.StdioConfig();
        var info = new ProcessStartInfo((string)config["command"]!)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var variable in (JsonArray)config["env"]!)
        {
            info.Environment[(string)variable!["name"]!] = (string)variable["value"]!;
        }

        return new Relay(Process.Start(info)!);
    }

    private sealed class Relay(Process process) : IDisposable
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

        public Process Process { get; } = process;

        public async Task<string> ReadAsync()
        {
            using var timeout = new CancellationTokenSource(Wait);
            return await Process.StandardOutput.ReadLineAsync(timeout.Token)
                ?? throw new InvalidOperationException("the relay closed its output");
        }

        public async Task<int> ExitAsync()
        {
            using var timeout = new CancellationTokenSource(Wait);
            await Process.WaitForExitAsync(timeout.Token);
            return Process.ExitCode;
        }

        public void Dispose()
        {
            try
            {
                if (!Process.HasExited)
                {
                    Process.Kill(true);
                }
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }

            Process.Dispose();
        }
    }
}
