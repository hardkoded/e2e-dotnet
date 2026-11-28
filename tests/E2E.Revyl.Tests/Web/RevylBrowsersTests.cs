// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using static E2E.Revyl.Tests.Web.FakeRevyl;

namespace E2E.Revyl.Tests.Web;

/// <summary><c>describe('revylBrowsers()')</c> of upstream <c>web.test.ts</c>, against a scripted Revyl API.</summary>
public sealed class RevylBrowsersTests : RevylTestBase
{
    private static readonly CancellationToken None = CancellationToken.None;

    public static TheoryData<string, RevylBrowsersOptions> RefusedOptions =>
        new()
        {
            {
                "a missing app",
                new RevylBrowsersOptions { App = null!, Url = "https://staging.example.com" }
            },
            {
                "a blank app",
                new RevylBrowsersOptions { App = " ", Url = "https://staging.example.com" }
            },
            {
                "a missing url",
                new RevylBrowsersOptions { App = "app-1", Url = null! }
            },
            {
                "a url that is not http(s)",
                new RevylBrowsersOptions { App = "app-1", Url = "file:///tmp/index.html" }
            },
            {
                "a url with credentials",
                new RevylBrowsersOptions { App = "app-1", Url = "https://user:pass@staging.example.com" }
            },
            { "a viewport out of range", Options with { Viewport = new WebViewport(200, 800) } },
            { "an idle timeout under a minute", Options with { IdleTimeoutSeconds = 30 } },
        };

    [Fact]
    public void Leases_per_attempt_since_a_Revyl_session_has_one_browser_context()
    {
        var provider = Provider();

        Assert.Equal("revyl", provider.Name);
        Assert.Equal(BrowserProviderScope.Attempt, provider.Scope);
        Assert.Null(((IBrowserProvider)provider).Downloads);
    }

    [Theory]
    [MemberData(nameof(RefusedOptions))]
    public void Refuses_the_option_with_INVALID_CONFIG(string label, RevylBrowsersOptions given)
    {
        Assert.NotEmpty(label);
        var error = Assert.Throws<ConfigurationException>(() => Provider(given));
        Assert.Equal("INVALID_CONFIG", error.Code);
    }

    [Fact]
    public async Task Starts_a_session_on_the_urls_build_waits_until_it_runs_and_leases_its_single_use_CDP_URL()
    {
        var polls = 0;
        Revyl[SessionRoute] = _ =>
            Json(
                ++polls < 2
                    ? new JsonObject { ["status"] = "starting" }
                    : new JsonObject
                    {
                        ["status"] = "running",
                        ["workflow_run_id"] = "run-1",
                        ["viewer_kind"] = "whep",
                    }
            );
        var lines = new List<string>();

        var lease = await Provider(Options with { Viewport = new WebViewport(1440, 900), IdleTimeoutSeconds = 300 })
            .AcquireAsync(Request(log: lines.Add), None);

        Assert.Equal(CdpUrl, lease.CdpEndpoint);
        Assert.Null(lease.ReconnectEndpoint);
        Assert.Equal("""{"url":"https://staging.example.com/"}""", Calls[0].Body!.ToJsonString());
        Assert.True(
            JsonNode.DeepEquals(
                new JsonObject
                {
                    ["platform"] = "web",
                    ["app_id"] = "app-1",
                    ["build_id"] = "build-1",
                    ["session_id"] = lease.Id,
                    ["idle_timeout_seconds"] = 300,
                    ["web"] = new JsonObject
                    {
                        ["viewport"] = new JsonObject { ["width"] = 1440, ["height"] = 900 },
                    },
                },
                Calls[1].Body
            )
        );
        Assert.Equal("POST /api/v1/execution/device-proxy/run-1/cdp", Paths[^1]);
        Assert.All(Calls, call =>
        {
            Assert.StartsWith("https://backend.revyl.ai/", call.Url, StringComparison.Ordinal);
            Assert.Equal("Bearer revyl-key", call.Authorization);
            Assert.Matches(@"^e2e-revyl/\d+\.\d+\.\d+", call.UserAgent);
        });
        Assert.Equal([$"session {lease.Id}, watch at https://app.revyl.ai/sessions/{lease.Id}"], lines);
        Assert.Empty(Stops);
    }

    [Fact]
    public async Task Leaves_the_viewport_to_Revyl_when_it_is_not_set_and_stops_idle_sessions_after_600_s()
    {
        await Provider().AcquireAsync(Request(), None);

        Assert.Null(Calls[1].Body!["web"]);
        Assert.Equal(600, Calls[1].Body!["idle_timeout_seconds"]!.GetValue<int>());
    }

    [Fact]
    public async Task Calls_REVYL_API_URL_when_set_and_logs_no_viewer_link_for_it()
    {
        var lines = new List<string>();
        var env = new Dictionary<string, string?>(Env) { ["REVYL_API_URL"] = "https://backend-staging.revyl.ai/" };

        var lease = await Provider().AcquireAsync(Request(env, log: lines.Add), None);

        Assert.All(Calls, call =>
            Assert.StartsWith("https://backend-staging.revyl.ai/api/", call.Url, StringComparison.Ordinal)
        );
        Assert.Equal([$"session {lease.Id}"], lines);
    }

    [Fact]
    public async Task Fails_without_REVYL_API_KEY_before_calling_Revyl()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider().AcquireAsync(Request(new Dictionary<string, string?>()), None)
        );

        Assert.Contains("REVYL_API_KEY is not set", error.Message, StringComparison.Ordinal);
        Assert.Empty(Calls);
    }

    [Fact]
    public async Task Stops_a_session_that_ended_before_it_was_ready_and_keeps_the_reason()
    {
        Revyl[SessionRoute] = _ =>
            Json(
                new JsonObject
                {
                    ["status"] = "failed",
                    ["error_message"] = "Couldn't open staging.example.com: the site returned 404.",
                }
            );

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider().AcquireAsync(Request(), None)
        );

        Assert.Matches(new Regex(@"did not start \(stopped\)"), failed.Message);
        Assert.Contains("the site returned 404", failed.InnerException!.Message, StringComparison.Ordinal);
        Assert.Single(Stops);
        Assert.Contains(SessionIdOf(Calls[1]), Stops[0].Url, StringComparison.Ordinal);
        Assert.Empty(Markers);
    }

    [Fact]
    public async Task Stops_the_session_when_Revyl_refuses_to_mint_a_CDP_URL()
    {
        Revyl[CdpRoute] = _ =>
            Json(
                new JsonObject
                {
                    ["detail"] = "CDP is not available on this worker",
                    ["code"] = "not_available_on_platform",
                },
                400
            );

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider().AcquireAsync(Request(), None)
        );

        Assert.Contains(
            "answered 400: CDP is not available on this worker",
            failed.InnerException!.Message,
            StringComparison.Ordinal
        );
        Assert.Single(Stops);
    }

    [Fact]
    public async Task Stops_a_session_that_became_ready_after_the_attempt_was_cancelled()
    {
        using var abort = new CancellationTokenSource();
        var minted = Revyl[CdpRoute];
        Revyl[CdpRoute] = call =>
        {
            abort.Cancel();
            return minted(call);
        };

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Provider().AcquireAsync(Request(), abort.Token)
        );

        Assert.Matches(@"did not start \(stopped\)", failed.Message);
        Assert.Single(Stops);
    }

    [Fact]
    public async Task Says_so_when_stopping_a_failed_start_fails_too_and_leaves_the_session_to_the_sweep()
    {
        var provider = Provider();
        Revyl[CdpRoute] = _ => Json(new JsonObject { ["detail"] = "nope" }, 400);
        Revyl[StopRoute] = _ => Json(new JsonObject { ["detail"] = "down" }, 500);

        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.AcquireAsync(Request(), None));

        Assert.Matches(@"stopping it failed, so the run's sweep or Revyl's 600 s idle timeout ends it", failed.Message);
        var sessionId = SessionIdOf(Calls[1]);
        Assert.Equal([sessionId], Markers);

        Revyl[StopRoute] = _ => Json(new JsonObject { ["ok"] = true });
        Assert.Equal([sessionId], await provider.SweepAsync(Context(), None));
    }

    [Fact]
    public async Task Starts_no_session_it_cannot_record_for_the_sweep()
    {
        // A file where the run's marker directory goes, so no marker can be written.
        var root = Path.Combine(Path.GetTempPath(), "e2e-revyl");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, RunId), "");

        try
        {
            await Assert.ThrowsAnyAsync<IOException>(() => Provider().AcquireAsync(Request(), None));
            Assert.DoesNotContain("POST /api/v1/execution/start_device", Paths);
        }
        finally
        {
            File.Delete(Path.Combine(root, RunId));
        }
    }

    [Fact]
    public async Task Keeps_a_marker_for_each_session_until_it_is_stopped()
    {
        var provider = Provider();

        var lease = await provider.AcquireAsync(Request(), None);
        Assert.Equal([lease.Id], Markers);
        await provider.ReleaseAsync(lease, Context(), None);

        Assert.Empty(Markers);
    }

    [Fact]
    public async Task Keeps_the_marker_of_a_session_whose_release_failed_to_stop_it_so_the_sweep_stops_it()
    {
        var provider = Provider();
        var lease = await provider.AcquireAsync(Request(), None);
        Revyl[StopRoute] = _ => Json(new JsonObject { ["detail"] = "internal" }, 500);

        var failed = await Assert.ThrowsAsync<RevylHttpException>(() => provider.ReleaseAsync(lease, Context(), None));
        Assert.Contains("answered 500: internal", failed.Message, StringComparison.Ordinal);
        Assert.Equal([lease.Id], Markers);

        Revyl[StopRoute] = _ => Json(new JsonObject { ["ok"] = true });
        Assert.Equal([lease.Id], await provider.SweepAsync(Context(), None));
        Assert.Empty(Markers);
    }

    [Fact]
    public async Task Mints_the_CDP_URL_again_after_a_gateway_error_before_the_session_is_given_up()
    {
        var answers = 0;
        var minted = Revyl[CdpRoute];
        Revyl[CdpRoute] = call => ++answers == 1 ? Text("<html>bad gateway</html>", 502) : minted(call);

        var lease = await Provider().AcquireAsync(Request(), None);

        Assert.Equal(CdpUrl, lease.CdpEndpoint);
        Assert.Equal(2, answers);
        Assert.Empty(Stops);
    }

    [Fact]
    public async Task Stops_the_session_on_release_and_counts_one_Revyl_already_ended_as_stopped()
    {
        var provider = Provider();

        await provider.ReleaseAsync(Lease("session-1"), Context(), None);
        Revyl[StopRoute] = _ => Json(new JsonObject { ["detail"] = "Session already ended" }, 409);
        await provider.ReleaseAsync(Lease("session-2"), Context(), None);

        Assert.Equal(
            [
                "POST /api/v1/execution/device/sessions/session-1/stop",
                "POST /api/v1/execution/device/sessions/session-2/stop",
            ],
            Paths
        );
    }

    [Fact]
    public async Task Records_with_the_sessions_own_recording_which_it_saves_once_the_session_stops()
    {
        var timelines = 0;
        var timeline = "GET /api/v1/reports-v3/reports/by-session/session-1/video-timeline";
        Revyl[timeline] = _ =>
            Json(
                ++timelines < 2
                    ? new JsonObject { ["recording_status"] = "pending", ["video_url"] = null }
                    : new JsonObject
                    {
                        ["recording_status"] = "ready",
                        ["video_url"] = "https://videos.example.com/session-1.mp4?X-Amz-Signature=s",
                    }
            );
        byte[] bytes = [0, 0, 0, 24, 102, 116, 121, 112];
        Revyl["GET /session-1.mp4"] = _ => new HttpResponseMessage { Content = new ByteArrayContent(bytes) };
        using var dir = new TempDirectory();

        var recording = await Provider().RecordAsync(Lease("session-1"), RecordContext(), None);
        Assert.NotNull(recording);
        Assert.Equal(DateTimeOffset.Parse("2026-11-21T23:44:44.536193+00:00"), recording.StartedAt);
        Assert.Empty(Stops);
        var result = await recording.StopAsync(new ProviderRecordingStopContext { Dir = dir.Path }, None);

        Assert.Equal("recording.mp4", result.File);
        Assert.Equal(["/api/v1/execution/device/sessions/session-1/stop"], Stops.Select(call => call.Path));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(Path.Combine(dir.Path, "recording.mp4")));
        var order = Paths;
        Assert.True(
            order.ToList().IndexOf("POST /api/v1/execution/device/sessions/session-1/stop")
                < order.ToList().IndexOf(timeline)
        );
        Assert.Equal(2, timelines);
        Assert.Null(
            Calls
                .First(call => call.Url.StartsWith("https://videos.example.com/", StringComparison.Ordinal))
                .Authorization
        );
    }

    [Fact]
    public async Task Fails_a_recording_Revyl_did_not_keep()
    {
        Revyl["GET /api/v1/reports-v3/reports/by-session/session-1/video-timeline"] = _ =>
            Json(new JsonObject { ["recording_status"] = "unavailable", ["video_url"] = null });
        var recording = await Provider().RecordAsync(Lease("session-1"), RecordContext(), None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recording!.StopAsync(new ProviderRecordingStopContext { Dir = Path.GetTempPath() }, None)
        );

        Assert.Equal("Revyl kept no recording of session session-1 (unavailable)", error.Message);
    }

    [Fact]
    public async Task Stops_again_after_a_gateway_error_since_a_stop_is_idempotent()
    {
        var answers = 0;
        Revyl[StopRoute] = _ =>
            ++answers == 1 ? Text("<html>bad gateway</html>", 502) : Json(new JsonObject { ["ok"] = true });

        await Provider().ReleaseAsync(Lease("session-1"), Context(), None);

        Assert.Equal(2, Stops.Count);
    }

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("revyl-recording-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
