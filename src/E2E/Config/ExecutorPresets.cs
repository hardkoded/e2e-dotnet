// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;

namespace E2E;

/// <summary>
/// The coding agents <c>agents.*.executor</c> of the config file names. Upstream's config holds <c>claudeCode()</c> or <c>codex()</c>; a JSON file
/// holds no code, so it names the preset and the <c>E2E.Acp</c> package builds it (<c>AcpExecutorPresets</c>). Only these built-in presets load:
/// the name is never a type or an assembly, so the config cannot run code of its own choosing.
/// </summary>
internal static class ExecutorPresets
{
    /// <summary>The names the config accepts.</summary>
    public static readonly IReadOnlyList<string> Names = ["claude-code", "codex"];

    private const string Factory = "E2E.Acp.AcpExecutorPresets, E2E.Acp";

    public static IStepExecutor Create(string name)
    {
        if (!Names.Contains(name, StringComparer.Ordinal))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "agents executor must be one of "
                    + string.Join(", ", Names.Select(n => "\"" + n + "\""))
                    + ", not \""
                    + name
                    + "\""
            );
        }

        MethodInfo? create;
        try
        {
            create = Type.GetType(Factory, throwOnError: false)
                ?.GetMethod("Create", BindingFlags.Public | BindingFlags.Static);
        }
        catch (Exception ex) when (ex is FileLoadException or BadImageFormatException)
        {
            create = null;
        }

        if (create is null)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "executor \""
                    + name
                    + "\" runs on the E2E.Acp package, which this project does not reference: dotnet add package E2E.Acp"
            );
        }

        try
        {
            return (IStepExecutor)create.Invoke(null, [name])!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
}
