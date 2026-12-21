// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json;
using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.RequestResponse;

/// <summary>
/// Upstream: <c>packages/e2e/tests/integration/request-response.test.ts</c>: response bodies stay readable after the request step, until the
/// attempt ends. The run is the in-memory one (see <c>RequestFixture</c>), over a server a handler answers.
/// </summary>
public sealed class RequestResponseTests
{
    private static async Task RunRequestAsync(Func<E2ESession, Task> body)
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = """{"targets":[{"name":"fake","app":{"url":"http://127.0.0.1:1"}}]}""",
                    Tests = [new InMemoryTest("request", body)],
                }
            );
            var result = RunProject.ResultByTitle(outcome, "request");
            Expect.That(result.Status, result.Attempts[0].Error?.Message).ToBe(E2E.Reports.ResultStatus.Passed);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static async Task WriteAsync(HttpListenerResponse response, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        await response.OutputStream.FlushAsync().ConfigureAwait(false);
    }

    [Fact]
    public async Task Lets_the_test_read_and_acknowledge_the_first_chunk_before_the_server_finishes()
    {
        HttpListenerResponse? held = null;
        await using var server = RecordingServer.Start(
            async (incoming, response) =>
            {
                if (incoming.Url!.AbsolutePath == "/ack")
                {
                    await WriteAsync(held!, "last").ConfigureAwait(false);
                    held!.Close();
                    response.StatusCode = 204;
                    response.Close();
                    return;
                }

                held = response;
                response.StatusCode = 200;
                response.StatusDescription = "Streaming";
                response.ContentType = "text/event-stream";
                response.SendChunked = true;
                await WriteAsync(response, "first").ConfigureAwait(false);
            }
        );
        await RunRequestAsync(async session =>
        {
            var request = session.Request;
            var reply = await request.GetAsync(
                $"{server.Url}/events",
                new APIRequestOptions { Timeout = TimeSpan.FromMilliseconds(1500) }
            );
            Expect.That(reply is Response).ToBe(true);
            Expect.That(reply.StatusText).ToBe("Streaming");
            var body = reply.Body!;
            var buffer = new byte[64];
            var first = await body.ReadAsync(buffer);
            Expect.That(Encoding.UTF8.GetString(buffer, 0, first)).ToBe("first");
            Expect.That(reply.BodyUsed).ToBe(true);
            Expect.That((await request.PostAsync($"{server.Url}/ack")).Status).ToBe(204);
            var last = await body.ReadAsync(buffer);
            Expect.That(Encoding.UTF8.GetString(buffer, 0, last)).ToBe("last");
            Expect.That(await body.ReadAsync(buffer)).ToBe(0);
        });
        Expect.That(server.Requests).ToEqual(new[] { "/events", "/ack" });
    }

    [Fact]
    public async Task Keeps_native_metadata_and_allows_one_read_per_clone()
    {
        await using var server = RecordingServer.Start(
            async (incoming, response) =>
            {
                if (incoming.Url!.AbsolutePath == "/multipart")
                {
                    response.ContentType = "multipart/form-data; boundary=XB";
                    await WriteAsync(
                            response,
                            "--XB\r\nContent-Disposition: form-data; name=\"name\"\r\n\r\nAda\r\n"
                                + "--XB\r\nContent-Disposition: form-data; name=\"report\"; filename=\"report.csv\"\r\nContent-Type: text/csv\r\n\r\nid,total\r\n1,42\r\n--XB--\r\n"
                        )
                        .ConfigureAwait(false);
                    response.Close();
                    return;
                }

                response.ContentType = "application/x-www-form-urlencoded";
                response.Headers.Add("set-cookie", "a=1");
                response.Headers.Add("set-cookie", "b=2");
                await WriteAsync(response, "name=Ada").ConfigureAwait(false);
                response.Close();
            }
        );
        await RunRequestAsync(async session =>
        {
            var request = session.Request;
            var response = await request.GetAsync($"{server.Url}/form");
            Expect.That(response.Type).ToBe("basic");
            Expect.That(response.BodyUsed).ToBe(false);
            var copy = response.Clone();
            Expect.That(copy.Url).ToBe(response.Url);
            Expect.That(copy.Headers.GetSetCookie()).ToEqual(new[] { "a=1", "b=2" });
            Expect.That(Encoding.UTF8.GetString(await copy.Clone().BytesAsync())).ToBe("name=Ada");
            Expect.That(Encoding.UTF8.GetString(await copy.Clone().BytesAsync())).ToBe("name=Ada");
            var blob = await copy.Clone().BlobAsync();
            Expect.That(blob.Type).ToBe("application/x-www-form-urlencoded");
            Expect.That(Encoding.UTF8.GetString(await blob.ToArrayAsync())).ToBe("name=Ada");
            Expect.That((await copy.FormDataAsync()).First(pair => pair.Key == "name").Value).ToBe("Ada");
            Expect.That(response.BodyUsed).ToBe(false);
            Expect.That(await response.TextAsync()).ToBe("name=Ada");
            Expect.That(response.BodyUsed).ToBe(true);
            var rejected = await Record.ExceptionAsync(() => response.JsonAsync<object>());
            Expect.That(rejected is InvalidOperationException).ToBe(true);
            Expect.That(Record.Exception(() => response.Clone()) is InvalidOperationException).ToBe(true);
            var empty = await request.HeadAsync($"{server.Url}/form");
            Expect.That(empty.Body is null).ToBe(true);
            Expect.That(await empty.TextAsync()).ToBe("");
            var multipart = await (await request.GetAsync($"{server.Url}/multipart")).FormDataAsync();
            Expect.That(multipart[0].Value).ToBe("Ada");
            Expect.That(multipart[1].FileName).ToBe("report.csv");
            Expect.That(multipart[1].File!.Type).ToBe("text/csv");
            Expect.That(Encoding.UTF8.GetString(await multipart[1].File!.ToArrayAsync())).ToBe("id,total\r\n1,42");
        });
    }

    [Fact]
    public async Task Keeps_invalid_JSON_out_of_errors_on_every_clone()
    {
        await using var server = RecordingServer.Start(
            async (_, response) =>
            {
                await WriteAsync(response, "private-response-body").ConfigureAwait(false);
                response.Close();
            }
        );
        await RunRequestAsync(async session =>
        {
            var original = await session.Request.GetAsync($"{server.Url}/bad?hidden=1");
            foreach (var copy in new[] { original.Clone().Clone(), original })
            {
                var failure = await Record.ExceptionAsync(() => copy.JsonAsync<object>());
                Expect.That(failure is JsonException).ToBe(true);
                Expect.That(failure!.Message).ToBe($"the response body of GET {server.Url}/bad is not valid JSON");
            }
        });
    }

    // .NET-only: `Response.Body` is a Stream, which Fetch's `body` is not, so no upstream `it` covers a stream taken during a whole-body read.
    [Fact]
    public async Task Refuses_a_body_stream_while_a_whole_body_read_is_pending()
    {
        HttpListenerResponse? held = null;
        await using var server = RecordingServer.Start(
            async (_, response) =>
            {
                held = response;
                response.SendChunked = true;
                await WriteAsync(response, "first").ConfigureAwait(false);
            }
        );
        await RunRequestAsync(async session =>
        {
            var reply = await session.Request.GetAsync($"{server.Url}/events");
            var reading = reply.TextAsync();
            var refused = Record.Exception(() => reply.Body);
            Expect.That(refused is InvalidOperationException).ToBe(true);
            held!.Close();
            Expect.That(await reading).ToBe("first");
        });
    }

    // .NET-only: the lock, the no-body claim and the reader token belong to `Response`, which Fetch's `Response` does not expose this way.
    [Fact]
    public async Task Reads_a_response_with_no_body_again_and_refuses_a_form_with_a_suffixed_media_type()
    {
        await using var server = RecordingServer.Start(
            async (_, response) =>
            {
                response.ContentType = "application/x-www-form-urlencoded-json";
                await WriteAsync(response, "n=1").ConfigureAwait(false);
                response.Close();
            }
        );
        await RunRequestAsync(async session =>
        {
            var empty = await session.Request.HeadAsync($"{server.Url}/form");
            Expect.That(await empty.TextAsync()).ToBe("");
            Expect.That(await empty.TextAsync()).ToBe("");
            Expect.That(empty.BodyUsed).ToBe(false);
            Expect.That(empty.Clone().Body is null).ToBe(true);
            var suffixed = await session.Request.GetAsync($"{server.Url}/form");
            var refused = await Record.ExceptionAsync(() => suffixed.Clone().FormDataAsync());
            Expect.That(refused is InvalidOperationException).ToBe(true);
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            var read = await Record.ExceptionAsync(() => suffixed.Clone().TextAsync(cancelled.Token));
            Expect.That(read is OperationCanceledException).ToBe(true);
        });
    }
}
