// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.LeasePlugin;

/// <summary>
/// Ports <c>packages/mobile/tests/unit/lease-plugin.test.ts</c>, which has no <c>describe</c>: the version check and the private plugin
/// home a lease's daemon loads a provider plugin from. Upstream links a plugin package its integration installed, so the plugin's version
/// is the installed package's; here the plugin is installed from the npm registry at agent-device's version, so it is
/// <see cref="AgentDeviceVersion.Pinned"/>, and the second test needs Node, npx, and network access.
/// </summary>
public sealed class LeasePluginTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("lease-plugin-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void Accepts_only_the_plugin_version_of_the_engines_agent_device_naming_the_package_from_its_entry_PARTIAL_the_version_is_the_pinned_release_not_an_installed_package_and_the_message_names_E2E_Mobile()
    {
        var plugin = new AgentDevicePlugin("@agent-device/cloud");

        plugin.AssertVersion(AgentDeviceVersion.Pinned);
        var error = Assert.Throws<InvalidOperationException>(() => plugin.AssertVersion("0.0.1"));
        Assert.Equal(
            $"@agent-device/cloud {AgentDeviceVersion.Pinned} is installed, but E2E.Mobile runs agent-device 0.0.1. Install matching versions.",
            error.Message
        );
    }

    [Fact]
    public async Task Registers_the_installed_plugin_in_a_home_where_agent_device_finds_it_without_the_registry_PARTIAL_the_plugin_comes_from_the_npm_registry()
    {
        var home = Path.Combine(_directory, "home");

        // @agent-device/cloud is a stand-in of upstream's test that is not on the registry: the revyl plugin is a real one.
        await new AgentDevicePlugin("@agent-device/revyl").PrepareHomeAsync(home, CancellationToken.None);

        var (program, launcherArguments) = AgentDeviceDaemon.Launcher();
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in launcherArguments.Concat(["plugins", "list", "--json"]))
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["HOME"] = _directory;
        start.Environment["AGENT_DEVICE_HOME"] = home;
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        Assert.True(process.ExitCode == 0, await error);
        var plugin = Assert.Single(JsonNode.Parse(await output)!["data"]!["plugins"]!.AsArray())!;
        Assert.Equal("@agent-device/revyl", plugin["name"]!.GetValue<string>());
        Assert.Equal(AgentDeviceVersion.Pinned, plugin["version"]!.GetValue<string>());
    }
}
