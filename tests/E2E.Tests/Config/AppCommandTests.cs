// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Config;

/// <summary><c>describe('app.command')</c> of <c>config.test.ts</c>.</summary>
public sealed class AppCommandTests
{
    private const string AppUrl = "http://localhost:3000";

    [Fact]
    public void Accepts_reuseExisting_on_a_fixed_port_and_checks_its_shape()
    {
        Assert.True(
            ResolveConfigTests
                .Resolved(
                    $$"""{ "url": "{{AppUrl}}", "command": { "executable": "pnpm", "args": ["dev"], "reuseExisting": true } }"""
                )
                .Command!.ReuseExisting
        );
        var error = Assert.Throws<ConfigurationException>(() =>
            ResolveConfigTests.App(
                $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "reuseExisting": "yes" } }"""
            )
        );
        Assert.Contains(
            "target \"web\" app.command.reuseExisting must be a boolean",
            error.Message,
            StringComparison.Ordinal
        );
    }

    /// <summary>Partial: JSON has no NaN or infinity, and a number over what a .NET timer waits is refused with a message of its own.</summary>
    [Fact]
    public void Partial_Rejects_non_positive_integer_timeouts()
    {
        foreach (var value in new[] { "0", "-1", "1.5", "\"1000\"", "true" })
        {
            var startup = Assert.Throws<ConfigurationException>(() =>
                ResolveConfigTests.App(
                    $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "startupTimeout": {{value}} } }"""
                )
            );
            Assert.Contains(
                "app.command.startupTimeout must be a positive safe integer",
                startup.Message,
                StringComparison.Ordinal
            );
            var shutdown = Assert.Throws<ConfigurationException>(() =>
                ResolveConfigTests.App(
                    $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "shutdownTimeout": {{value}} } }"""
                )
            );
            Assert.Contains(
                "app.command.shutdownTimeout must be a positive safe integer",
                shutdown.Message,
                StringComparison.Ordinal
            );
        }

        var command = ResolveConfigTests
            .Resolved(
                $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "startupTimeout": 5000, "shutdownTimeout": 500 } }"""
            )
            .Command!;
        Assert.Equal(TimeSpan.FromMilliseconds(5000), command.StartupTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(500), command.ShutdownTimeout);
    }

    [Fact]
    public void Rejects_timeouts_a_timer_cannot_wait_for()
    {
        foreach (var key in new[] { "startupTimeout", "shutdownTimeout" })
        {
            var command = ResolveConfigTests
                .Resolved($$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "{{key}}": 2147483647 } }""")
                .Command!;
            Assert.Equal(
                TimeSpan.FromMilliseconds(int.MaxValue),
                key == "startupTimeout" ? command.StartupTimeout : command.ShutdownTimeout
            );
            var error = Assert.Throws<ConfigurationException>(() =>
                ResolveConfigTests.App(
                    $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "{{key}}": 2147483648 } }"""
                )
            );
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Contains(
                "app.command." + key + " must be at most 2147483647 milliseconds, got 2147483648",
                error.Message,
                StringComparison.Ordinal
            );
        }
    }

    /// <summary>.NET-only (no upstream <c>it</c>): the port's config-level check of the target's unreachable hint, from <c>app.command</c> (<c>reuseExisting</c> or not) and the no-command fallback.</summary>
    [Fact]
    public void Unreachable_hint_follows_the_target_command()
    {
        // A target with a base but no command gets the no-command hint.
        var none = ResolveConfigTests.Resolved($$"""{ "url": "{{AppUrl}}" }""");
        Assert.Equal(
            "start the app there, point the target's app.url at where it runs, or give the target an app.command so the runner starts it",
            none.UnreachableHint
        );
        // A target with a command but no reuseExisting gets the command hint.
        var command = ResolveConfigTests.Resolved($$"""{ "url": "{{AppUrl}}", "command": { "executable": "x" } }""");
        Assert.Equal(
            "check the target's app.command output and app.url. Set app.command.log if output is not captured",
            command.UnreachableHint
        );
        // A target with a command and reuseExisting gets the reuseExisting hint.
        var reuse = ResolveConfigTests.Resolved(
            $$"""{ "url": "{{AppUrl}}", "command": { "executable": "x", "reuseExisting": true } }"""
        );
        Assert.Equal(
            "check that the process serving the target's app.url still runs. With reuseExisting the runner may use a process it did not start, and app.command.log captures only a command the runner started",
            reuse.UnreachableHint
        );
    }
}
