// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('checkLaunchOptions')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class CheckLaunchOptionsTests : IDisposable
{
    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private TestException Refused(
        IReadOnlyList<string>? launchArguments = null,
        IReadOnlyDictionary<string, string>? env = null,
        string? cwd = null
    ) =>
        Assert.Throws<TestException>(() =>
            ElectronOptionsResolver.CheckLaunchOptions(launchArguments, env, cwd, _root.Path)
        );

    [Fact]
    public void Gives_a_tests_launch_its_arguments_variables_and_directory_with_nothing_by_default()
    {
        var none = ElectronOptionsResolver.CheckLaunchOptions(null, null, null, _root.Path);
        Assert.Empty(none.Args);
        Assert.Empty(none.Env);
        Assert.Null(none.Cwd);
        var given = ElectronOptionsResolver.CheckLaunchOptions(
            ["--flag"],
            new Dictionary<string, string> { ["A"] = "1" },
            ".",
            _root.Path
        );
        Assert.Equal(["--flag"], given.Args);
        Assert.Equal(new Dictionary<string, string> { ["A"] = "1" }, given.Env);
        Assert.Equal(".", given.Cwd);
    }

    // Partial: upstream also refuses `{ headless }` and `{ args }`, which are no key of ElectronLaunchOptions, a `launchArguments` that is
    // not a list, an `env` value that is not a string, and options that are not an object; a typed record cannot hold them.
    [Fact]
    public void Refuses_what_the_config_refuses_as_the_tests_own_mistake_that_a_typed_record_can_still_hold()
    {
        var owned = Refused(["--user-data-dir=/tmp/x"]);
        Assert.Equal("INVALID_ARGUMENT", owned.Code);
        Assert.Matches(@"electron\.launch\(\{ launchArguments \}\) must not set --user-data-dir", owned.Message);
        var inspect = Refused(["--inspect=9229"]);
        Assert.Equal("INVALID_ARGUMENT", inspect.Code);
        Assert.Matches("--inspect", inspect.Message);
        var nodeOptions = Refused(env: new Dictionary<string, string> { ["node_options"] = "--inspect" });
        Assert.Equal("INVALID_ARGUMENT", nodeOptions.Code);
        Assert.Matches(@"node_options: the engine starts the app with its own Node\.js switches", nodeOptions.Message);
        var emptyCwd = Refused(cwd: "");
        Assert.Equal("INVALID_ARGUMENT", emptyCwd.Code);
        Assert.Matches(@"cwd \}\) must be a path", emptyCwd.Message);
        var missingCwd = Refused(cwd: "no-such-directory");
        Assert.Equal("INVALID_ARGUMENT", missingCwd.Code);
        Assert.Matches("not a directory", missingCwd.Message);
    }

    [Fact]
    public void Refuses_owned_switches_with_one_dash_surrounding_whitespace_any_letter_case_or_other_inspector_flags()
    {
        var info = new EngineAppCheckInfo { TargetName = "desktop" };
        string[] flags =
        [
            "-user-data-dir=/tmp/x",
            "-user-data-dir",
            " --user-data-dir=/tmp/x ",
            "\t--user-data-dir=/tmp/x\r\n",
            "\u00a0--user-data-dir=/tmp/x",
            "--USER-DATA-DIR=/tmp/x",
            "-inspect=9229",
            "--INSPECT-BRK",
            "--inspect-brk-node",
            "--inspect-brk-node=0",
            "--inspect-port=9229",
            "--debug-port=9229",
            "--inspect-publish-uid=http",
            "-remote-debugging-port=9222",
            "--REMOTE-DEBUGGING-PIPE",
        ];
        foreach (var flag in flags)
        {
            var config = Assert.Throws<ConfigurationException>(() =>
                ((IEngine)new ElectronEngine()).ValidateApp(
                    new EngineAppDeclaration { AppPath = ".", LaunchArguments = [flag] },
                    info
                )
            );
            Assert.Equal("INVALID_CONFIG", config.Code);
            Assert.Equal(
                "INVALID_CONFIG",
                Assert.Throws<ConfigurationException>(() => ElectronOptionsResolver.CheckLaunchArguments([flag])).Code
            );
            Assert.Equal("INVALID_ARGUMENT", Refused([flag]).Code);
        }

        ElectronOptionsResolver.CheckLaunchOptions(
            ["--user-data-directory=/tmp/x", "--inspector-theme=dark"],
            null,
            null,
            _root.Path
        );
        // Chromium reads `/` as a switch prefix on Windows only; elsewhere `/...` is a path.
        foreach (var flag in new[] { "/user-data-dir=C:\\elsewhere", "/remote-debugging-port=9222", "/INSPECT" })
        {
            Assert.Matches("must not set --", ElectronOptionsResolver.OwnedArgument(flag, true));
            Assert.Null(ElectronOptionsResolver.OwnedArgument(flag, false));
        }

        // Chromium trims U+0085 (NEXT LINE) from an argument on Windows, which `Trim()` keeps; elsewhere such an argument is no switch.
        foreach (
            var flag in new[] { "\u0085--user-data-dir=C:\\elsewhere", " \u0085 /INSPECT \u0085\t", "--inspect\u0085" }
        )
        {
            Assert.Matches("must not set --", ElectronOptionsResolver.OwnedArgument(flag, true));
            Assert.Null(ElectronOptionsResolver.OwnedArgument(flag, false));
        }

        var empty = Refused(env: new Dictionary<string, string> { [""] = "1" });
        Assert.Equal("INVALID_ARGUMENT", empty.Code);
        Assert.Matches("empty variable name", empty.Message);
        var equals = Refused(env: new Dictionary<string, string> { ["NODE_OPTIONS=--inspect"] = "1" });
        Assert.Equal("INVALID_ARGUMENT", equals.Code);
        Assert.Matches("variable name containing \"=\"", equals.Message);
    }
}
