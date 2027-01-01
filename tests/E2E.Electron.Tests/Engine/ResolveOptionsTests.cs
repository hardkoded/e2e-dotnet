// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('resolveOptions')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ResolveOptionsTests
{
    private static ConfigurationException Refused(Action action) => Assert.Throws<ConfigurationException>(action);

    private static void RefusedWith(Action action, string message) =>
        Assert.Contains(message, Refused(action).Message, StringComparison.Ordinal);

    [Fact]
    public void Applies_the_defaults()
    {
        var defaults = ElectronOptionsResolver.Resolve(null);
        Assert.Empty(defaults.Env);
        Assert.Equal("data-testid", defaults.TestIdAttribute);
        Assert.Equal(100, defaults.SettleMs);
        Assert.Null(defaults.ExecutablePath);
        Assert.Null(defaults.Cwd);
        Assert.False(defaults.Touchscreen);
        Assert.Equal(0, ElectronOptionsResolver.Resolve(new ElectronOptions { Settle = false }).SettleMs);
        Assert.True(ElectronOptionsResolver.Resolve(new ElectronOptions { Touchscreen = true }).Touchscreen);
    }

    /// <summary>
    /// Leaves out the unknown keys (<c>headless</c>, the removed <c>args</c>, <c>launchTimeout</c> and <c>dialogs</c>) and an <c>env</c> value
    /// of another type than string: <see cref="ElectronOptions"/> is a type, with no JSON binder in the port (a config file names no
    /// Electron options), so C# refuses them at compile time. A <c>null</c> value, which the type lets through, is checked. Also left out: upstream's assertion that a
    /// <c>null</c> option bag throws. The port takes a null <see cref="ElectronOptions"/> as no options (the parameter is nullable).
    /// </summary>
    [Fact]
    public void Partial_refuses_unknown_keys_and_values_of_the_wrong_shape_at_config_load()
    {
        RefusedWith(
            () => ElectronOptionsResolver.CheckLaunchArguments(["--user-data-dir=/tmp/x"]),
            "app.launchArguments must not set --user-data-dir"
        );
        // The engine opens the inspector and the DevTools pipe itself; a fixed port also collides between workers.
        RefusedWith(() => ElectronOptionsResolver.CheckLaunchArguments(["--inspect=9229"]), "--inspect");
        RefusedWith(
            () => ElectronOptionsResolver.CheckLaunchArguments(["--remote-debugging-port=9222"]),
            "--remote-debugging-port"
        );
        ElectronOptionsResolver.CheckLaunchArguments(["--lang=de", "--no-update-check"]);
        RefusedWith(
            () =>
                ElectronOptionsResolver.Resolve(
                    new ElectronOptions { Env = new Dictionary<string, string> { ["ELECTRON_RUN_AS_NODE"] = "1" } }
                ),
            "ELECTRON_RUN_AS_NODE"
        );
        // Windows reads a variable's name in any case.
        RefusedWith(
            () =>
                ElectronOptionsResolver.Resolve(
                    new ElectronOptions { Env = new Dictionary<string, string> { ["electron_run_as_node"] = "1" } }
                ),
            "electron_run_as_node"
        );
        RefusedWith(
            () =>
                ElectronOptionsResolver.Resolve(
                    new ElectronOptions { Env = new Dictionary<string, string> { ["Node_Options"] = "--inspect" } }
                ),
            "Node_Options"
        );
        RefusedWith(
            () =>
                ElectronOptionsResolver.Resolve(
                    new ElectronOptions { Env = new Dictionary<string, string> { ["A"] = null! } }
                ),
            "string value"
        );
        RefusedWith(
            () => ElectronOptionsResolver.Resolve(new ElectronOptions { TestIdAttribute = "data test" }),
            "testIdAttribute"
        );
        RefusedWith(
            () => ElectronOptionsResolver.Resolve(new ElectronOptions { Cwd = "" }),
            "electron({ cwd }) must be a path"
        );
        Assert.Equal("app", ElectronOptionsResolver.Resolve(new ElectronOptions { Cwd = "app" }).Cwd);
    }

    [Fact]
    public void Refuses_empty_variable_names_and_variable_names_holding_equals()
    {
        static ConfigurationException ResolveEnv(string name) =>
            Assert.Throws<ConfigurationException>(() =>
                ElectronOptionsResolver.Resolve(
                    new ElectronOptions { Env = new Dictionary<string, string> { [name] = "1" } }
                )
            );

        var empty = ResolveEnv("");
        Assert.Equal("INVALID_CONFIG", empty.Code);
        Assert.Contains("empty variable name", empty.Message, StringComparison.Ordinal);
        var assigned = ResolveEnv("NODE_OPTIONS=--inspect");
        Assert.Equal("INVALID_CONFIG", assigned.Code);
        Assert.Contains("variable name containing \"=\"", assigned.Message, StringComparison.Ordinal);
        var withSecretKey = ResolveEnv("secret-pad==").Message;
        Assert.Contains("must not have a variable name containing \"=\"", withSecretKey, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-pad", withSecretKey, StringComparison.Ordinal);
        var withValueAfterEq = ResolveEnv("A=secret-value").Message;
        Assert.Contains("must not have a variable name containing \"=\"", withValueAfterEq, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", withValueAfterEq, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_cwd_that_names_no_directory_from_the_project_root_in_doctor_as_at_launch()
    {
        // Upstream's root is the test file's own directory, which holds `engine.test.ts`.
        var root = Directory.CreateTempSubdirectory("e2e-electron-cwd-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "engine.test.ts"), "");
            Task<IReadOnlyList<EngineDoctorCheck>> Doctor(string cwd) =>
                new ElectronSurface(
                    ElectronOptionsResolver.Resolve(
                        new ElectronOptions { ExecutablePath = Environment.ProcessPath, Cwd = cwd }
                    )
                ).DoctorAsync(
                    new EngineDoctorInfo
                    {
                        ProjectRoot = root,
                        App = new EngineAppInfo(),
                        Env = new Dictionary<string, string?>(),
                        TargetName = "electron",
                        Headed = false,
                        OnEvent = _ => { },
                    }
                );
            var failed = Assert.Single(await Doctor("no-such-directory"), check => check.Id == "electron-cwd");
            Assert.Equal(EngineDoctorStatus.Fail, failed.Status);
            Assert.Matches("no-such-directory, which is not a directory", failed.Message);
            Assert.DoesNotContain(await Doctor("."), check => check.Id == "electron-cwd");
            ElectronOptionsResolver.CheckCwd("electron({ cwd })", root, ".", false);
            ElectronOptionsResolver.CheckCwd("electron({ cwd })", root, null, false);
            var missing = Refused(() =>
                ElectronOptionsResolver.CheckCwd("electron({ cwd })", root, "no-such-directory", false)
            );
            Assert.Equal("INVALID_CONFIG", missing.Code);
            Assert.Contains("no-such-directory, which is not a directory", missing.Message, StringComparison.Ordinal);
            RefusedWith(
                () => ElectronOptionsResolver.CheckCwd("electron({ cwd })", root, "engine.test.ts", false),
                "not a directory"
            );
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
