// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>
/// Ports <c>describe('native ACP presets')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c> (3d247e8). The CLI each preset starts is
/// a shell script that records its arguments and starts the scripted agent.
/// </summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class NativeAcpPresetsTests : PresetsTestBase
{
    [Theory]
    [InlineData("devin", "--config\ndevin.json\nacp\n--model\nswe\n")]
    [InlineData("agy", "acp\n")]
    public async Task Launches_command_with_its_CLI_arguments(string command, string expected)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Project();
        var log = Path.Combine(directory, "agent.jsonl");
        var argv = Path.Combine(directory, "args.txt");
        var script = Path.Combine(directory, command);
        File.WriteAllText(script, "#!/bin/sh\nprintf \"%s\\n\" \"$@\" > \"$ACP_ARGS_LOG\"\nexec \"$ACP_FIXTURE\"\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        // .NET looks the command up on this process's PATH, where node looks it up on the PATH of the env it is given.
        Stub("PATH", directory + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
        var env = Script(log);
        env["ACP_ARGS_LOG"] = argv;
        env["ACP_FIXTURE"] = AgentExecutable;
        var options = new NativeAcpOptions
        {
            Args = command == "devin" ? ["--config", "devin.json"] : [],
            Model = command == "devin" ? "swe" : "fast",
            Env = env,
        };
        var executor = command == "devin" ? AcpExecutor.Devin(options) : AcpExecutor.Antigravity(options);
        Assert.Equal(command == "devin" ? "devin" : "antigravity", executor.Name);

        await RunStepAsync(executor, new ScriptedAgent(executor, log));

        Assert.Equal(expected, File.ReadAllText(argv));
    }
}
