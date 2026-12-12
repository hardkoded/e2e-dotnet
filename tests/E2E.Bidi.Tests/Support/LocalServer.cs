// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;

namespace E2E.Bidi.Tests.Support;

/// <summary>
/// The local server upstream's install tests start with <c>createServer</c>: answers a body by path, <c>hang</c> sends its first bytes and
/// never ends, anything else is a 404. .NET-only: Node has <c>http</c> built in.
/// </summary>
internal sealed class LocalServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, byte[]?> _files = [];
    private readonly List<HttpListenerResponse> _hanging = [];
    private readonly Task _loop;

    public LocalServer()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Origin = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add($"{Origin}/");
        _listener.Start();
        _loop = Task.Run(ServeAsync);
    }

    public string Origin { get; }

    /// <summary>Answers <paramref name="body"/> at <c>/name</c>; null is a body that hangs.</summary>
    public void Set(string name, byte[]? body)
    {
        lock (_files)
        {
            _files[$"/{name}"] = body;
        }
    }

    public void Dispose()
    {
        lock (_hanging)
        {
            foreach (var response in _hanging)
            {
                response.Abort();
            }
        }

        _listener.Close();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop ends with the listener.
            return;
        }
    }

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            _ = Task.Run(() => Answer(context));
        }
    }

    private void Answer(HttpListenerContext context)
    {
        var response = context.Response;
        byte[]? body;
        bool found;
        lock (_files)
        {
            found = _files.TryGetValue(context.Request.Url!.AbsolutePath, out body);
        }

        try
        {
            if (!found)
            {
                response.StatusCode = 404;
                response.StatusDescription = "Not Found";
                var text = "not found"u8.ToArray();
                response.ContentLength64 = text.Length;
                response.OutputStream.Write(text);
                response.Close();
                return;
            }

            response.ContentType = "application/octet-stream";
            if (body is null)
            {
                lock (_hanging)
                {
                    _hanging.Add(response);
                }

                response.SendChunked = true;
                response.OutputStream.Write(new byte[1024]);
                response.OutputStream.Flush();
                return;
            }

            response.ContentLength64 = body.Length;
            response.OutputStream.Write(body);
            response.Close();
        }
        catch (Exception error) when (error is HttpListenerException or IOException or ObjectDisposedException)
        {
            // The client went away.
            return;
        }
    }
}
