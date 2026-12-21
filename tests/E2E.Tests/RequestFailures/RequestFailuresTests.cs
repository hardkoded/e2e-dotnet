// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.RequestFetchOptions;

namespace E2E.Tests.RequestFailures;

/// <summary>
/// Upstream: <c>packages/e2e/tests/integration/request-failures.test.ts</c>: request failures as callers catch them.
/// Not ported: "preserves arbitrary abort reasons by identity behind a non-enumerable getter" and "keeps abort reasons out of assertion
/// messages, wrapped errors, terminal output and serialized artifacts". A <see cref="CancellationToken"/> carries no reason, so an abort has
/// none to preserve or to keep private.
/// </summary>
public sealed class RequestFailuresTests
{
    private const string WrongDigest = "sha256-AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    /// <summary>
    /// Partial: the upload that fails with a private error named "unexpected redirect" is a <see cref="StreamContent"/> over a stream that
    /// throws, and the redirected upload is a stream that yields one chunk.
    /// </summary>
    [Fact]
    public async Task Partial_refuses_only_Fetch_redirect_statuses_and_rejects_before_checking_a_stalled_redirect_body()
    {
        await using var server = new RequestRecordingServer(request =>
        {
            var status = int.Parse(request.Target[1..], CultureInfo.InvariantCulture);
            return status == 200
                ? RequestRecordingServer.Response.Ok()
                : new RequestRecordingServer.Response(status, "Redirect", [("location", "/followed")], []);
        });
        await using var stalled = new SilentServer(redirectOnData: true);
        var project = RunProject.CreateProject();
        try
        {
            var config = new JsonObject { ["targets"] = new JsonArray(new JsonObject { ["name"] = "api" }) };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config.ToJsonString(),
                    Tests = [new InMemoryTest("request", async session =>
                        {
                            var options = new APIRequestOptions
                            {
                                Redirect = RequestRedirect.Error,
                                Timeout = TimeSpan.FromMilliseconds(2000),
                            };
                            foreach (var status in new[] { 301, 302, 303, 307, 308 })
                            {
                                var failed = await Failure(() =>
                                    session.Request.GetAsync($"{server.Url}/{status}", options)
                                );
                                Expect.That(failed.Code).ToBe("ACTION_FAILED");
                                Expect.That(failed.Kind).ToBe(APIRequestErrorKind.Redirect);
                            }

                            foreach (var status in new[] { 300, 304 })
                            {
                                var response = await session.Request.GetAsync($"{server.Url}/{status}", options);
                                Expect.That(response.Status).ToBe(status);
                            }

                            var checkedOptions = new APIRequestOptions
                            {
                                Redirect = RequestRedirect.Error,
                                Timeout = TimeSpan.FromMilliseconds(2000),
                                Integrity = WrongDigest,
                            };
                            var stalledFailure = await Failure(() =>
                                session.Request.GetAsync(stalled.Url, checkedOptions)
                            );
                            Expect.That(stalledFailure.Kind).ToBe(APIRequestErrorKind.Redirect);
                            var upload = await Failure(() =>
                                session.Request.PostAsync(
                                    $"{server.Url}/307",
                                    new APIRequestOptions
                                    {
                                        Redirect = RequestRedirect.Error,
                                        Timeout = TimeSpan.FromMilliseconds(2000),
                                        Integrity = WrongDigest,
                                        Body = new StreamContent(new MemoryStream([1])),
                                    }
                                )
                            );
                            Expect.That(upload.Kind).ToBe(APIRequestErrorKind.Redirect);
                            var reason = new InvalidOperationException("unexpected redirect");
                            var broken = await Failure(() =>
                                session.Request.PostAsync(
                                    $"{server.Url}/200",
                                    new APIRequestOptions
                                    {
                                        Redirect = RequestRedirect.Error,
                                        Integrity = WrongDigest,
                                        Body = new StreamContent(new ThrowingStream(reason)),
                                    }
                                )
                            );
                            Expect.That(broken.Kind).ToBe(APIRequestErrorKind.Network);
                            Expect.That(ReferenceEquals(broken.InnerException, reason)).ToBe(true);
                        })],
                }
            );
            Expect.That(RunProject.ResultByTitle(outcome, "request").Attempts[0].Error).ToBeNull();
        }
        finally
        {
            project.Cleanup();
        }

        Expect.That(server.Requests.Select(request => request.Target).ToArray()).Not.ToContain("/followed");
    }

    private static async Task<APIRequestError> Failure(Func<Task> call)
    {
        try
        {
            await call();
        }
        catch (APIRequestError error)
        {
            return error;
        }

        throw new InvalidOperationException("The call was expected to fail.");
    }
}
