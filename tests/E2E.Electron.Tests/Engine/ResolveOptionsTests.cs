// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Engine;

/// <summary>Ported from <c>describe('resolveOptions')</c> in upstream's <c>packages/electron/tests/unit/engine.test.ts</c>.</summary>
public sealed class ResolveOptionsTests
{
    private static ConfigurationException Refused(ElectronOptions options) =>
        Assert.Throws<ConfigurationException>(() => ElectronOptionsResolver.Resolve(options));

    [Fact]
    public void Applies_the_defaults()
    {
        var resolved = ElectronOptionsResolver.Resolve(null);
        Assert.Empty(resolved.Env);
        Assert.Equal("data-testid", resolved.TestIdAttribute);
        Assert.Equal(100, resolved.SettleMs);
        Assert.Equal(0, ElectronOptionsResolver.Resolve(new ElectronOptions { Settle = false }).SettleMs);
    }

    // Partial: upstream also refuses unknown keys (`headless`, the removed `args`, `launchTimeout`, `dialogs`), an `env` value that is not a
    // string, and options that are not an object. A typed ElectronOptions has no such key and no such value, so the compiler refuses them.
    [Fact]
    public void Refuses_values_of_the_wrong_shape_at_config_load_that_a_typed_options_record_can_still_hold()
    {
        Assert.Matches(
            @"app\.launchArguments must not set --user-data-dir",
            Assert
                .Throws<ConfigurationException>(() =>
                    ElectronOptionsResolver.CheckLaunchArguments(["--user-data-dir=/tmp/x"])
                )
                .Message
        );
        // The engine opens the inspector and the DevTools pipe itself; a fixed port also collides between workers.
        Assert.Matches(
            "--inspect",
            Assert
                .Throws<ConfigurationException>(() => ElectronOptionsResolver.CheckLaunchArguments(["--inspect=9229"]))
                .Message
        );
        Assert.Matches(
            "--remote-debugging-port",
            Assert
                .Throws<ConfigurationException>(() =>
                    ElectronOptionsResolver.CheckLaunchArguments(["--remote-debugging-port=9222"])
                )
                .Message
        );
        ElectronOptionsResolver.CheckLaunchArguments(["--lang=de", "--no-update-check"]);
        Assert.Matches(
            "ELECTRON_RUN_AS_NODE",
            Refused(
                new ElectronOptions { Env = new Dictionary<string, string> { ["ELECTRON_RUN_AS_NODE"] = "1" } }
            ).Message
        );
        // Windows reads a variable's name in any case.
        Assert.Matches(
            "electron_run_as_node",
            Refused(
                new ElectronOptions { Env = new Dictionary<string, string> { ["electron_run_as_node"] = "1" } }
            ).Message
        );
        Assert.Matches(
            "Node_Options",
            Refused(
                new ElectronOptions { Env = new Dictionary<string, string> { ["Node_Options"] = "--inspect" } }
            ).Message
        );
        Assert.Matches("testIdAttribute", Refused(new ElectronOptions { TestIdAttribute = "data test" }).Message);
        Assert.Matches(@"electron\(\{ cwd \}\) must be a path", Refused(new ElectronOptions { Cwd = "" }).Message);
        Assert.Equal("app", ElectronOptionsResolver.Resolve(new ElectronOptions { Cwd = "app" }).Cwd);
    }

    [Fact]
    public void Refuses_empty_variable_names_and_variable_names_holding_equals()
    {
        var empty = Refused(new ElectronOptions { Env = new Dictionary<string, string> { [""] = "1" } });
        Assert.Equal("INVALID_CONFIG", empty.Code);
        Assert.Matches("empty variable name", empty.Message);
        var equals = Refused(
            new ElectronOptions { Env = new Dictionary<string, string> { ["NODE_OPTIONS=--inspect"] = "1" } }
        );
        Assert.Equal("INVALID_CONFIG", equals.Code);
        Assert.Matches("variable name containing \"=\"", equals.Message);
        var withSecretKey = Refused(
            new ElectronOptions { Env = new Dictionary<string, string> { ["secret-pad=="] = "1" } }
        ).Message;
        Assert.Matches("must not have a variable name containing \"=\"", withSecretKey);
        Assert.DoesNotContain("secret-pad", withSecretKey, StringComparison.Ordinal);
        var withValueAfterEq = Refused(
            new ElectronOptions { Env = new Dictionary<string, string> { ["A=secret-value"] = "1" } }
        ).Message;
        Assert.Matches("must not have a variable name containing \"=\"", withValueAfterEq);
        Assert.DoesNotContain("secret-value", withValueAfterEq, StringComparison.Ordinal);
    }

    [Fact]
    public void Refuses_a_cwd_that_names_no_directory_from_the_project_root()
    {
        using var root = new TempDirectory();
        File.WriteAllText(Path.Combine(root.Path, "engine.test.ts"), "");
        ElectronOptionsResolver.CheckCwd("electron({ cwd })", root.Path, ".", false);
        ElectronOptionsResolver.CheckCwd("electron({ cwd })", root.Path, null, false);
        var missing = Assert.Throws<ConfigurationException>(() =>
            ElectronOptionsResolver.CheckCwd("electron({ cwd })", root.Path, "no-such-directory", false)
        );
        Assert.Equal("INVALID_CONFIG", missing.Code);
        Assert.Matches("no-such-directory, which is not a directory", missing.Message);
        Assert.Matches(
            "not a directory",
            Assert
                .Throws<ConfigurationException>(() =>
                    ElectronOptionsResolver.CheckCwd("electron({ cwd })", root.Path, "engine.test.ts", false)
                )
                .Message
        );
    }
}

/// <summary>A scratch directory, removed with it. Stands for the directory of upstream's test file, <c>import.meta.dirname</c>.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory() => Path = Directory.CreateTempSubdirectory("electron-engine-test-").FullName;

    public string Path { get; }

    public void Dispose() => Directory.Delete(Path, true);
}
