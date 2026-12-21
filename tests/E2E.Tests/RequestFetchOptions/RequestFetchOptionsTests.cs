// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Core;

namespace E2E.Tests.RequestFetchOptions;

/// <summary>
/// Upstream: <c>packages/e2e/tests/integration/request-fetch-options.test.ts</c>: what the server actually receives through the request fixture,
/// with upstream's method case, streamed uploads, and Fetch options.
/// </summary>
public sealed class RequestFetchOptionsTests
{
    private static async Task<RunOutcome> RunAsync(params InMemoryTest[] tests)
    {
        var (outcome, project) = await RunInProjectAsync(tests);
        project.Cleanup();
        return outcome;
    }

    private static async Task<(RunOutcome Outcome, FixtureProject Project)> RunInProjectAsync(
        params InMemoryTest[] tests
    )
    {
        var config = new JsonObject { ["targets"] = new JsonArray(new JsonObject { ["name"] = "api" }) }.ToJsonString();
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config,
                    Tests = tests,
                }
            );
            return (outcome, project);
        }
        catch
        {
            project.Cleanup();
            throw;
        }
    }

    private static E2E.Reports.ReportError? ErrorOf(RunOutcome outcome, string title) =>
        RunProject.ResultByTitle(outcome, title).Attempts[0].Error;

    private static APIRequestErrorKind KindOf(E2EException failure) => ((APIRequestError)failure).Kind;

    private static async Task<E2EException> FailureOf(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (E2EException error)
        {
            return error;
        }

        throw new InvalidOperationException("The call was expected to fail.");
    }

    [Fact]
    public async Task Partial_Uppercases_only_the_six_methods_Fetch_normalizes_on_the_wire_and_in_step_labels()
    {
        await using var server = new RequestRecordingServer();
        var url = $"{server.Url}/items";
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                foreach (
                    var method in new[] { "deLEte", "get", "Head", "options", "post", "put", "patch", "pAtCh", "Purge" }
                )
                {
                    if (method is "patch" or "pAtCh")
                    {
                        var refused = await FailureOf(() =>
                            session.Request.FetchAsync(url, new APIRequestFetchOptions { Method = method })
                        );
                        Expect.That(refused.Code).ToBe("INVALID_ARGUMENT");
                        Expect.That(refused.Message).ToContain("this runtime cannot send the method as written");
                        continue;
                    }

                    var response = await session.Request.FetchAsync(
                        url,
                        new APIRequestFetchOptions { Method = method }
                    );
                    Expect.That(response.Status).ToBe(200);
                }

                await session.Request.PatchAsync(url);
            }));
        Expect
            .That(server.Requests.Select(request => request.Method).ToArray())
            .ToEqual(new[] { "DELETE", "GET", "HEAD", "OPTIONS", "POST", "PUT", "Purge", "PATCH" });
        Expect.That(outcome.Document!.ToJsonString()).ToContain($"pAtCh {url}");
    }

    /// <summary>
    /// Partial: a .NET stream yields bytes, not string chunks or an async iterable, so the upstream async-iterable upload is left out.
    /// </summary>
    [Fact]
    public async Task Partial_Streams_split_UTF8_bytes_and_chunks_without_setting_a_content_type()
    {
        await using var server = new RequestRecordingServer();
        var bytes = Encoding.UTF8.GetBytes("a✓b");
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var stream = new StreamContent(new ChunkedBytesStream([bytes[..2], bytes[2..]]));
                await session.Request.PutAsync(server.Url, new APIRequestOptions { Body = stream });
                var parts = new StreamContent(new MemoryStream(bytes));
                await session.Request.PostAsync(server.Url, new APIRequestOptions { Body = parts });
                var nodeStream = new StreamContent(new ChunkedBytesStream([bytes[..2], bytes[2..]]));
                var options = new APIRequestOptions { Body = nodeStream };
                var upload = session.Request.PutAsync(server.Url, options);
                var reused = await FailureOf(() => session.Request.PutAsync(server.Url, options));
                Expect.That(reused.Code).ToBe("INVALID_ARGUMENT");
                await upload;
                var again = await FailureOf(() => session.Request.PutAsync(server.Url, options));
                Expect.That(again.Code).ToBe("INVALID_ARGUMENT");
            }));
        Expect
            .That(
                server
                    .Requests.Select(request => (request.Method, request.BodyText, request.Header("content-type")))
                    .ToArray()
            )
            .ToEqual(
                new (string, string, string?)[] { ("PUT", "a✓b", null), ("POST", "a✓b", null), ("PUT", "a✓b", null) }
            );
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
    }

    [Fact]
    public async Task Refuses_reuse_of_a_stream_without_interrupting_its_active_upload()
    {
        await using var server = new RequestRecordingServer();
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var body = new GateStream("first", "last");
                var options = new APIRequestOptions { Body = new StreamContent(body) };
                var upload = session.Request.PutAsync(server.Url, options);
                await body.Started.Task;
                var reused = await FailureOf(() => session.Request.PutAsync(server.Url, options));
                Expect.That(reused.Code).ToBe("INVALID_ARGUMENT");
                body.Resume.TrySetResult();
                Expect.That((await upload).Status).ToBe(200);
            }));
        Expect.That(server.Requests.Select(request => request.BodyText).ToArray()).ToEqual(new[] { "firstlast" });
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
    }

    [Fact]
    public async Task Passes_referrer_cache_integrity_keepalive_and_priority_to_Fetch()
    {
        await using var server = new RequestRecordingServer(_ => RequestRecordingServer.Response.Ok("verified"));
        var digest = "sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("verified")));
        var different = "sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes("different")));
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                foreach (var integrity in new[] { "md5-abc", "sha-256-abc", "   ", "sha256-abc", "sha512-!!!" })
                {
                    var refused = await FailureOf(() =>
                        session.Request.GetAsync(server.Url, new APIRequestOptions { Integrity = integrity })
                    );
                    Expect.That(refused.Code).ToBe("INVALID_ARGUMENT");
                }

                var referrer = "https://example.org/account?item=7";
                var response = await session.Request.GetAsync(
                    server.Url,
                    new APIRequestOptions
                    {
                        Referrer = referrer,
                        Cache = RequestCache.NoStore,
                        KeepAlive = true,
                        Priority = RequestPriority.High,
                        Integrity = digest,
                    }
                );
                Expect.That(await response.TextAsync()).ToBe("verified");
                await session.Request.GetAsync(
                    server.Url,
                    new APIRequestOptions
                    {
                        Referrer = referrer,
                        ReferrerPolicy = RequestReferrerPolicy.UnsafeUrl,
                        Cache = RequestCache.NoCache,
                    }
                );
                var mismatched = await FailureOf(() =>
                    session.Request.GetAsync(
                        server.Url,
                        new APIRequestOptions { Integrity = $"md5-ignored\t{different}" }
                    )
                );
                Expect.That(mismatched.Code).ToBe("ACTION_FAILED");
                Expect.That(KindOf(mismatched)).ToBe(APIRequestErrorKind.Network);
            }));
        Expect.That(server.Requests).ToHaveLength(3);
        Expect
            .That(server.Requests[0].Headers)
            .ToMatchObject(
                new Dictionary<string, string>
                {
                    ["referer"] = "https://example.org/",
                    ["cache-control"] = "no-cache",
                    ["pragma"] = "no-cache",
                }
            );
        Expect
            .That(server.Requests[1].Headers)
            .ToMatchObject(
                new Dictionary<string, string>
                {
                    ["referer"] = "https://example.org/account?item=7",
                    ["cache-control"] = "max-age=0",
                }
            );
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
    }

    // .NET-only: the Fetch redirect rule for streamed uploads in upstream's request.mdx, which has no upstream it in this commit.
    [Fact]
    public async Task Streamed_uploads_fail_on_301_302_307_308_and_303_redirects_to_a_GET_without_a_body()
    {
        await using var server = new RequestRecordingServer(request =>
        {
            if (request.Target.StartsWith("/redirect/", StringComparison.Ordinal))
            {
                var status = int.Parse(request.Target["/redirect/".Length..], CultureInfo.InvariantCulture);
                return new RequestRecordingServer.Response(status, "Redirect", [("location", "/after")], []);
            }

            return RequestRecordingServer.Response.Ok("after");
        });
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                foreach (var status in new[] { 301, 302, 307, 308 })
                {
                    var failed = await FailureOf(() =>
                        session.Request.PostAsync(
                            $"{server.Url}/redirect/{status}",
                            new APIRequestOptions { Body = new StreamContent(new MemoryStream([1])) }
                        )
                    );
                    Expect.That(failed.Code).ToBe("ACTION_FAILED");
                }

                var followed = await session.Request.PostAsync(
                    $"{server.Url}/redirect/303",
                    new APIRequestOptions { Body = new StreamContent(new MemoryStream([1])) }
                );
                Expect.That(followed.Status).ToBe(200);
                Expect.That(await followed.TextAsync()).ToBe("after");
            }));
        Expect
            .That(
                server
                    .Requests.Select(request =>
                        $"{request.Method} {request.Target} {(request.Body.Length == 0 ? "" : "body")}"
                    )
                    .ToArray()
            )
            .ToEqual(
                new[]
                {
                    "POST /redirect/301 body",
                    "POST /redirect/302 body",
                    "POST /redirect/307 body",
                    "POST /redirect/308 body",
                    "POST /redirect/303 body",
                    "GET /after ",
                }
            );
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
    }

    // .NET-only: a streamed upload's 303 becomes a bodyless GET that can follow later redirects.
    [Fact]
    public async Task Streamed_upload_303_follows_a_later_redirect_as_a_GET_without_a_body()
    {
        await using var server = new RequestRecordingServer(request =>
        {
            if (request.Target == "/redirect/303")
            {
                return new RequestRecordingServer.Response(303, "See Other", [("location", "/after")], []);
            }

            if (request.Target == "/after")
            {
                return new RequestRecordingServer.Response(302, "Found", [("location", "/done")], []);
            }

            return RequestRecordingServer.Response.Ok("done");
        });
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var followed = await session.Request.PostAsync(
                    $"{server.Url}/redirect/303",
                    new APIRequestOptions { Body = new StreamContent(new MemoryStream([1])) }
                );
                Expect
                    .That((followed.Status, followed.Redirected, followed.Url))
                    .ToBe((200, true, $"{server.Url}/done"));
                Expect.That(await followed.TextAsync()).ToBe("done");
            }));
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
        Expect
            .That(
                server
                    .Requests.Select(request =>
                        $"{request.Method} {request.Target} {(request.Body.Length == 0 ? "" : "body")}"
                    )
                    .ToArray()
            )
            .ToEqual(new[] { "POST /redirect/303 body", "GET /after ", "GET /done " });
    }

    /// <summary>
    /// Partial: the port has no locked stream state and streams carry no chunks, so the locked-stream and async-iterator cases of upstream
    /// are checked through a used <see cref="StreamContent"/> instead.
    /// </summary>
    [Fact]
    public async Task Partial_Refuses_invalid_options_and_unavailable_streams_before_sending_anything()
    {
        await using var server = new RequestRecordingServer();
        const string placeholder = "bad-referrer-value";
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                foreach (
                    var options in new[]
                    {
                        new APIRequestOptions { Referrer = placeholder },
                        new APIRequestOptions { ReferrerPolicy = (RequestReferrerPolicy)99 },
                        new APIRequestOptions { Cache = RequestCache.OnlyIfCached },
                        new APIRequestOptions { Cache = (RequestCache)99 },
                        new APIRequestOptions { Priority = (RequestPriority)99 },
                        new APIRequestOptions { Body = new StreamContent(new MemoryStream([120])), KeepAlive = true },
                    }
                )
                {
                    var refused = await FailureOf(() => session.Request.PostAsync(server.Url, options));
                    Expect.That(refused.Code).ToBe("INVALID_ARGUMENT");
                }

                var source = new ThrowingStream(new InvalidOperationException("not reached"));
                var fresh = new StreamContent(source);
                var badUrl = await FailureOf(() =>
                    session.Request.PutAsync("http://[bad", new APIRequestOptions { Body = fresh })
                );
                Expect.That(badUrl.Code).ToBe("POLICY_DENIED");
                Expect.That(source.DisposeCount).ToBeGreaterThan(0);
                var trace = await FailureOf(() =>
                    session.Request.FetchAsync(
                        server.Url,
                        new APIRequestFetchOptions
                        {
                            Body = new StreamContent(new ThrowingStream(new InvalidOperationException("not reached"))),
                            Method = "TRACE",
                        }
                    )
                );
                Expect.That(trace.Code).ToBe("INVALID_ARGUMENT");
                Expect.That(trace.Message).ToContain("TRACE");
                var reuse = new APIRequestOptions { Body = fresh };
                var locked = await FailureOf(() => session.Request.PutAsync($"{server.Url}/upload", reuse));
                Expect.That(locked.Code).ToBe("INVALID_ARGUMENT");
                var disturbed = await FailureOf(() => session.Request.PutAsync($"{server.Url}/upload", reuse));
                Expect.That(disturbed.Code).ToBe("INVALID_ARGUMENT");
                Expect.That(source.DisposeCount).ToBe(1);
            }));
        Expect.That(server.Requests.Count).ToBe(0);
        var steps = RunProject.ResultByTitle(outcome, "request").Attempts[0].Steps.Select(step => step.Label).ToList();
        Expect
            .That(steps.Skip(Math.Max(0, steps.Count - 4)).ToArray())
            .ToEqual(new[] { "", "", $"PUT {server.Url}/upload", $"PUT {server.Url}/upload" });
        Expect.That(outcome.Document!.ToJsonString()).Not.ToContain(placeholder);
    }

    /// <summary>
    /// Partial: a .NET stream's <see cref="System.IDisposable.Dispose"/> is synchronous, so a cleanup that never settles is checked with a
    /// stream whose dispose throws, and the async-iterator <c>return</c> case is left out. The <c>redirect</c> mode is left out too: the test could not get the HTTP
    /// client to deliver a redirect while the upload was stalled.
    /// </summary>
    [Fact]
    public async Task Partial_Cancels_stalled_uploads_and_unlocks_the_source_even_when_cleanup_never_settles()
    {
        await using var server = new SilentServer();
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                session.SetAttemptTimeout(TimeSpan.FromSeconds(5));
                foreach (var mode in new[] { "timeout", "aborted", "pre-abort", "invalid" })
                {
                    using var controller = new CancellationTokenSource();
                    var body = new StalledStream(first: "first");
                    if (mode == "pre-abort")
                    {
                        controller.Cancel();
                    }

                    var options = new APIRequestOptions
                    {
                        Body = new StreamContent(body),
                        Redirect = RequestRedirect.Error,
                        Timeout =
                            mode == "invalid" ? TimeSpan.FromMilliseconds(-1)
                            : mode == "timeout" ? TimeSpan.FromMilliseconds(300)
                            : TimeSpan.FromMilliseconds(2000),
                    };
                    var pending = session.Request.PutAsync(server.Url, options, controller.Token);
                    if (mode == "aborted")
                    {
                        await body.Started.Task;
                        await controller.CancelAsync();
                    }

                    var failed = await FailureOf(() => pending);
                    Expect.That(failed.Code).ToBe(mode == "invalid" ? "INVALID_ARGUMENT" : "ACTION_FAILED");
                    if (mode != "invalid")
                    {
                        Expect
                            .That(KindOf(failed))
                            .ToBe(
                                mode switch
                                {
                                    "timeout" => APIRequestErrorKind.Timeout,
                                    _ => APIRequestErrorKind.Aborted,
                                }
                            );
                    }

                    Expect.That(body.DisposeCount).ToBeGreaterThan(0);
                    var reused = await FailureOf(() => session.Request.PutAsync(server.Url, options));
                    Expect.That(reused.Code).ToBe("INVALID_ARGUMENT");
                }

                foreach (var options in new[] { 300, -1 })
                {
                    using var controller = new CancellationTokenSource();
                    if (options == -1)
                    {
                        controller.Cancel();
                    }

                    var body = new StalledStream(throwOnDispose: true);
                    var requestOptions = new APIRequestOptions
                    {
                        Body = new StreamContent(body),
                        Timeout = TimeSpan.FromMilliseconds(Math.Abs(options)),
                    };
                    var failed = await FailureOf(() =>
                        session.Request.PutAsync(server.Url, requestOptions, controller.Token)
                    );
                    Expect.That(failed.Code).ToBe("ACTION_FAILED");
                    Expect
                        .That(KindOf(failed))
                        .ToBe(options == -1 ? APIRequestErrorKind.Aborted : APIRequestErrorKind.Timeout);
                    Expect.That(body.DisposeCount).ToBeGreaterThan(0);
                }
            }));
        Expect.That(ErrorOf(outcome, "request")).ToBeNull();
    }

    /// <summary>
    /// Partial: a .NET stream yields bytes, not chunks, so the invalid-chunk refusal is left out; a stream that throws when read covers what
    /// upstream's iterator does.
    /// </summary>
    [Fact]
    public async Task Partial_Keeps_upload_errors_available_to_the_caller_and_out_of_the_report()
    {
        await using var server = new RequestRecordingServer();
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var reason = new InvalidOperationException("private-" + "upload-diagnostic");
                var failed = await FailureOf(() =>
                    session.Request.PostAsync(
                        server.Url,
                        new APIRequestOptions { Body = new StreamContent(new ThrowingStream(reason)) }
                    )
                );
                Expect.That(failed.Code).ToBe("ACTION_FAILED");
                Expect.That(KindOf(failed)).ToBe(APIRequestErrorKind.Network);
                Expect.That(ReferenceEquals(failed.InnerException, reason)).ToBe(true);
            }));
        var recorded = outcome.Document!.ToJsonString();
        Expect.That(recorded).ToContain("failed during a streamed upload");
        Expect.That(recorded).Not.ToContain("private-upload-diagnostic");
    }

    [Fact]
    public async Task Matches_private_upload_causes_without_printing_them_in_assertion_failures_or_artifacts()
    {
        await using var server = new RequestRecordingServer();
        var (outcome, project) = await RunInProjectAsync(new InMemoryTest("upload assertions", async session =>
            {
                var reason = new InvalidOperationException("private-" + "upload-marker");
                var failure = await FailureOf(() =>
                    session.Request.PutAsync(
                        server.Url,
                        new APIRequestOptions { Body = new StreamContent(new ThrowingStream(reason)) }
                    )
                );
                Expect.That(failure).ToHaveProperty("InnerException", reason);
                Expect.That(failure).ToHaveProperty("InnerException.Message", reason.Message);
                var failures = new SoftFailures();
                SoftValueExpectation<Action> SoftAction(Action action) =>
                    new(new ValueExpectation<Action>(action, false, null), failures);
                SoftValueExpectation<object?> SoftValue(object? actual) =>
                    new(new ValueExpectation<object?>(actual, false, null), failures);

                SoftAction(() => throw new Exception("different")).ToThrow(failure);
                SoftValue(failure).ToHaveProperty("InnerException", "different");
                SoftValue(failure).Not.ToHaveProperty("InnerException.Message", reason.Message);
                SoftValue(new Exception("wrapped", failure))
                    .ToHaveProperty("InnerException.InnerException.Message", "different");
                await SoftValue(Task.FromException(failure))
                    .Rejects.ToHavePropertyAsync("InnerException.Message", "different");
                throw failures.Close()!;
            }));
        try
        {
            var error = ErrorOf(outcome, "upload assertions");
            Expect.That(error?.Code).ToBe("ASSERTION_FAILED");
            Expect.That(error?.Message).ToContain("5 soft assertions failed");
            Expect.That(error?.Message).ToContain("failed during a streamed upload");
            Expect.That(error?.Message).ToContain("InnerException.InnerException.Message");
            var artifacts = string.Join('\n', RunProject.ContentsUnder(project.Dir).Select(file => file.Content));
            var combined = outcome.Document!.ToJsonString() + artifacts;
            Expect.That(artifacts).ToContain("5 soft assertions failed");
            Expect.That(combined).Not.ToContain("private-upload-marker");
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>
    /// Partial: a .NET file opens when it is created, so the missing-file stream is replaced by a stream whose read fails with the file error,
    /// and the no-duplex refusal does not exist in .NET.
    /// </summary>
    [Fact]
    public async Task Partial_Catches_a_file_open_error_even_before_Fetch_starts_reading_the_upload()
    {
        await using var server = new RequestRecordingServer();
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var missing = new FileNotFoundException(
                    "Could not find file 'private-missing-upload.csv'.",
                    "private-missing-upload.csv"
                );
                var failed = await FailureOf(() =>
                    session.Request.PutAsync(
                        server.Url,
                        new APIRequestOptions { Body = new StreamContent(new ThrowingStream(missing)) }
                    )
                );
                Expect.That(failed.Code).ToBe("ACTION_FAILED");
                Expect.That(KindOf(failed)).ToBe(APIRequestErrorKind.Network);
                Expect.That(ReferenceEquals(failed.InnerException, missing)).ToBe(true);
                Expect.That(failed.InnerException).ToBeInstanceOf<FileNotFoundException>();
            }));
        var recorded = outcome.Document!.ToJsonString();
        Expect.That(recorded).ToContain("failed during a streamed upload");
        Expect.That(recorded).Not.ToContain("private-missing-upload.csv");
    }

    [Fact]
    public async Task Keeps_the_connection_error_when_a_streamed_upload_cannot_reach_the_server()
    {
        var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        var url = $"http://127.0.0.1:{port}/upload";
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var failed = await FailureOf(() =>
                    session.Request.PutAsync(
                        url,
                        new APIRequestOptions { Body = new StreamContent(new MemoryStream([1, 2, 3])) }
                    )
                );
                Expect.That(failed.Code).ToBe("ACTION_FAILED");
                Expect.That(KindOf(failed)).ToBe(APIRequestErrorKind.Network);
                Expect.That(failed.Message).ToContain("ECONNREFUSED");
            }));
        Expect.That(outcome.Document!.ToJsonString()).ToContain("ECONNREFUSED");
    }

    /// <summary>
    /// Partial: the port buffers the whole response inside the call until #4066, so a late upload failure fails the call itself instead of a
    /// later read of the partial response.
    /// </summary>
    [Fact]
    public async Task Partial_Keeps_a_late_upload_failure_out_of_the_report_after_response_headers_arrive()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var url = $"http://127.0.0.1:{port}/upload";
        var partialSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseServer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = new CancellationTokenSource();
        var serving = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                var stream = client.GetStream();
                var buffer = new byte[4096];
                var head = new StringBuilder();
                while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                {
                    var read = await stream.ReadAsync(buffer, stop.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return;
                    }

                    head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                await stream
                    .WriteAsync(
                        Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 100\r\nConnection: close\r\n\r\npartial"
                        ),
                        stop.Token
                    )
                    .ConfigureAwait(false);
                await stream.FlushAsync(stop.Token).ConfigureAwait(false);
                partialSent.TrySetResult();
                await releaseServer.Task.WaitAsync(stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The client closed the connection first, or the test ended.
                return;
            }
        });
        var outcome = await RunAsync(new InMemoryTest("request", async session =>
            {
                var reason = new InvalidOperationException("private-" + "late-upload-diagnostic");
                var body = new ThrowAfterGateStream(new string('x', 128 * 1024), reason);
                var pending = session.Request.PostAsync(url, new APIRequestOptions { Body = new StreamContent(body) });
                await partialSent.Task;
                body.Resume.TrySetResult();
                var failed = await FailureOf(() => pending);
                Expect.That(failed.Code).ToBe("ACTION_FAILED");
                Expect.That(KindOf(failed)).ToBe(APIRequestErrorKind.Network);
                Expect.That(failed.Message).ToContain("failed during a streamed upload");
            }));
        releaseServer.TrySetResult();
        await stop.CancelAsync();
        listener.Stop();
        await serving;
        var recorded = outcome.Document!.ToJsonString();
        Expect.That(recorded).Not.ToContain("private-late-upload-diagnostic");
    }
}

/// <summary>A stream whose first read yields <c>first</c>, and whose second waits for <see cref="Resume"/> before it throws.</summary>
internal sealed class ThrowAfterGateStream(string first, Exception reason) : Stream
{
    private int _reads;

    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The fixture reads streams asynchronously");

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_reads++ == 0)
        {
            var bytes = Encoding.UTF8.GetBytes(first);
            bytes.CopyTo(buffer);
            return bytes.Length;
        }

        await Resume.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        throw reason;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
