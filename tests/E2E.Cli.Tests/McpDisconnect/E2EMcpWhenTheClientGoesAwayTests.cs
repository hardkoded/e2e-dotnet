// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Sockets;
using E2E.Cli.Tests.Helpers;

namespace E2E.Cli.Tests.McpDisconnect;

/// <summary>
/// <c>e2e mcp</c> when its client goes away: the built CLI over raw stdio pipes. A client that closes stdin, or
/// dies and takes both pipes with it, must leave nothing behind: the server closes its sessions and exits 0. A second
/// signal while the sessions close kills the app and exits at once.
/// </summary>
public sealed class E2EMcpWhenTheClientGoesAwayTests : IAsyncLifetime
{
    private FixtureApp _app = null!;
    private FixtureProject _project = null!;
    private RawServer _server = null!;

    public async Task InitializeAsync()
    {
        _app = FixtureApp.Start();
        _project = new FixtureProject(
            new Dictionary<string, string> { ["e2e.config.json"] = FixtureProject.Config(_app.Url) }
        );
        _server = RawServer.Start(_project.Directory);
        await _server.InitializeAsync();
    }

    public Task DisposeAsync()
    {
        _server.Dispose();
        _project.Dispose();
        _app.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Exits_0_when_the_client_closes_stdin_with_no_session_open()
    {
        _server.CloseStdin();
        Assert.Equal(0, await _server.ExitWithinAsync(TimeSpan.FromSeconds(10)));
        Assert.DoesNotContain("unhandled", _server.Stderr, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Closes_the_open_session_and_exits_0_when_the_client_closes_stdin()
    {
        await OpenSessionAsync();
        _server.CloseStdin();
        Assert.True(await _server.ExitWithinAsync(TimeSpan.FromSeconds(20)) == 0, _server.Stderr);
        Assert.Contains("client disconnected", _server.Stderr, StringComparison.Ordinal);
        Assert.Contains("closed (server shutdown)", _server.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Closes_the_session_and_exits_0_when_the_client_dies_with_a_call_in_flight()
    {
        await OpenSessionAsync();
        await _server.SendAsync(
            new
            {
                jsonrpc = "2.0",
                id = 3,
                method = "tools/call",
                @params = new { name = "call", arguments = new { tool = "navigate", args = new { url = "/slow" } } },
            }
        );

        // A killed client takes every pipe with it: the answer to the call has nowhere to go.
        _server.Abandon();
        Assert.Equal(0, await _server.ExitWithinAsync(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public async Task Partial_Kills_the_app_and_exits_at_once_on_a_second_signal_while_the_sessions_close()
    {
        // On Windows a SIGINT ends the server outright, so no handler runs to be interrupted.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (port, events) = await OpenHeldAppAsync();

        _server.Interrupt();

        // The first signal has the server stopping the app, which waits out its shutdownTimeout.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Stopping(events) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.True(Stopping(events), _server.Stderr);
        _server.Interrupt();
        Assert.Equal(130, await _server.ExitWithinAsync(TimeSpan.FromSeconds(5)));
        deadline = DateTime.UtcNow.AddSeconds(2);
        while (await Answers(port) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.False(await Answers(port));
    }

    [Fact]
    public async Task Partial_Finishes_closing_the_sessions_when_a_closing_terminal_hangs_up_twice()
    {
        // A closing terminal's SIGHUP is a Unix signal.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var (port, events) = await OpenHeldAppAsync();

        _server.HangUp();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!Stopping(events) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.True(Stopping(events), _server.Stderr);
        _server.HangUp();

        // The app holds its stop, so the server waits out the 15 second shutdownTimeout before it kills it.
        Assert.True(await _server.ExitWithinAsync(TimeSpan.FromSeconds(30)) == 0, _server.Stderr);
        Assert.False(await Answers(port));
    }

    // A server() app that notes SIGTERM and keeps running, so stopping it waits out its shutdownTimeout (the program's
    // serve-events-hold). A JSON config cannot declare one, so the server is the CLI's own over a code config (McpServicesHost).
    private async Task<(int Port, string Events)> OpenHeldAppAsync()
    {
        var port = FreePort();
        var events = Path.Combine(_project.Directory, "events.log");
        _server.Dispose();
        _server = RawServer.Start(
            _project.Directory,
            [
                Path.Combine(AppContext.BaseDirectory, "E2E.Tests.App.dll"),
                "mcp-services",
                _project.Directory,
                port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "held",
            ]
        );
        await _server.InitializeAsync();
        await OpenSessionAsync(new { target = "fake" });
        Assert.True(await Answers(port));
        return (port, events);
    }

    private static bool Stopping(string events) =>
        File.Exists(events) && File.ReadAllText(events).Contains("app stopping", StringComparison.Ordinal);

    private static int FreePort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<bool> Answers(int port)
    {
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(System.Net.IPAddress.Loopback, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private async Task OpenSessionAsync(object? arguments = null)
    {
        await _server.SendAsync(
            new
            {
                jsonrpc = "2.0",
                id = 2,
                method = "tools/call",
                @params = new { name = "open_session", arguments = arguments ?? new { } },
            }
        );
        var opened = await _server.ResponseAsync(2);
        Assert.False(
            opened.GetProperty("result").TryGetProperty("isError", out var error) && error.GetBoolean(),
            RawServer.ResultText(opened)
        );
    }
}
