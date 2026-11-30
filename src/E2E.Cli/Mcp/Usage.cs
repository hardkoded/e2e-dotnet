// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Mcp;

/// <summary>How a session ended: the agent's <c>close_session</c>, idleness, its step concluding (the TTL), or the server going away (upstream's <c>SessionEndedBy</c>).</summary>
internal enum SessionEndedBy
{
    Agent,
    Idle,
    Step,
    Server,
}

/// <summary>The engine a session's target declares, by its own name and version (upstream's <c>SessionEngine</c>).</summary>
internal sealed record SessionEngine(string Name, string Version);

/// <summary>
/// What one <c>e2e mcp</c> session did, kept beside it for whoever is told when it ends (upstream's <c>McpSessionSummary</c>,
/// <c>mcp/usage.ts</c>): the CLI turns it into telemetry. The host fills it from facts it already holds; nothing here reads an argument, a
/// result, or a screen. A project tool counts under one number, never its name, and an error under its runner code alone.
/// </summary>
internal sealed record McpSessionSummary
{
    /// <summary><c>closed</c> for a session that went live, <c>open-failed</c> for an <c>open_session</c> that did not.</summary>
    public required string Outcome { get; init; }

    /// <summary>Null for a failed open.</summary>
    public SessionEndedBy? EndedBy { get; init; }

    /// <summary>The runner code an open failed with; null for a session that went live.</summary>
    public string? OpenErrorCode { get; init; }

    /// <summary>Null when the open failed before the target resolved.</summary>
    public string? Platform { get; init; }

    /// <summary>Null before the target resolved, and for a target without an engine.</summary>
    public SessionEngine? Engine { get; init; }

    public bool Headed { get; init; }

    /// <summary>True when the session attached to an attempt held by a run.</summary>
    public bool Attached { get; init; }

    public double DurationMs { get; init; }

    /// <summary>Sessions live beside this one when it opened.</summary>
    public int Concurrent { get; init; }

    /// <summary>Calls of every other name, the built-in catalog tools and names the session does not have, by name; telemetry folds the latter.</summary>
    public IReadOnlyDictionary<string, int> ToolCalls { get; init; } = new Dictionary<string, int>();

    /// <summary>Calls of the project's own tools, together.</summary>
    public int ProjectToolCalls { get; init; }

    /// <summary>Calls whose result was an error.</summary>
    public int FailedCalls { get; init; }

    /// <summary>How often each runner code failed a call.</summary>
    public IReadOnlyDictionary<string, int> ErrorCodes { get; init; } = new Dictionary<string, int>();
}
