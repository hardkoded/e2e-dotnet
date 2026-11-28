// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Revyl.Tests.Web;

/// <summary>One request the provider sent: the harness's <c>Call</c> of upstream <c>web.test.ts</c>.</summary>
public sealed record Call(string Method, string Url, JsonNode? Body, string? Authorization, string? UserAgent)
{
    public string Path => new Uri(Url).AbsolutePath;
}

/// <summary>
/// A scripted Revyl API, the stand-in of upstream's stubbed <c>fetch</c>: it answers by <c>METHOD path</c>, the first
/// matching prefix, and a route set again keeps its place.
/// </summary>
public sealed class FakeRevyl : HttpMessageHandler
{
    private readonly List<(string Key, Func<Call, HttpResponseMessage> Answer)> _routes = [];

    public List<Call> Calls { get; set; } = [];

    public Func<Call, HttpResponseMessage> this[string key]
    {
        get => _routes.First(route => route.Key == key).Answer;
        set
        {
            var index = _routes.FindIndex(route => route.Key == key);
            if (index < 0)
            {
                _routes.Add((key, value));
            }
            else
            {
                _routes[index] = (key, value);
            }
        }
    }

    public static HttpResponseMessage Json(JsonNode body, int status = 200) =>
        new((HttpStatusCode)status)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };

    public static HttpResponseMessage Text(string body, int status) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "text/html") };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var text = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var call = new Call(
            request.Method.Method,
            request.RequestUri!.AbsoluteUri,
            text is null ? null : JsonNode.Parse(text),
            request.Headers.Authorization?.ToString(),
            request.Headers.UserAgent.ToString() is { Length: > 0 } agent ? agent : null
        );
        Calls.Add(call);
        var line = $"{call.Method} {call.Path}";
        var route = _routes.FirstOrDefault(route => line.StartsWith(route.Key, StringComparison.Ordinal));
        return route.Answer is null ? throw new InvalidOperationException($"unscripted {line}") : route.Answer(call);
    }
}
