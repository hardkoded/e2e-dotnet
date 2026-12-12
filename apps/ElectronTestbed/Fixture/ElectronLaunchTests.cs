// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Fixture;

/// <summary>Upstream's <c>describe('context.launch')</c> of <c>apps/electron-testbed/tests/fixture.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronLaunchTests : TestbedTest
{
    [Fact]
    public async Task Gives_the_test_its_data_directory_before_the_app_runs_and_launches_on_what_it_put_there()
    {
        Assert.True(Directory.Exists(ElectronContext.UserDataDir));
        File.WriteAllText(Path.Combine(ElectronContext.UserDataDir, "seeded"), "by the test");
        await ElectronContext.LaunchAsync();
        var read = await ElectronContext.EvaluateAsync(
            """
            ({ app }) => {
              const fs = process.getBuiltinModule('node:fs');
              const file = process.getBuiltinModule('node:path').join(app.getPath('userData'), 'seeded');
              return fs.readFileSync(file, 'utf8');
            }
            """
        );
        Assert.Equal(Json("by the test"), Json(read));
    }

    [Fact]
    public async Task Adds_arguments_and_variables_of_the_tests_own_and_keeps_them_through_a_restart()
    {
        const string Launched =
            "() => ({ args: process.argv.filter((argument) => argument.startsWith('--greeting=') || argument === '--per-test'), mode: process.env['TESTBED_MODE'] })";
        await ElectronContext.LaunchAsync(
            new ElectronLaunchOptions
            {
                LaunchArguments = ["--per-test"],
                Env = new Dictionary<string, string> { ["TESTBED_MODE"] = "per-test" },
            }
        );
        await Expect.That(Screen.GetByRole("heading", "Hello from e2e")).ToBeVisibleAsync();
        // After the target's own arguments, and over the engine's `env`, which is still there.
        const string Expected = """{"args":["--greeting=Hello from e2e","--per-test"],"mode":"per-test"}""";
        Assert.Equal(Expected, Json(await ElectronContext.EvaluateAsync(Launched)));
        Assert.NotNull(await ElectronContext.EvaluateAsync("() => process.env['E2E_ELECTRON_HIDDEN']"));
        await App.RestartAsync();
        Assert.Equal(Expected, Json(await ElectronContext.EvaluateAsync(Launched)));
    }

    [Fact]
    public async Task Starts_the_apps_process_in_the_directory_the_test_names()
    {
        await ElectronContext.LaunchAsync(new ElectronLaunchOptions { Cwd = "app" });
        var cwd = System.Text.Json.JsonSerializer.Deserialize<string>(
            Json(await ElectronContext.EvaluateAsync("() => process.cwd()"))
        );
        Assert.Matches(new Regex(@"ElectronTestbed[\\/]app\z"), cwd);
    }

    [Fact]
    public async Task Starts_the_next_test_without_them()
    {
        await App.OpenAsync();
        await Expect.That(Screen.GetByRole("heading", "Hello from e2e")).ToBeVisibleAsync();
        Assert.Equal("null", Json(await ElectronContext.EvaluateAsync("() => process.env['TESTBED_MODE'] ?? null")));
    }

    /// <summary>
    /// Leaves out what C# types refuse at compile time: a secret as an environment value (upstream's `POLICY_DENIED` for
    /// `credentials.user('ada').password as never`) and an option the bag does not know (`{ headless: true } as never`).
    /// </summary>
    [Fact]
    public async Task Partial_refuses_an_argument_the_engine_owns_a_variable_it_never_sets_and_an_option_it_does_not_know()
    {
        async Task Refused(ElectronLaunchOptions options, string code, string? message = null)
        {
            var error = await RefusedAsync(() => ElectronContext.LaunchAsync(options));
            Assert.NotNull(error);
            Assert.Equal(code, error.Code);
            if (message is not null)
            {
                Assert.Contains(message, error.Message, StringComparison.Ordinal);
            }
        }

        await Refused(
            new() { LaunchArguments = ["--user-data-dir=/tmp/elsewhere"] },
            "INVALID_ARGUMENT",
            "context.launch({ launchArguments })"
        );
        await Refused(
            new() { LaunchArguments = ["-user-data-dir=/tmp/elsewhere"] },
            "INVALID_ARGUMENT",
            "--user-data-dir"
        );
        await Refused(new() { LaunchArguments = ["--inspect-port=9229"] }, "INVALID_ARGUMENT", "--inspect-port");
        await Refused(new() { LaunchArguments = ["--inspect-brk-node"] }, "INVALID_ARGUMENT", "--inspect-brk-node");
        await Refused(
            new() { Env = new Dictionary<string, string> { ["NODE_OPTIONS"] = "--inspect" } },
            "INVALID_ARGUMENT"
        );
        await Refused(
            new() { Env = new Dictionary<string, string> { ["NODE_OPTIONS=--inspect"] = "1" } },
            "INVALID_ARGUMENT"
        );
        await Refused(new() { Env = new Dictionary<string, string> { [""] = "1" } }, "INVALID_ARGUMENT");
        await Refused(new() { Cwd = "no-such-directory" }, "INVALID_ARGUMENT", "not a directory");
    }
}
