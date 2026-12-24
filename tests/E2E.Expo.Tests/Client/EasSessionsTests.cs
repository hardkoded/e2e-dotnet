// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Mobile;

namespace E2E.Expo.Tests.Client;

/// <summary>
/// <c>EasSessions</c> against Expo answers that are JSON but not the shape the sessions API documents: each fails with an
/// <c>Expo:</c> error naming the operation, never a <see cref="NullReferenceException"/> or a session state built from wrong types.
/// Ports <c>describe('easSessions()')</c> of <c>packages/eas/tests/unit/client.test.ts</c> (blob <c>b170551</c>, e2e-inc/e2e <c>79e2e13</c>).
/// </summary>
public sealed class EasSessionsTests
{
    private static readonly EasSessionParams Params = new()
    {
        AppId = "p1",
        Platform = MobilePlatform.Ios,
        Name = "e2e ios 1 of 1",
        Tags = [],
    };

    /// <summary>A client whose every request is answered with <paramref name="body"/> as JSON.</summary>
    internal static EasSessions Answering(string body, int status = 200) =>
        new(new ExpoCredentials("expo-test", null), new HttpClient(new Answer(body, (HttpStatusCode)status)));

    [Fact]
    public async Task NamesAnAnswerThatIsNotAGraphQlObjectAsOneWithoutData()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering("null").StateAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: HTTP 200, no data", error.Message);
    }

    [Fact]
    public async Task FallsBackToTheStatusForAGraphQlErrorThatIsNotAnObject()
    {
        var error = await Assert.ThrowsAsync<EasException>(() =>
            Answering("""{ "errors": [null], "data": null }""").StateAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: HTTP 200", error.Message);
    }

    [Fact]
    public async Task RejectsACreatedSessionWithoutItsApp()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering("""{ "data": { "deviceRunSession": { "createDeviceRunSession": { "id": "s1" } } } }""")
                .CreateAsync(Params, CancellationToken.None)
        );
        Assert.Equal("Expo: unexpected response to createDeviceRunSession", error.Message);
    }

    [Fact]
    public async Task RejectsASessionStateWithNoSessionOrADaemonAddressThatIsNotAString()
    {
        var none = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering("""{ "data": { "deviceRunSessions": { "byId": null } } }""")
                .StateAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: unexpected response to deviceRunSessions.byId", none.Message);
        var number = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering(
                    """
                    { "data": { "deviceRunSessions": { "byId": {
                      "status": "IN_PROGRESS",
                      "turtleJobRun": { "status": "IN_PROGRESS" },
                      "remoteConfig": { "agentDeviceRemoteSessionUrl": 42, "agentDeviceRemoteSessionToken": "daemon-token" }
                    } } } }
                    """
                )
                .StateAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: unexpected response to deviceRunSessions.byId", number.Message);
    }

    [Fact]
    public async Task ReadsADaemonAddressGraphQlAnswersAsNullAsNotReadyYet()
    {
        var state = await Answering(
                """
                { "data": { "deviceRunSessions": { "byId": {
                  "status": "IN_PROGRESS",
                  "turtleJobRun": { "status": "IN_PROGRESS" },
                  "remoteConfig": { "agentDeviceRemoteSessionUrl": null, "agentDeviceRemoteSessionToken": null }
                } } } }
                """
            )
            .StateAsync("s1", CancellationToken.None);
        Assert.Equal(new EasSessionState(EasPhase.Starting), state);
    }

    [Fact]
    public async Task RejectsAStopAnswerWithoutTheStoppedSession()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering("""{ "data": { "deviceRunSession": {} } }""").StopAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: unexpected response to ensureDeviceRunSessionStopped", error.Message);
    }

    [Fact]
    public async Task RejectsAStopAnswerThatLeavesOutTheJobRatherThanSkipCancellingIt()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Answering("""{ "data": { "deviceRunSession": { "ensureDeviceRunSessionStopped": {} } } }""")
                .StopAsync("s1", CancellationToken.None)
        );
        Assert.Equal("Expo: unexpected response to ensureDeviceRunSessionStopped", error.Message);
    }

    [Fact]
    public async Task Sends_the_device_profile_and_system_image_under_the_platform_and_leaves_the_platform_out_when_neither_is_set()
    {
        var handler = new CreateCapture();
        var client = new EasSessions(new ExpoCredentials("expo-test", null), new HttpClient(handler));
        var systemImagePackage = "system-images;android-37.0;google_apis;x86_64";
        var android = new EasSessionParams
        {
            AppId = "p1",
            Platform = MobilePlatform.Android,
            Name = "e2e android 1 of 1",
            Tags = [],
        };
        await client.CreateAsync(
            android with
            {
                DeviceIdentifier = "pixel_9",
                SystemImagePackage = systemImagePackage,
            },
            CancellationToken.None
        );
        await client.CreateAsync(android with { SystemImagePackage = systemImagePackage }, CancellationToken.None);
        await client.CreateAsync(android, CancellationToken.None);
        var inputs = handler.Inputs;
        Assert.Equal(3, inputs.Count);
        var both = inputs[0]["android"]!.AsObject();
        Assert.Equal("pixel_9", both["deviceIdentifier"]!.GetValue<string>());
        Assert.Equal(systemImagePackage, both["systemImagePackage"]!.GetValue<string>());
        Assert.False(inputs[0].ContainsKey("systemImagePackage"));
        var imageOnly = inputs[1]["android"]!.AsObject();
        Assert.False(imageOnly.ContainsKey("deviceIdentifier"));
        Assert.Equal(systemImagePackage, imageOnly["systemImagePackage"]!.GetValue<string>());
        Assert.False(inputs[1].ContainsKey("deviceIdentifier"));
        Assert.False(inputs[2].ContainsKey("android"));
        Assert.False(inputs[2].ContainsKey("deviceIdentifier"));
        Assert.False(inputs[2].ContainsKey("systemImagePackage"));
    }

    /// <summary>A client whose every create request is answered, recording the input each create sends.</summary>
    internal sealed class CreateCapture : HttpMessageHandler
    {
        private const string CreateAnswer =
            """{ "deviceRunSession": { "createDeviceRunSession": { "id": "s1", "app": { "slug": "shop", "ownerAccount": { "name": "acme" } } } } }""";

        public List<JsonObject> Inputs { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            var input = body["variables"]!["input"]!.AsObject();
            Inputs.Add(input);
            return Json(new JsonObject { ["data"] = JsonNode.Parse(CreateAnswer)!.AsObject() });
        }
    }

    private static HttpResponseMessage Json(JsonObject body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

    internal sealed class Answer(string body, HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
            );
    }
}
