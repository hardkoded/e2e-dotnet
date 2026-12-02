// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile;

namespace E2E.TestMu.Mobile.Tests.Recording;

/// <summary>
/// Ports <c>describe('testmu().record()')</c> of <c>packages/testmu/tests/unit/recording.test.ts</c>: the session <c>RecordAsync</c>
/// finds by build and name, the start time it takes from it, the video it links, the endpoint override, and the failures it names
/// without leaking credentials or signed URLs, against a fake TestMu AI sessions API.
/// </summary>
public sealed class TestmuRecordTests
{
    private const string Video =
        "https://videos.example.com/orgId-1/T2/video/video.mp4?X-Amz-Signature=secret-signature";

    private const string Api = FakeSessionsApi.Api;

    private static readonly TestMuDevicesOptions Options = new()
    {
        Device = "Galaxy S22 Ultra 5G",
        OsVersion = "14",
        App = "lt://APP1",
    };

    private static readonly Dictionary<string, string?> Env = new()
    {
        ["LT_USERNAME"] = "ada",
        ["LT_ACCESS_KEY"] = "lt-key",
    };

    private static readonly string Auth = $"Basic {Convert.ToBase64String("ada:lt-key"u8.ToArray())}";

    private readonly FakeSessionsApi _api = new();

    public TestmuRecordTests()
    {
        _api.Sessions =
        [
            Session("T4", "e2e-run-1-android-2", "grace", "2026-10-02T09:59:00Z"),
            Session("T3", "e2e-run-1-android-1", "ada", "2026-10-02T09:58:05Z"),
            Session("T2", "e2e-run-1-android-2", "ada", "2026-10-02T09:58:07Z"),
            Session("T1", "e2e-run-1-android-2", "ada", "2026-10-01T08:00:00Z"),
        ];
        _api.Details = new Dictionary<string, JsonObject>
        {
            ["T2"] = new()
            {
                ["test_id"] = "T2",
                ["name"] = "e2e-run-1-android-2",
                ["video_url"] = Video,
            },
            ["T1"] = new() { ["test_id"] = "T1", ["video_url"] = "https://videos.example.com/old.mp4" },
        };
    }

    private static JsonObject Session(string id, string name, string username, string? start) =>
        new()
        {
            ["test_id"] = id,
            ["name"] = name,
            ["build_name"] = "run-1",
            ["username"] = username,
            ["start_timestamp"] = start,
        };

    private static DeviceLease Lease(string? build = "run-1", string? sessionName = "e2e-run-1-android-2") =>
        new()
        {
            Id = "lease-1",
            Client = new JsonObject
            {
                ["stateDir"] = "/work/.e2e/testmu/run-1",
                ["tenant"] = "testmu",
                ["runId"] = "run-1",
                ["leaseId"] = "lease-1",
                ["providerBuild"] = build,
                ["providerSessionName"] = sessionName,
            },
        };

    private static ProviderRecordContext Context(IReadOnlyDictionary<string, string?>? env = null) =>
        new()
        {
            RunId = "run-1",
            TargetName = "android",
            AttemptId = "attempt-1",
            Env = env ?? Env,
        };

    private static IReadOnlyDictionary<string, string?> WithEnv(string name, string value) =>
        new Dictionary<string, string?>(Env) { [name] = value };

    private async Task<ProviderRecording> Record(
        DeviceLease? lease = null,
        ProviderRecordContext? context = null,
        CancellationToken cancellationToken = default
    ) =>
        (
            await new TestMuDevices(Options, _ => new FakeLeases(), new FakePlugin(), _api.Client()).RecordAsync(
                lease ?? Lease(),
                context ?? Context(),
                cancellationToken
            )
        )!;

    private static Task<ProviderRecordingResult> StopAsync(
        ProviderRecording recording,
        CancellationToken cancellationToken = default
    ) =>
        recording.StopAsync(
            new ProviderRecordingStopContext { Dir = Path.Combine(Path.GetTempPath(), "video") },
            cancellationToken
        );

    private IEnumerable<string> Urls() => _api.Calls.Select(call => call.Url.AbsoluteUri);

    [Fact]
    public async Task Starts_at_the_newest_sessions_start_time_found_by_the_slots_name_in_the_leases_build_among_the_users_own_and_links_its_video_when_it_stops()
    {
        var recording = await Record();

        Assert.Equal(
            DateTimeOffset.Parse("2026-10-02T09:58:07.000Z", CultureInfo.InvariantCulture),
            recording.StartedAt
        );
        Assert.Equal([$"{Api}/sessions?build=run-1&username=ada&limit=50&offset=0"], Urls());
        var result = await StopAsync(recording);
        Assert.Equal((Video, "video/mp4"), (result.Url, result.MediaType));
        Assert.Equal([$"{Api}/sessions?build=run-1&username=ada&limit=50&offset=0", $"{Api}/sessions/T2"], Urls());
        Assert.Equal([Auth, Auth], _api.Calls.Select(call => call.Authorization));
    }

    [Theory]
    [InlineData("2026-10-02T09:58:07.25+05:30", "2026-10-02T04:28:07.250Z")]
    [InlineData("2026-10-02 09:58:07", "2026-10-02T09:58:07.000Z")]
    public async Task Reads_the_start_time_with_its_zone_a_time_without_a_zone_as_UTC(string start, string iso)
    {
        _api.Sessions[2]["start_timestamp"] = start;

        Assert.Equal(DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture), (await Record()).StartedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("yesterday")]
    [InlineData("2026-13-45T99:00:00Z")]
    public async Task Falls_back_to_the_moment_it_is_called_without_a_usable_start_time(string? start)
    {
        _api.Sessions[2]["start_timestamp"] = start;
        var before = DateTimeOffset.UtcNow;

        var recording = await Record();

        Assert.InRange(recording.StartedAt, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Falls_back_to_the_moment_it_is_called_when_the_session_has_no_start_time_at_all()
    {
        _api.Sessions[2].Remove("start_timestamp");
        var before = DateTimeOffset.UtcNow;

        var recording = await Record();

        Assert.InRange(recording.StartedAt, before, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Reads_the_lease_after_a_round_trip_through_JSON_as_the_worker_gets_it()
    {
        var lease = Lease();
        var traveled = new DeviceLease
        {
            Id = lease.Id,
            Client = JsonNode.Parse(lease.Client!.ToJsonString())!.AsObject(),
        };

        var recording = await Record(traveled);

        Assert.Equal(Video, (await StopAsync(recording)).Url);
    }

    [Fact]
    public async Task Pages_through_a_build_holding_more_sessions_than_one_page()
    {
        _api.Sessions =
        [
            .. Enumerable.Range(0, 50).Select(index => Session($"X{index}", $"other-{index}", "ada", null)),
            .. _api.Sessions,
        ];

        Assert.Equal(Video, (await StopAsync(await Record())).Url);
        Assert.Equal(
            ["0", "50", null],
            _api.Calls.Select(call => System.Web.HttpUtility.ParseQueryString(call.Url.Query)["offset"])
        );
    }

    [Fact]
    public async Task Asks_the_API_TESTMU_API_ENDPOINT_names()
    {
        var recording = await Record(
            context: Context(
                WithEnv("TESTMU_API_ENDPOINT", "https://stage-mobile-api.lambdatest.com/mobile-automation/api/v1/")
            )
        );

        // The fake answers on its own base path, so the lookup reaches no session on the stage host: the URLs are the assertion.
        Assert.Equal(
            [
                "https://stage-mobile-api.lambdatest.com/mobile-automation/api/v1/sessions?build=run-1&username=ada&limit=50&offset=0",
            ],
            Urls()
        );
        Assert.Equal(Video, (await StopAsync(recording)).Url);
        Assert.Equal(
            "https://stage-mobile-api.lambdatest.com/mobile-automation/api/v1/sessions/T2",
            _api.Calls[^1].Url.AbsoluteUri
        );
    }

    [Fact]
    public async Task Fails_to_start_naming_the_build_and_the_session_when_the_build_has_no_session_by_that_name()
    {
        _api.Sessions = [.. _api.Sessions.Where(row => (string?)row["name"] != "e2e-run-1-android-2")];

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Record());

        Assert.Equal("TestMu AI has no session named \"e2e-run-1-android-2\" in build \"run-1\"", error.Message);
    }

    [Fact]
    public async Task Names_the_session_when_its_details_carry_no_video_URL()
    {
        _api.Details["T2"] = new JsonObject { ["test_id"] = "T2", ["video_url"] = "not a url" };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await StopAsync(await Record()));
        Assert.Equal(
            "TestMu AI session T2 (\"e2e-run-1-android-2\", build \"run-1\") reports no video URL",
            error.Message
        );

        _api.Details["T2"].Remove("video_url");
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(async () => await StopAsync(await Record()));
        Assert.Contains("reports no video URL", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_an_HTTP_failure_with_its_status_and_message_never_the_credentials_or_the_request_URL()
    {
        _api.Override = () =>
            FakeSessionsApi.Json(
                new JsonObject { ["status"] = "fail", ["message"] = "Unauthorized" },
                HttpStatusCode.Unauthorized
            );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Record());

        Assert.Equal("TestMu AI session lookup for build \"run-1\" failed: HTTP 401 (Unauthorized)", error.Message);
        Assert.DoesNotContain("lt-key", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_the_session_when_its_details_request_fails()
    {
        _api.Details = [];

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () => await StopAsync(await Record()));

        Assert.Equal(
            "TestMu AI session T2 (\"e2e-run-1-android-2\", build \"run-1\") details failed: HTTP 404 (Not found)",
            error.Message
        );
    }

    [Fact]
    public async Task Reports_a_response_that_is_not_JSON_or_not_a_session_list()
    {
        _api.Override = () =>
            new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("<html>Bad gateway</html>"),
            };
        var notJson = await Assert.ThrowsAsync<InvalidOperationException>(() => Record());
        Assert.Equal("TestMu AI session lookup for build \"run-1\" failed: HTTP 502, not JSON", notJson.Message);

        _api.Override = () =>
            FakeSessionsApi.Json(
                new JsonObject
                {
                    ["status"] = "success",
                    ["data"] = new JsonObject { ["sessions"] = new JsonArray() },
                }
            );
        var notList = await Assert.ThrowsAsync<InvalidOperationException>(() => Record());
        Assert.Equal(
            "TestMu AI session lookup for build \"run-1\" failed: no session list in the response",
            notList.Message
        );
    }

    [Fact]
    public async Task Gives_up_on_a_request_TestMu_AI_does_not_answer_within_15_seconds()
    {
        _api.Hang = true;

        var error = await Assert.ThrowsAsync<TimeoutException>(() => Record());

        Assert.Equal("TestMu AI session lookup for build \"run-1\" got no answer within 15 s", error.Message);
    }

    [Fact]
    public async Task Stops_asking_once_the_attempt_or_the_stop_is_cancelled()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var lookup = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Record(cancellationToken: cancelled.Token)
        );
        Assert.Equal("TestMu AI session lookup for build \"run-1\" cancelled", lookup.Message);

        var recording = await Record();
        var details = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            StopAsync(recording, cancelled.Token)
        );
        Assert.Equal(
            "TestMu AI session T2 (\"e2e-run-1-android-2\", build \"run-1\") details cancelled",
            details.Message
        );
    }

    [Fact]
    public async Task Refuses_to_start_for_a_lease_without_a_build_and_a_session_name()
    {
        var lease = new DeviceLease
        {
            Id = "other",
            Client = new JsonObject { ["stateDir"] = "/tmp/x", ["providerBuild"] = "run-1" },
        };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Record(lease));

        Assert.Equal("lease other carries no TestMu AI build and session name to find its recording by", error.Message);
    }

    [Fact]
    public async Task Refuses_to_start_without_credentials_or_with_an_endpoint_that_is_not_a_URL()
    {
        var credentials = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Record(context: Context(new Dictionary<string, string?>()))
        );
        Assert.Contains("LT_USERNAME and LT_ACCESS_KEY are not set", credentials.Message, StringComparison.Ordinal);

        var endpoint = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Record(context: Context(WithEnv("TESTMU_API_ENDPOINT", "mobile-api")))
        );
        Assert.Equal("TESTMU_API_ENDPOINT is not an http(s) URL", endpoint.Message);
        Assert.Empty(_api.Calls);
    }

    [Theory]
    [InlineData("https://ada:lt-key@mobile-api.lambdatest.com/mobile-automation/api/v1")]
    [InlineData("https://lt-key@mobile-api.lambdatest.com")]
    public async Task Refuses_an_endpoint_carrying_credentials_without_repeating_them(string endpoint)
    {
        var error = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Record(context: Context(WithEnv("TESTMU_API_ENDPOINT", endpoint)))
        );

        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Equal(
            "TESTMU_API_ENDPOINT must not carry a username or password; set LT_USERNAME and LT_ACCESS_KEY instead",
            error.Message
        );
        Assert.DoesNotContain("lt-key", error.ToString(), StringComparison.Ordinal);
        Assert.Empty(_api.Calls);
    }
}
