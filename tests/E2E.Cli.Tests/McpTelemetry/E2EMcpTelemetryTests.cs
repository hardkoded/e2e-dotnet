// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Pipes;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Cli.Mcp;
using E2E.Cli.Tests.Helpers;
using TelemetryClient = global::E2E.Cli.Telemetry;

namespace E2E.Cli.Tests.McpTelemetry;

/// <summary>
/// <c>describe('e2e mcp telemetry')</c> of upstream <c>tests/unit/mcp-telemetry.test.ts</c>: the telemetry wiring against a real server over
/// in-memory streams. A session's event names the client from <c>initialize</c> and leaves as soon as the session ends, before the flush at
/// exit, and the protocol stream carries nothing but protocol.
/// </summary>
public sealed class E2EMcpTelemetryTests
{
    [Fact]
    public async Task Partial_Reports_standalone_open_failures_for_the_client_that_requested_them()
    {
        // Partial: upstream also opens `attach: 'missing'` and expects NO_SESSION with attached: true; the port has no attach.
        using var harness = new TelemetryHarness();
        var cwd = harness.TempDir();
        var debug = new List<string>();
        var telemetry = new TelemetryClient(
            new TelemetryOptions
            {
                Version = "1.2.3",
                Env = TelemetryHarness.EnvOf(("E2E_TELEMETRY_DEBUG", "1")),
                Cwd = cwd,
                ConfigDir = harness.TempDir(),
                Write = text =>
                {
                    lock (debug)
                    {
                        debug.Add(text);
                    }
                },
                ProjectId = _ => Task.FromResult<string?>(null),
            }
        );
        telemetry.Session("mcp", []);
        using var stdin = new AnonymousPipeServerStream(PipeDirection.Out);
        using var stdinReader = new AnonymousPipeClientStream(PipeDirection.In, stdin.ClientSafePipeHandle);
        using var stdout = new AnonymousPipeServerStream(PipeDirection.In);
        using var stdoutWriter = new AnonymousPipeClientStream(PipeDirection.Out, stdout.ClientSafePipeHandle);
        var frames = new List<string>();
        var reading = Task.Run(async () =>
        {
            using var reader = new StreamReader(stdout, Encoding.UTF8);
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.Length > 0)
                {
                    lock (frames)
                    {
                        frames.Add(line);
                    }
                }
            }
        });
        var served = Server.ServeAsync(
            new ServeOptions
            {
                Cwd = cwd,
                Headed = false,
                Version = "1.2.3",
                Stdin = stdinReader,
                Stdout = stdoutWriter,
                Log = _ => { },
                OnSessionEnd = McpCommand.SessionTelemetry(telemetry),
            },
            CancellationToken.None
        );

        async Task SendAsync(object message)
        {
            var json = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(message))!.AsObject();
            json["jsonrpc"] = "2.0";
            await stdin.WriteAsync(Encoding.UTF8.GetBytes(json.ToJsonString() + "\n"));
            await stdin.FlushAsync();
        }

        List<JsonObject> Sent()
        {
            lock (debug)
            {
                return
                [
                    .. debug
                        .SelectMany(text => text.Split('\n'))
                        .Where(line => line.StartsWith("[telemetry] ", StringComparison.Ordinal))
                        .Select(line => JsonNode.Parse(line["[telemetry] ".Length..])!.AsObject()),
                ];
            }
        }

        async Task UntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!condition())
            {
                Assert.True(DateTime.UtcNow < deadline, "timed out waiting");
                await Task.Delay(20);
            }
        }

        await SendAsync(
            new
            {
                id = 1,
                method = "initialize",
                @params = new
                {
                    protocolVersion = "2025-06-18",
                    capabilities = new { },
                    clientInfo = new { name = "claude-code", version = "2.1.0" },
                },
            }
        );
        await UntilAsync(() =>
        {
            lock (frames)
            {
                return frames.Any(frame => JsonNode.Parse(frame)?["id"]?.GetValue<int>() == 1);
            }
        });
        await SendAsync(new { method = "notifications/initialized" });
        await SendAsync(
            new
            {
                id = 2,
                method = "tools/call",
                @params = new { name = "open_session", arguments = new { config = "acme/missing.config.json" } },
            }
        );

        await UntilAsync(() => Sent().Count == 1);
        var created = Sent()[0];
        Assert.Equal(Events.EventMcpSession, (string)created["event"]!);
        var properties = created["properties"]!.AsObject();
        Assert.Equal("claude-code", (string)properties["client"]!);
        Assert.Equal("2.1.0", (string)properties["client_version"]!);
        Assert.Equal("open-failed", (string)properties["outcome"]!);
        Assert.Equal("CONFIG_NOT_FOUND", (string)properties["error_code"]!);
        Assert.False((bool)properties["attached"]!);
        Assert.DoesNotContain("acme", created.ToJsonString(), StringComparison.Ordinal);

        stdin.Dispose();
        Assert.Equal(0, await served);
        await telemetry.FlushAsync();
        stdoutWriter.Dispose();
        await reading;
        Assert.Equal([Events.EventMcpSession, Events.EventCliSession], Sent().Select(item => (string)item["event"]!));
        lock (frames)
        {
            foreach (var frame in frames)
            {
                Assert.Equal("2.0", (string)JsonNode.Parse(frame)!["jsonrpc"]!);
            }
        }
    }
}
