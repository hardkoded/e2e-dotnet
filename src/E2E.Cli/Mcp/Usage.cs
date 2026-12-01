// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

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

/// <summary>The live counters of one session (upstream's <c>SessionUsage</c>).</summary>
internal sealed class SessionUsage(int concurrent, bool headed, bool attached)
{
    private readonly long _startedAt = Stopwatch.GetTimestamp();
    private readonly Lock _gate = new();
    private readonly Dictionary<string, int> _toolCalls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _errorCodes = new(StringComparer.Ordinal);
    private int _projectToolCalls;
    private int _failedCalls;
    private bool _headed = headed;
    private (string Platform, SessionEngine? Engine)? _target;

    /// <summary>Notes the target once the open resolved it, so a later failure still names the platform it failed on.</summary>
    public void Resolved(string platform, SessionEngine? engine, bool? headed = null)
    {
        lock (_gate)
        {
            _headed = headed ?? _headed;
            _target = (platform, engine);
        }
    }

    /// <summary>Counts one call of a catalog tool.</summary>
    public void Called(string name, bool project)
    {
        lock (_gate)
        {
            if (project)
            {
                _projectToolCalls++;
            }
            else
            {
                _toolCalls[name] = _toolCalls.GetValueOrDefault(name) + 1;
            }
        }
    }

    /// <summary>Counts one failed call, under its code when it has one.</summary>
    public void Failed(string? code)
    {
        lock (_gate)
        {
            _failedCalls++;
            if (code is not null)
            {
                _errorCodes[code] = _errorCodes.GetValueOrDefault(code) + 1;
            }
        }
    }

    /// <summary>The summary of a session that went live and has now closed.</summary>
    public McpSessionSummary Closed(SessionEndedBy endedBy)
    {
        lock (_gate)
        {
            return new McpSessionSummary
            {
                Outcome = "closed",
                EndedBy = endedBy,
                Platform = _target?.Platform,
                Engine = _target?.Engine,
                Headed = _headed,
                Attached = attached,
                DurationMs = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds,
                Concurrent = concurrent,
                ToolCalls = new Dictionary<string, int>(_toolCalls),
                ProjectToolCalls = _projectToolCalls,
                FailedCalls = _failedCalls,
                ErrorCodes = new Dictionary<string, int>(_errorCodes),
            };
        }
    }

    /// <summary>The summary of an <c>open_session</c> that failed with <paramref name="code"/>.</summary>
    public McpSessionSummary OpenFailed(string code)
    {
        lock (_gate)
        {
            return new McpSessionSummary
            {
                Outcome = "open-failed",
                OpenErrorCode = code,
                Platform = _target?.Platform,
                Engine = _target?.Engine,
                Headed = _headed,
                Attached = attached,
                DurationMs = Stopwatch.GetElapsedTime(_startedAt).TotalMilliseconds,
                Concurrent = concurrent,
            };
        }
    }
}
