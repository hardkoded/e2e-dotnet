// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.NUnit.Tests.Network;

/// <summary>
/// The tests of upstream's <c>apps/testbed/tests/network.e2e.ts</c> outside its <c>network</c>
/// <c>describe</c>, against the playground's <c>/network</c> page.
/// The class carries the <c>network</c> category (upstream's <c>tags: ['network']</c>).
/// </summary>
[Category("network")]
public sealed class NetworkTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    [Test]
    public async Task Observes_the_first_navigation_response()
    {
        var waiting = WebContext.WaitForResponseAsync("**/network");
        await WebContext.GotoAsync("/network");
        var response = await waiting;
        Assert.That(response.Url, Does.Match("/network$"));
        Assert.That(response.Status, Is.EqualTo(200));
        Assert.That(response.Headers["content-type"], Does.Contain("text/html"));
        Assert.That(await response.TextAsync(), Does.Contain("<title>Network</title>"));
        await Expect.That(Screen.GetByRole("heading", "Network")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Calls_the_API_at_a_path_joined_onto_app_baseUrl()
    {
        using var http = new HttpClient();
        using var response = await http.GetAsync($"{App.BaseUrl}/api/users");
        Assert.That((int)response.StatusCode, Is.EqualTo(200));
        using var users = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(users.RootElement.GetArrayLength(), Is.EqualTo(3));
    }

    [Test]
    public async Task Calls_the_API_through_the_request_fixture()
    {
        var response = await Request.GetAsync("/api/users");
        Assert.That(response.Status, Is.EqualTo(200));
        Expect.That(response).ToBeOK();
        Assert.That(response.Headers.Get("content-type"), Is.EqualTo("application/json"));
        var users = await response.JsonAsync<JsonArray>();
        Assert.That(
            users?.Select(user => user?["name"]?.GetValue<string>()).ToArray(),
            Is.EqualTo(new[] { "Ada", "Grace", "Margaret" })
        );
        Assert.That((await Request.GetAsync("/api/missing")).Status, Is.EqualTo(404));
    }
}
