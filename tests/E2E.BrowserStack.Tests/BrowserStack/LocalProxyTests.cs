// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.BrowserStack.Tests.BrowserStack;

/// <summary>
/// Ports the BrowserStack Local proxy tests: a loopback WebDriver proxy that forwards requests to the endpoint named by
/// <c>BROWSERSTACK_WEBDRIVER_ENDPOINT</c> and injects the BrowserStack Local capabilities into <c>POST /session</c> bodies.
/// </summary>
public sealed class LocalProxyTests : IDisposable
{
    private readonly HttpListener _upstream;
    private readonly List<string> _recorded = new();
    private readonly int _port;

    public LocalProxyTests()
    {
        _port = FreePort();
        _upstream = new HttpListener();
        _upstream.Prefixes.Add("http://127.0.0.1:" + _port + "/");
        _upstream.Start();
        _ = Task.Run(async () =>
        {
            while (_upstream.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _upstream.GetContextAsync();
                }
                catch (HttpListenerException)
                {
                    break;
                }

                await HandleUpstreamAsync(context);
            }
        });
    }

    public void Dispose()
    {
        _upstream.Stop();
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private async Task HandleUpstreamAsync(HttpListenerContext context)
    {
        var request = context.Request;
        string body = "";
        if (request.HasEntityBody)
        {
            using var reader = new StreamReader(request.InputStream);
            body = await reader.ReadToEndAsync();
        }

        lock (_recorded)
        {
            _recorded.Add($"{request.HttpMethod} {request.Url} auth={request.Headers["Authorization"]} body={body}");
        }

        var payload = Encoding.UTF8.GetBytes("{\"value\":{\"ok\":true}}");
        context.Response.StatusCode = 200;
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = payload.Length;
        await context.Response.OutputStream.WriteAsync(payload);
        context.Response.Close();
    }

    private async Task WaitForRecordAsync(int count)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (_recorded.Count < count)
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Expected {count} recorded upstream requests, got {_recorded.Count}");
            }

            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Forwards_a_POST_session_to_the_endpoint_and_injects_the_local_capabilities()
    {
        var endpoint = $"http://127.0.0.1:{_port}/";
        var env = new Dictionary<string, string?> { ["BROWSERSTACK_WEBDRIVER_ENDPOINT"] = endpoint };
        await using var proxy = await LocalProxy.StartAsync(env, "ci-1");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(proxy.Url + "session"))
        {
            Content = new StringContent(
                "{\"capabilities\":{\"alwaysMatch\":{\"platformName\":\"Android\"}}}",
                Encoding.UTF8,
                "application/json"
            ),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Basic dXNlcjpwYXNz");
        try
        {
            using var response = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        catch (Exception)
        {
            // The proxy's response is not the point of this test.
        }

        await WaitForRecordAsync(1);
        var record = _recorded[0];
        Assert.StartsWith("POST http://127.0.0.1:", record);
        Assert.Contains("auth=Basic dXNlcjpwYXNz", record);
        Assert.Contains("\"local\":true", record);
        Assert.Contains("\"localIdentifier\":\"ci-1\"", record);
    }

    [Fact]
    public async Task Forwards_a_get_without_injecting_local_capabilities()
    {
        var endpoint = $"http://127.0.0.1:{_port}/";
        var env = new Dictionary<string, string?> { ["BROWSERSTACK_WEBDRIVER_ENDPOINT"] = endpoint };
        await using var proxy = await LocalProxy.StartAsync(env, null);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        try
        {
            using var response = await http.GetAsync(new Uri(proxy.Url + "status"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        catch (Exception)
        {
            // The proxy's response is not the point of this test.
        }

        await WaitForRecordAsync(1);
        var record = _recorded[0];
        Assert.StartsWith("GET http://127.0.0.1:", record);
        Assert.DoesNotContain("\"local\":true", record);
    }
}
