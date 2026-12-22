// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.Tests.Config;

/// <summary><c>describe('server')</c> of <c>config.test.ts</c>.</summary>
public sealed class ServerTests
{
    private static readonly ServerArgsFunction Args = (context, _) =>
        Task.FromResult<IReadOnlyList<string>>(["server.mjs", context.Port.ToString(CultureInfo.InvariantCulture)]);

    [Fact]
    public void Requires_a_valid_fixed_port_or_a_way_to_use_the_port_the_runner_picks()
    {
        Define.Server(new ServerOptions { Executable = "x", Port = 4100 });
        Define.Server(new ServerOptions { Executable = "node", ArgsFunction = Args });
        var fixedOnly = Refused(
            new ServerOptions
            {
                Executable = "node",
                Args = ["server.mjs"],
                Env = new Dictionary<string, string?> { ["PORT"] = "3000" },
            }
        );
        Assert.Contains("args or env", fixedOnly.Message, StringComparison.Ordinal);
        Assert.Equal(
            "server().port must be an integer from 1 through 65535, got 0; omit port to have each run pick a free one",
            Refused(new ServerOptions { Executable = "x", Port = 0 }).Message
        );
        Assert.StartsWith(
            "server().port must be an integer from 1 through 65535",
            Refused(new ServerOptions { Executable = "x", Port = 65_536 }).Message,
            StringComparison.Ordinal
        );
    }

    /// <summary>Partial: <c>ReuseExisting</c> is a <c>bool?</c>, so upstream's <c>'yes'</c> row does not compile.</summary>
    [Fact]
    public void Partial_Accepts_reuseExisting_only_beside_a_fixed_port_and_checks_its_shape()
    {
        Define.Server(
            new ServerOptions
            {
                Executable = "pnpm",
                Args = ["dev"],
                Port = 3000,
                ReuseExisting = true,
            }
        );
        Assert.StartsWith(
            "server().reuseExisting needs a fixed port",
            Refused(new ServerOptions { Executable = "x", ReuseExisting = true }).Message,
            StringComparison.Ordinal
        );
    }

    /// <summary>Partial: <c>ServerOptions</c> has no <c>readyUrl</c> to refuse.</summary>
    [Fact]
    public void Partial_Checks_the_host_and_readyPath_at_config_load()
    {
        foreach (var host in new[] { "::1", "[::1]", "0.0.0.0", "localhost", "app.internal", "compose_app" })
        {
            Define.Server(
                new ServerOptions
                {
                    Executable = "x",
                    Port = 3000,
                    Host = host,
                    ReadyPath = "/health",
                }
            );
        }

        foreach (
            var host in new[]
            {
                "a/b",
                "localhost:3000",
                "[::1]:3000",
                "not:a:host",
                "foo[bar]",
                "127.0.0.1\\evil",
                "app .internal",
                "999.0.0.1",
                "[127.0.0.1]",
                "",
            }
        )
        {
            var error = Refused(
                new ServerOptions
                {
                    Executable = "x",
                    Port = 3000,
                    Host = host,
                }
            );
            Assert.StartsWith(
                "server().host must be a host name or IP address",
                error.Message,
                StringComparison.Ordinal
            );
        }

        foreach (var path in new[] { "health", "//other.host/health" })
        {
            Assert.StartsWith(
                "server().readyPath must be a path starting with a single /",
                Refused(
                    new ServerOptions
                    {
                        Executable = "x",
                        Port = 3000,
                        ReadyPath = path,
                    }
                ).Message,
                StringComparison.Ordinal
            );
        }
    }

    /// <summary>Partial: a <c>TimeSpan</c> cannot be NaN or infinite.</summary>
    [Fact]
    public void Partial_Rejects_non_positive_integer_timeouts()
    {
        foreach (var value in new[] { TimeSpan.Zero, TimeSpan.FromMilliseconds(-1), TimeSpan.FromTicks(15_000) })
        {
            Assert.Contains(
                "server().startupTimeout must be a positive safe integer",
                Refused(
                    new ServerOptions
                    {
                        Executable = "x",
                        Port = 3000,
                        StartupTimeout = value,
                    }
                ).Message,
                StringComparison.Ordinal
            );
            Assert.Contains(
                "server().shutdownTimeout must be a positive safe integer",
                Refused(
                    new ServerOptions
                    {
                        Executable = "x",
                        Port = 3000,
                        ShutdownTimeout = value,
                    }
                ).Message,
                StringComparison.Ordinal
            );
        }

        var service = Define.Server(
            new ServerOptions
            {
                Executable = "x",
                Port = 3000,
                StartupTimeout = TimeSpan.FromMilliseconds(5_000),
                ShutdownTimeout = TimeSpan.FromMilliseconds(500),
            }
        );
        Assert.Equal(TimeSpan.FromMilliseconds(15_500), service.StartupTimeout);
        Assert.Equal(TimeSpan.FromMilliseconds(5_500), service.ShutdownTimeout);
    }

    [Fact]
    public void Rejects_timeouts_a_timer_cannot_wait_for()
    {
        var max = TimeSpan.FromMilliseconds(int.MaxValue);
        var over = TimeSpan.FromMilliseconds(int.MaxValue + 1d);
        Assert.Equal(
            max,
            Define
                .Server(
                    new ServerOptions
                    {
                        Executable = "x",
                        Port = 3000,
                        StartupTimeout = max,
                    }
                )
                .StartupTimeout
        );
        Assert.Equal(
            max,
            Define
                .Server(
                    new ServerOptions
                    {
                        Executable = "x",
                        Port = 3000,
                        ShutdownTimeout = max,
                    }
                )
                .ShutdownTimeout
        );
        Assert.Equal(
            "server().startupTimeout must be at most 2147483647 milliseconds, got 2147483648",
            Refused(
                new ServerOptions
                {
                    Executable = "x",
                    Port = 3000,
                    StartupTimeout = over,
                }
            ).Message
        );
        Assert.Equal(
            "server().shutdownTimeout must be at most 2147483647 milliseconds, got 2147483648",
            Refused(
                new ServerOptions
                {
                    Executable = "x",
                    Port = 3000,
                    ShutdownTimeout = over,
                }
            ).Message
        );
    }

    private static ConfigurationException Refused(ServerOptions options)
    {
        var error = Assert.Throws<ConfigurationException>(() => Define.Server(options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        return error;
    }
}
