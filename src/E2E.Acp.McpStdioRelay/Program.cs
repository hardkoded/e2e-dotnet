// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

// Pipes the agent's MCP stdio to the test worker over its private loopback URL. Upstream's mcp-stdio-relay.ts upgrades that URL to a byte
// stream; this relay posts each line the agent writes to it and writes the answer back as one line, since the worker's HTTP listener cannot
// take a connection over. It never prints the URL.
var url = Environment.GetEnvironmentVariable("E2E_ACP_MCP_URL");
if (url is null)
{
    throw new InvalidOperationException("The e2e MCP relay needs its worker URL");
}

using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
var writeGate = new object();
using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
var pending = new List<Task>();
var failed = 0;

// Ends the relay without printing its private URL.
void Fail()
{
    if (Interlocked.Exchange(ref failed, 1) == 0)
    {
        Console.Error.WriteLine("Could not connect to the e2e tool server");
        Environment.Exit(1);
    }
}

async Task Forward(string line)
{
    try
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(line, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await http.SendAsync(request).ConfigureAwait(false);
        var body = (await response.Content.ReadAsStringAsync().ConfigureAwait(false)).Trim();
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            Fail();
        }
        else if (body.Length > 0)
        {
            lock (writeGate)
            {
                output.Write(body.ReplaceLineEndings(" ") + "\n");
            }
        }
    }
    catch (Exception error) when (error is HttpRequestException or IOException or TaskCanceledException)
    {
        Fail();
    }
}

string? line;
while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) is not null)
{
    if (line.Length > 0)
    {
        pending.Add(Forward(line));
    }
}

// The agent closed its end: answer what it asked, then exit.
await Task.WhenAll(pending).ConfigureAwait(false);
return 0;
