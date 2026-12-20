// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.Json.Nodes;
using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.BrowserStack.Tests.Plugin;

/// <summary>
/// Ports <c>packages/browserstack/tests/unit/plugin.test.ts</c> against the real agent-device and plugin: the plugin home a lease's daemon
/// loads <c>@agent-device/browserstack</c> from. Upstream links the installed package; this port installs the pinned release from the npm
/// registry, so the test needs Node, npx, and network access.
/// </summary>
public sealed class PluginTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("browserstack-plugin-").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public async Task Registers_the_installed_plugin_in_a_home_agent_device_lists_as_compatible_without_the_registry_PARTIAL_the_plugin_comes_from_the_npm_registry()
    {
        var home = Path.Combine(_directory, "home");

        await new AgentDevicePlugin("@agent-device/browserstack").PrepareHomeAsync(home, CancellationToken.None);

        // The resolved path the daemon is started with: a bare npx.cmd fails under dotnet test on Windows.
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
        Assert.Equal("@agent-device/browserstack", plugin["name"]!.GetValue<string>());
        Assert.Equal("browserstack", plugin["provider"]!.GetValue<string>());
        Assert.True(plugin["compatible"]!.GetValue<bool>());
    }
}
