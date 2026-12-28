// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('checkLaunchOptions')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class CheckLaunchOptionsTests : IDisposable
{
    // Upstream's root is the test file's own directory.
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-electron-launch-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    private TestException Refused(
        IReadOnlyList<string>? launchArguments = null,
        IReadOnlyDictionary<string, string>? env = null,
        string? cwd = null
    ) =>
        Assert.Throws<TestException>(() =>
            ElectronOptionsResolver.CheckLaunchOptions(
                new ElectronAppOpenOptions
                {
                    LaunchArguments = launchArguments,
                    Env = env,
                    Cwd = cwd,
                },
                _root
            )
        );

    private static Dictionary<string, string> Env(string name) => new() { [name] = "1" };

    [Fact]
    public void Gives_a_tests_launch_its_arguments_variables_and_directory_with_nothing_by_default()
    {
        var none = ElectronOptionsResolver.CheckLaunchOptions(null, _root);
        Assert.False(none.Restart);
        Assert.Null(none.Extra);
        var given = ElectronOptionsResolver.CheckLaunchOptions(
            new ElectronAppOpenOptions
            {
                LaunchArguments = ["--flag"],
                Env = new Dictionary<string, string> { ["A"] = "1" },
                Cwd = ".",
            },
            _root
        );
        Assert.False(given.Restart);
        Assert.Equal(["--flag"], given.Extra!.Args);
        Assert.Equal(new Dictionary<string, string> { ["A"] = "1" }, given.Extra.Env);
        Assert.Equal(".", given.Extra.Cwd);
    }

    /// <summary>
    /// Leaves out the unknown keys (<c>headless</c>, <c>args</c>), a <c>launchArguments</c> that is no list, an <c>env</c> value of another type
    /// than string, and a <c>null</c> bag (no options here): the parameters of <see cref="ElectronOptionsResolver.CheckLaunchOptions(ElectronAppOpenOptions?, string)"/> are typed.
    /// </summary>
    [Fact]
    public void Partial_refuses_what_the_config_refuses_as_the_tests_own_mistake()
    {
        void RefusedWith(TestException error, string message)
        {
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }

        RefusedWith(
            Refused(launchArguments: ["--user-data-dir=/tmp/x"]),
            "app.open({ launchArguments }) must not set --user-data-dir"
        );
        RefusedWith(Refused(launchArguments: ["--inspect=9229"]), "--inspect");
        RefusedWith(Refused(launchArguments: [null!]), "launchArguments }) must be a list of strings");
        RefusedWith(Refused(env: new Dictionary<string, string> { ["A"] = null! }), "string value");
        RefusedWith(
            Refused(env: Env("node_options")),
            "node_options: the engine starts the app with its own Node.js switches"
        );
        RefusedWith(Refused(cwd: ""), "cwd }) must be a path");
        RefusedWith(Refused(cwd: "no-such-directory"), "not a directory");
    }

    [Fact]
    public void Refuses_owned_switches_with_one_dash_surrounding_whitespace_any_letter_case_or_other_inspector_flags()
    {
        var info = new EngineValidateOptions();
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
        var engine = ElectronEngine.Create();
        foreach (var flag in flags)
        {
            var declared = Assert.Throws<ConfigurationException>(() =>
                engine.Validate!(new EngineAppDeclaration { AppPath = ".", LaunchArguments = [flag] }, info)
            );
            Assert.Equal("INVALID_CONFIG", declared.Code);
            var configured = Assert.Throws<ConfigurationException>(() =>
                ElectronOptionsResolver.CheckLaunchArguments([flag])
            );
            Assert.Equal("INVALID_CONFIG", configured.Code);
            Assert.Equal("INVALID_ARGUMENT", Refused(launchArguments: [flag]).Code);
        }

        ElectronOptionsResolver.CheckLaunchOptions(
            new ElectronAppOpenOptions { LaunchArguments = ["--user-data-directory=/tmp/x", "--inspector-theme=dark"] },
            _root
        );
        // Chromium reads `/` as a switch prefix on Windows only; elsewhere `/...` is a path.
        foreach (var flag in new[] { "/user-data-dir=C:\\elsewhere", "/remote-debugging-port=9222", "/INSPECT" })
        {
            Assert.Contains(
                "must not set --",
                ElectronOptionsResolver.OwnedArgument(flag, true)!,
                StringComparison.Ordinal
            );
            Assert.Null(ElectronOptionsResolver.OwnedArgument(flag, false));
        }

        // Chromium trims U+0085 (NEXT LINE) from an argument on Windows, which `trim()` keeps; elsewhere such an argument is no switch.
        foreach (
            var flag in new[] { "\u0085--user-data-dir=C:\\elsewhere", " \u0085 /INSPECT \u0085\t", "--inspect\u0085" }
        )
        {
            Assert.Contains(
                "must not set --",
                ElectronOptionsResolver.OwnedArgument(flag, true)!,
                StringComparison.Ordinal
            );
            Assert.Null(ElectronOptionsResolver.OwnedArgument(flag, false));
        }

        var empty = Refused(env: Env(""));
        Assert.Equal("INVALID_ARGUMENT", empty.Code);
        Assert.Contains("empty variable name", empty.Message, StringComparison.Ordinal);
        var assigned = Refused(env: Env("NODE_OPTIONS=--inspect"));
        Assert.Equal("INVALID_ARGUMENT", assigned.Code);
        Assert.Contains("variable name containing \"=\"", assigned.Message, StringComparison.Ordinal);
    }
}
