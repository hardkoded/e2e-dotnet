// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Session;

/// <summary>What <c>session.test.ts</c> shares: one turn of structured ACP updates through the session the executor uses.</summary>
public abstract class SessionTestBase : IDisposable
{
    internal static readonly Dictionary<string, object?> Scope = new() { ["server_name"] = "{server}" };

    internal static readonly Dictionary<string, object?> Observation = new()
    {
        ["server_name"] = "{server}",
        ["tool_name"] = "observe",
        ["arguments"] = new Dictionary<string, object?>(),
    };

    private readonly List<AcpSession> _sessions = [];
    private readonly string _directory = Directory.CreateTempSubdirectory("e2e-acp-test-").FullName;

    /// <summary>The one tool the sessions serve.</summary>
    internal static IReadOnlyList<ServedTool> Tools { get; } =
    [
        new ServedTool(
            "observe",
            () => "Read the current screen.",
            () =>
                JsonSerializer.SerializeToElement(
                    new
                    {
                        type = "object",
                        properties = new { },
                        additionalProperties = false,
                    }
                ),
            ReadOnly: true,
            OpenWorld: false,
            (_, _) => Task.FromResult(new ToolResult("Current screen"))
        ),
    ];

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session.Close();
        }

        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // The scripted agent may still hold its log open.
            return;
        }
        finally
        {
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Devin's identifiers for a call and its input. Upstream's <c>meta</c>.</summary>
    internal static Dictionary<string, object?> Meta(string name, object? args = null)
    {
        var meta = new Dictionary<string, object?> { ["cognition.ai/toolName"] = name };
        if (args is not null)
        {
            meta["cognition.ai/toolArgs"] = args;
        }

        return meta;
    }

    /// <summary>A move with the fields it names. Upstream's script entries.</summary>
    internal static Dictionary<string, object?> Move(params (string Field, object? Value)[] fields) =>
        fields.ToDictionary(field => field.Field, field => field.Value);

    /// <summary>The environment and log for a scripted agent started through another entry point. Upstream's <c>scriptedAgent</c>.</summary>
    internal (Dictionary<string, string> Env, string LogFile) ScriptedAgent(IReadOnlyList<object> moves)
    {
        var logFile = Path.Combine(_directory, "agent-" + Guid.NewGuid().ToString("N") + ".jsonl");
        return (
            new Dictionary<string, string>
            {
                ["ACP_SCRIPT"] = JsonSerializer.Serialize(new[] { moves }),
                ["ACP_LOG"] = logFile,
            },
            logFile
        );
    }

    /// <summary>One turn of structured ACP updates through the same session the executor uses. Upstream's <c>turn</c>.</summary>
    internal async Task<SessionTurn> TurnAsync(
        IReadOnlyList<object> moves,
        IReadOnlyList<ServedTool>? served = null,
        AgentLaunch? launch = null
    )
    {
        var (env, logFile) = ScriptedAgent(moves);
        var ownTool = new List<string>();
        var merged = new Dictionary<string, string>(launch?.Env ?? new Dictionary<string, string>());
        foreach (var (name, value) in env)
        {
            merged[name] = value;
        }

        var session = await AcpSession.StartAsync(
            (launch ?? new AgentLaunch(AgentExecutable, [], env)) with
            {
                Command = AgentExecutable,
                Args = [],
                Env = new Dictionary<string, string>((launch?.Env ?? new Dictionary<string, string>()).Concat(env)),
            },
            served ?? Tools,
            CancellationToken.None,
            title =>
            {
                lock (ownTool)
                {
                    ownTool.Add(title);
                }
            }
        );
        _sessions.Add(session);
        var report = await session.PromptAsync("Read the screen.");
        return new SessionTurn(report, Read(logFile), ownTool, session.ServerName);
    }

    /// <summary>Every line the agent logged.</summary>
    internal static IReadOnlyList<JsonObject> Read(string logFile)
    {
        try
        {
            return
            [
                .. File.ReadAllText(logFile)
                    .Split('\n')
                    .Where(line => line.Length > 0)
                    .Select(line => JsonNode.Parse(line)!.AsObject()),
            ];
        }
        catch (IOException)
        {
            return [];
        }
    }

    /// <summary>The titles a turn's permission requests carry, with the option the session chose for each.</summary>
    internal static IReadOnlyList<(string Title, string Option)> Permissions(SessionTurn turn) =>
        [
            .. turn
                .Log.Where(entry => entry.ContainsKey("permission"))
                .Select(entry =>
                    (entry["permission"]!.GetValue<string>(), entry["outcome"]!["optionId"]!.GetValue<string>())
                ),
        ];

    /// <summary>Starts the session an executor starts, with the scripted agent.</summary>
    internal AcpSession Track(AcpSession session)
    {
        _sessions.Add(session);
        return session;
    }
}

/// <summary>What one turn of a scripted session reported.</summary>
internal sealed record SessionTurn(
    TurnReport Report,
    IReadOnlyList<JsonObject> Log,
    IReadOnlyList<string> OwnTool,
    string Server
);
