// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using E2E.Bidi.Install;
using E2E.Bidi.Launch;

namespace E2E.Bidi.Tests.Launch;

/// <summary>Ported from <c>describe.skipIf(process.platform === 'win32')("Firefox's BiDi handshake")</c> in upstream's <c>packages/bidi/tests/unit/launch.test.ts</c>.</summary>
public sealed class FirefoxsBiDiHandshakeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-launch-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>A stand-in for Firefox that prints its BiDi endpoint on <paramref name="port"/> and then runs until it is killed.</summary>
    private string FakeFirefox(string name, int port)
    {
        var executable = Path.Combine(_root, name);
        File.WriteAllText(
            executable,
            $"#!/bin/sh\necho \"WebDriver BiDi listening on ws://127.0.0.1:{port}\"\nexec sleep 30\n"
        );
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(executable, (UnixFileMode)0b111_101_101);
        }

        return executable;
    }

    private static Task<LaunchedBrowser> Launch(
        string executable,
        int timeoutMs,
        CancellationToken cancellationToken = default
    ) =>
        BrowserLauncher.LaunchBrowserAsync(
            new E2E.Bidi.Launch.LaunchOptions(
                BrowserName.Firefox,
                executable,
                false,
                [],
                new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH") },
                TimeSpan.FromMilliseconds(timeoutMs)
            ),
            cancellationToken
        );

    [Fact]
    public async Task Fails_the_launch_with_BROWSER_LAUNCH_FAILED_when_the_endpoint_refuses_the_connection()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var error = await Assert.ThrowsAsync<InfrastructureException>(() =>
            Launch(FakeFirefox("refused", port), 10_000)
        );
        Assert.Equal("BROWSER_LAUNCH_FAILED", error.Code);
        Assert.Contains("failed to open", error.Message);
    }

    [Fact]
    public async Task Fails_the_launch_within_its_timeout_when_the_endpoint_never_answers_the_handshake()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var sockets = new List<TcpClient>();
        var closed = 0;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var stop = new CancellationTokenSource();
        var accepting = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var socket = await listener.AcceptTcpClientAsync(stop.Token);
                    lock (sockets)
                    {
                        sockets.Add(socket);
                    }

                    _ = Task.Run(async () =>
                    {
                        // Reads and never answers; counts the close.
                        var buffer = new byte[4096];
                        try
                        {
                            while (await socket.GetStream().ReadAsync(buffer) > 0) { }
                        }
                        catch (IOException e)
                        {
                            Debug.WriteLine(e.Message);
                        }

                        _ = Interlocked.Increment(ref closed);
                    });
                }
            }
            catch (OperationCanceledException e)
            {
                Debug.WriteLine(e.Message);
            }
        });
        try
        {
            var error = await Assert.ThrowsAsync<InfrastructureException>(() =>
                Launch(FakeFirefox("silent", port), 500)
            );
            Assert.Equal("BROWSER_LAUNCH_FAILED", error.Code);
            Assert.Contains("did not accept a BiDi connection", error.Message);
            // The handshake the launch gave up on is cut, not left open.
            int count;
            lock (sockets)
            {
                count = sockets.Count;
            }

            Assert.True(count > 0);
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Volatile.Read(ref closed) != count && DateTime.UtcNow < deadline)
            {
                await Task.Delay(25);
            }

            Assert.Equal(count, Volatile.Read(ref closed));
        }
        finally
        {
            await stop.CancelAsync();
            await accepting;
            lock (sockets)
            {
                foreach (var socket in sockets)
                {
                    socket.Dispose();
                }
            }

            listener.Stop();
        }
    }
}
