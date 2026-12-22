// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.RequestFetchOptions;

namespace E2E.Tests.RequestFailures;

/// <summary>
/// Upstream: <c>packages/e2e/tests/integration/request-failures.test.ts</c>: request failures as callers catch them.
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

    /// <summary>
    /// Partial: a .NET reason is an <see cref="Exception"/> (the type of <see cref="Exception.InnerException"/>), so null, bool, number, string
    /// and plain object reasons have no counterpart. The read-only getter is hidden the way upstream's non-enumerable <c>cause</c> is: failure
    /// text and serialized reports skip it.
    /// </summary>
    [Fact]
    public async Task Partial_Preserves_abort_reasons_by_identity_behind_a_read_only_getter()
    {
        await using var server = new RequestRecordingServer();
        var markers = new[] { "reason-1", "reason-2", "reason-3", "reason-4" };
        var reasons = new Exception[]
        {
            new InvalidOperationException(markers[0]),
            new TimeoutException(markers[1]),
            new OperationCanceledException(markers[2]),
            new InvalidOperationException(markers[3]),
        };
        var project = RunProject.CreateProject();
        JsonObject? document = null;
        try
        {
            var config = new JsonObject { ["targets"] = new JsonArray(new JsonObject { ["name"] = "api" }) };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = config.ToJsonString(),
                    Tests = [new InMemoryTest("abort reasons", async session =>
                        {
                            foreach (var reason in reasons)
                            {
                                using var signal = CancellationSignal.Aborted(reason);
                                var failure = await Failure(() =>
                                    session.Request.GetAsync(server.Url, null, signal.Token)
                                );
                                Expect.That(failure.Kind).ToBe(APIRequestErrorKind.Aborted);
                                Expect.That(ReferenceEquals(failure.InnerException, reason)).ToBe(true);
                                Expect.That(ErrorSerializer.MessageWithCauses(failure)).ToBe(failure.Message);
                                Expect.That(ErrorSerializer.Serialize(failure).Message).ToBe(failure.Message);
                            }

                            using var empty = CancellationSignal.Aborted();
                            var noReason = await Failure(() => session.Request.GetAsync(server.Url, null, empty.Token));
                            Expect.That(noReason.Kind).ToBe(APIRequestErrorKind.Aborted);
                            Expect.That(noReason.InnerException).ToBeNull();
                        })],
                }
            );
            Expect.That(RunProject.ResultByTitle(outcome, "abort reasons").Attempts[0].Error).ToBeNull();
            document = outcome.Document;
        }
        finally
        {
            project.Cleanup();
        }

        Expect.That(server.Requests).ToHaveLength(0);
        var recorded = document!.ToJsonString();
        Expect.That(recorded).ToContain("was aborted by its signal");
        foreach (var marker in markers)
        {
            Expect.That(ContainsMarker(recorded, marker)).ToBe(false);
        }
    }

    /// <summary>
    /// Partial: .NET has no CLI terminal output in this in-memory run, and the aborted clone read needs the caller cause on body reads (#4136).
    /// The source line of the test that failed is not located outside the fixture project.
    /// </summary>
    [Fact]
    public async Task Partial_Keeps_abort_reasons_out_of_assertion_messages_wrapped_errors_terminal_output_and_serialized_artifacts()
    {
        await using var silent = new SilentServer();
        var marker = "private-" + "abort-marker";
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
                    Tests = [new InMemoryTest("abort assertions", async session =>
                        {
                            var reason = new InvalidOperationException(
                                marker,
                                new InvalidOperationException("nested " + marker)
                            );
                            using var signal = new CancellationSignal();
                            var pending = session.Request.GetAsync($"{silent.Url}/waiting", null, signal.Token);
                            var cancelling = Task.Run(async () =>
                            {
                                await Task.Delay(100);
                                signal.Cancel(reason);
                            });
                            var failure = await Failure(() => pending);
                            await cancelling;
                            Expect.That(failure.Kind).ToBe(APIRequestErrorKind.Aborted);
                            Expect.That(ReferenceEquals(failure.InnerException, reason)).ToBe(true);
                            Expect.That(failure).ToHaveProperty("InnerException.Message", marker);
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
                        }), new InMemoryTest("wrapped abort", async session =>
                        {
                            using var aborted = CancellationSignal.Aborted(new InvalidOperationException(marker));
                            var cause = await Failure(() =>
                                session.Request.GetAsync($"{silent.Url}/wrapped", null, aborted.Token)
                            );
                            throw new InvalidOperationException("order failed", cause);
                        }), new InMemoryTest("earlier failure as reason", async session =>
                        {
                            using var first = CancellationSignal.Aborted(new InvalidOperationException(marker));
                            var earlier = await Failure(() =>
                                session.Request.GetAsync($"{silent.Url}/first", null, first.Token)
                            );
                            using var second = CancellationSignal.Aborted(earlier);
                            await session.Request.GetAsync($"{silent.Url}/second", null, second.Token);
                        })],
                }
            );

            var assertions = RunProject.ResultByTitle(outcome, "abort assertions").Attempts[^1].Error;
            Expect.That(assertions?.Code).ToBe("ASSERTION_FAILED");
            Expect.That(assertions?.Message).ToContain("5 soft assertions failed");
            Expect.That(assertions?.Message).ToContain("was aborted by its signal");
            Expect.That(assertions?.Message).ToContain("InnerException.InnerException.Message");
            var wrapped = RunProject.ResultByTitle(outcome, "wrapped abort").Attempts[^1].Error;
            Expect.That(wrapped?.Message).ToBe($"order failed: GET {silent.Url}/wrapped was aborted by its signal");
            var second = RunProject.ResultByTitle(outcome, "earlier failure as reason").Attempts[^1];
            var expectedMessage = $"GET {silent.Url}/second was aborted by its signal";
            Expect.That(second.Error?.Code).ToBe("ACTION_FAILED");
            Expect.That(second.Error?.Message).ToBe(expectedMessage);
            var secondStep = second.Steps[^1];
            Expect.That(secondStep.Api).ToBe("request.get");
            Expect.That(secondStep.Status).ToBe(E2E.Reports.StepStatus.Failed);
            Expect.That(secondStep.Error?.Code).ToBe("ACTION_FAILED");
            Expect.That(secondStep.Error?.Message).ToBe(expectedMessage);
            var recorded = outcome.Document!.ToJsonString();
            Expect.That(recorded).ToContain("was aborted by its signal");
            var artifacts = string.Join('\n', RunProject.ContentsUnder(project.Dir).Select(file => file.Content));
            var combined = recorded + assertions?.Message + wrapped?.Message + artifacts;
            Expect.That(artifacts).ToContain("5 soft assertions failed");
            Expect.That(ContainsMarker(combined, marker)).ToBe(false);
        }
        finally
        {
            project.Cleanup();
        }
    }

    /// <summary>An embedded artifact may start at any of the three base64 byte offsets (upstream's <c>containsMarker</c>).</summary>
    private static bool ContainsMarker(string text, string marker) =>
        text.Contains(marker, StringComparison.Ordinal)
        || Enumerable
            .Range(0, 3)
            .Any(offset =>
                text.Contains(
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(new string('x', offset) + marker))[4..^4],
                    StringComparison.Ordinal
                )
            );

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
