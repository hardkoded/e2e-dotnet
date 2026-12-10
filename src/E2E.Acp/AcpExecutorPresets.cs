// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp;

/// <summary>
/// The executors the config file's <c>agents.*.executor</c> names (<c>claude-code</c>, <c>codex</c>). .NET-only: upstream's config calls
/// <c>claudeCode()</c> and <c>codex()</c>; a JSON file names them, and the core library finds this class by its fixed name.
/// </summary>
public static class AcpExecutorPresets
{
    /// <summary>The executor for the preset <paramref name="name"/>, with default options.</summary>
    /// <exception cref="ConfigurationException"><c>INVALID_CONFIG</c> for an unknown name or an adapter that is not installed.</exception>
    public static IStepExecutor Create(string name) =>
        name switch
        {
            "claude-code" => AcpExecutor.ClaudeCode(),
            "codex" => AcpExecutor.Codex(),
            _ => throw new ConfigurationException("INVALID_CONFIG", "unknown executor preset \"" + name + "\""),
        };
}
