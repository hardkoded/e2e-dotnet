// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>
/// What the tests of <c>presets.test.ts</c> share: projects with the scripted agent installed under an adapter's package name, the
/// working directory they build executors from, and one passing step. The tests change the working directory, as a config loaded from a
/// project does.
/// </summary>
public abstract class PresetsTestBase : IDisposable
{
    internal static readonly object[] Pass =
    [
        new { call = "complete_step", args = new { status = "passed", summary = "added" } },
    ];

    private readonly List<string> _directories = [];
    private readonly Dictionary<string, string?> _stubbed = new(StringComparer.Ordinal);

    // No test reads the developer's own Codex login: a test that wants one names its own home.
    protected PresetsTestBase() => Stub("CODEX_HOME", Path.Combine(Path.GetTempPath(), "e2e-acp-no-codex-home"));

    public void Dispose()
    {
        foreach (var (name, value) in _stubbed)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // The scripted agent may still hold its log open.
                continue;
            }
        }
    }

    /// <summary>The scripted agent's environment: one passing turn, logged to <paramref name="log"/>.</summary>
    internal static Dictionary<string, string> Script(string log) =>
        new() { ["ACP_SCRIPT"] = JsonSerializer.Serialize(new[] { Pass }), ["ACP_LOG"] = log };

    /// <summary>A project with the scripted agent installed under an adapter's package name.</summary>
    internal string Project(params string[] adapters)
    {
        var directory = Directory.CreateTempSubdirectory("e2e-acp-preset-").FullName;
        _directories.Add(directory);
        foreach (var name in adapters)
        {
            var package = Path.Combine(directory, "node_modules", name);
            Directory.CreateDirectory(Path.Combine(package, "dist"));
            var bin = name.Split('/')[^1];
            File.WriteAllText(
                Path.Combine(package, "package.json"),
                JsonSerializer.Serialize(new { name, bin = new Dictionary<string, string> { [bin] = "dist/index.js" } })
            );
            File.WriteAllText(
                Path.Combine(package, "dist", "index.js"),
                $"const {{ spawn }} = require('node:child_process');\nspawn({JsonSerializer.Serialize(AgentExecutable)}, [], {{ stdio: 'inherit' }}).on('exit', (code) => process.exit(code ?? 1));\n"
            );
        }

        return directory;
    }

    /// <summary>Builds the executor from inside <paramref name="directory"/>, as a config loaded there does.</summary>
    internal static T InProject<T>(string directory, Func<T> build)
    {
        var previous = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(directory);
        try
        {
            return build();
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }
    }

    /// <summary>Runs one passing step and returns what the agent logged.</summary>
    internal static async Task<IReadOnlyList<JsonObject>> RunStepAsync(IStepExecutor executor, ScriptedAgent agent)
    {
        await using var session = await StartAsync(executor, new TodoPage().World());

        await session.Agent.ActAsync("add a todo");

        return agent.Log();
    }

    /// <summary>Sets a process environment variable for this test, null unsetting it. Upstream's <c>vi.stubEnv</c>.</summary>
    internal void Stub(string name, string? value)
    {
        _stubbed.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    /// <summary>A stand-in <c>codex</c> that lists no MCP servers, in <paramref name="directory"/>.</summary>
    internal static string CodexStub(string directory, string unixBody = "echo '[]'", string windowsBody = "echo []")
    {
        var path = Path.Combine(directory, OperatingSystem.IsWindows() ? "codex.cmd" : "codex");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(path, $"@echo off\r\n{windowsBody}\r\n");
        }
        else
        {
            File.WriteAllText(path, $"#!/bin/sh\n{unixBody}\n");
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }

    /// <summary>The messages of the error one step fails with, causes included, one per line. Upstream's <c>stepFailure</c>.</summary>
    internal static async Task<string> StepFailureAsync(IStepExecutor executor)
    {
        // Upstream's stepFailure runs the executor directly: through a session, StepRecorder's modelFailure rebuilds a provider failure and drops its cause.
        var captured = new CapturingExecutor();
        await using var session = await StartAsync(captured, new TodoPage().World());
        await session.Agent.ActAsync("add a todo");
        Exception? error = null;
        try
        {
            await executor.RunStepAsync(captured.Context!, CancellationToken.None);
        }
        catch (Exception thrown)
        {
            error = thrown;
        }

        var messages = new List<string>();
        for (var cause = error; cause is not null; cause = cause.InnerException)
        {
            messages.Add(cause.Message);
        }

        return string.Join("\n", messages);
    }

    private sealed class CapturingExecutor : IStepExecutor
    {
        public string Name => "capture";

        public StepExecutorContext? Context { get; private set; }

        public Task<StepVerdict> RunStepAsync(StepExecutorContext context, CancellationToken cancellationToken)
        {
            Context = context;
            return Task.FromResult(new StepVerdict(StepVerdictStatus.Passed, "added"));
        }
    }
}
