// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace E2E.TestMu.Mobile.Tests;

/// <summary>The fake TestMu AI sessions API <c>recording.test.ts</c> stubs <c>fetch</c> with, behind an <see cref="HttpClient"/>.</summary>
internal sealed class FakeSessionsApi : HttpMessageHandler
{
    public const string Api = "https://mobile-api.lambdatest.com/mobile-automation/api/v1";

    public sealed record Call(Uri Url, string? Authorization);

    public List<Call> Calls { get; } = [];

    /// <summary>Every session the build holds, newest first, as the list returns them.</summary>
    public List<JsonObject> Sessions { get; set; } = [];

    /// <summary>Each session's details by <c>test_id</c>.</summary>
    public Dictionary<string, JsonObject> Details { get; set; } = [];

    /// <summary>A response the next request gets instead of the fake's own.</summary>
    public Func<HttpResponseMessage>? Override { get; set; }

    /// <summary>When set, a request never answers: it waits until its token is cancelled.</summary>
    public bool Hang { get; set; }

    public HttpClient Client() => new(this) { Timeout = Timeout.InfiniteTimeSpan };

    public static HttpResponseMessage Json(JsonNode body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var url = request.RequestUri!;
        lock (Calls)
        {
            Calls.Add(new Call(url, request.Headers.Authorization?.ToString()));
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (Override is { } over)
        {
            Override = null;
            return over();
        }

        var basePath = new Uri(Api).AbsolutePath;
        if (url.AbsolutePath == $"{basePath}/sessions")
        {
            var query = System.Web.HttpUtility.ParseQueryString(url.Query);
            var build = query["build"];
            var username = query["username"];
            var limit = int.Parse(query["limit"] ?? "10", CultureInfo.InvariantCulture);
            var offset = int.Parse(query["offset"] ?? "0", CultureInfo.InvariantCulture);
            var rows = Sessions
                .Where(row =>
                    (string?)row["build_name"] == build && (username is null || (string?)row["username"] == username)
                )
                .Skip(offset)
                .Take(limit)
                .Select(row => (JsonNode?)row.DeepClone())
                .ToArray();

            // An empty page is Go's nil slice: `data: null`.
            return Json(
                new JsonObject
                {
                    ["status"] = "success",
                    ["data"] = rows.Length == 0 ? null : new JsonArray(rows),
                    ["message"] = "Retrieve session list was successful",
                }
            );
        }

        var id = Uri.UnescapeDataString(url.AbsolutePath[$"{basePath}/sessions/".Length..]);
        return Details.TryGetValue(id, out var details)
            ? Json(
                new JsonObject
                {
                    ["status"] = "success",
                    ["data"] = details.DeepClone(),
                    ["message"] = "Retrieve session was successful",
                }
            )
            : Json(new JsonObject { ["status"] = "fail", ["message"] = "Not found" }, HttpStatusCode.NotFound);
    }
}
