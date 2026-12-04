// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Launch;

/// <summary>Ported from <c>describe('launchEnv')</c> in upstream's <c>packages/electron/tests/unit/launch.test.ts</c>.</summary>
public sealed class LaunchEnvTests
{
    [Fact]
    public void Gives_the_app_what_a_process_needs_to_start_and_draw_never_the_rest_of_the_runs_environment()
    {
        var run = new Dictionary<string, string?>
        {
            ["PATH"] = "/bin",
            ["HOME"] = "/home/ada",
            ["DISPLAY"] = ":99",
            ["LC_ALL"] = "C",
            ["SystemRoot"] = "C:\\Windows",
            ["OPENAI_API_KEY"] = "sk-secret",
            ["AI_GATEWAY_API_KEY"] = "secret",
            ["GITHUB_TOKEN"] = "ghs",
            ["MODE"] = "run",
            ["UNSET"] = null,
        };
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["PATH"] = "/bin",
                ["HOME"] = "/home/ada",
                ["DISPLAY"] = ":99",
                ["LC_ALL"] = "C",
                ["SystemRoot"] = "C:\\Windows",
            },
            AppProcess.LaunchEnv(run, [])
        );
    }

    [Fact]
    public void Adds_the_engines_env_option_over_it_and_never_ELECTRON_RUN_AS_NODE_or_NODE_OPTIONS_in_any_case()
    {
        Assert.Equal(
            new Dictionary<string, string> { ["PATH"] = "/app/bin", ["API_URL"] = "http://localhost" },
            AppProcess.LaunchEnv(
                new Dictionary<string, string?>
                {
                    ["PATH"] = "/bin",
                    ["ELECTRON_RUN_AS_NODE"] = "1",
                    ["NODE_OPTIONS"] = "--inspect",
                },
                [
                    new Dictionary<string, string>
                    {
                        ["PATH"] = "/app/bin",
                        ["API_URL"] = "http://localhost",
                        ["electron_run_as_node"] = "1",
                        ["Node_Options"] = "--x",
                    },
                ]
            )
        );
    }

    [Fact]
    public void Lays_a_tests_variables_over_the_engines_by_name_in_any_case_on_Windows()
    {
        var layers = new[]
        {
            new Dictionary<string, string> { ["TESTBED_MODE"] = "engine", ["KEPT"] = "1" },
            new Dictionary<string, string> { ["testbed_mode"] = "test" },
        };
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["Path"] = "C:\\bin",
                ["KEPT"] = "1",
                ["testbed_mode"] = "test",
            },
            AppProcess.LaunchEnv(new Dictionary<string, string?> { ["Path"] = "C:\\bin" }, layers, "win32")
        );
        Assert.Equal(
            new Dictionary<string, string> { ["PATH"] = "C:\\app" },
            AppProcess.LaunchEnv(
                new Dictionary<string, string?> { ["Path"] = "C:\\bin" },
                [new Dictionary<string, string> { ["PATH"] = "C:\\app" }],
                "win32"
            )
        );
        // Elsewhere the two names are two variables.
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["TESTBED_MODE"] = "engine",
                ["KEPT"] = "1",
                ["testbed_mode"] = "test",
            },
            AppProcess.LaunchEnv(new Dictionary<string, string?>(), layers, "linux")
        );
        Assert.Equal(
            new Dictionary<string, string> { ["MODE"] = "test" },
            AppProcess.LaunchEnv(
                new Dictionary<string, string?>(),
                [
                    new Dictionary<string, string> { ["MODE"] = "engine" },
                    new Dictionary<string, string> { ["MODE"] = "test" },
                ],
                "linux"
            )
        );
    }

    [Fact]
    public void Leaves_out_empty_variable_names_and_variable_names_holding_equals()
    {
        Assert.Equal(
            new Dictionary<string, string> { ["PATH"] = "/bin", ["KEPT"] = "yes" },
            AppProcess.LaunchEnv(
                new Dictionary<string, string?> { ["PATH"] = "/bin", ["LC_ALL=NODE_OPTIONS"] = "1" },
                [
                    new Dictionary<string, string>
                    {
                        [""] = "1",
                        ["NODE_OPTIONS=--inspect"] = "1",
                        ["A=B"] = "2",
                        ["KEPT"] = "yes",
                    },
                ]
            )
        );
    }
}
