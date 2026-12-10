// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using E2E.OAuth;
using E2E.Tests.Fetch;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.OauthTokenEndpoint;

public sealed class RequestTokensTests
{
    [Fact]
    public async Task Refuses_a_redirect_instead_of_sending_the_grant_on_to_the_host_it_names()
    {
        // Real loopback listeners through the shared login client, whose handler does not follow redirects: if it ever
        // did, the grant would reach `elsewhere` and this test would fail instead of passing on the error alone.
        var elsewherePort = AppProgram.FreePort();
        var endpointPort = AppProgram.FreePort();
        var elsewhereUrl = "http://127.0.0.1:" + elsewherePort + "/token";
        var endpointUrl = "http://127.0.0.1:" + endpointPort + "/token";
        var elsewhereHits = 0;
        var endpointHits = 0;
        var nextStatus = HttpStatusCode.MovedPermanently;
        using var elsewhere = new HttpListener();
        elsewhere.Prefixes.Add("http://127.0.0.1:" + elsewherePort + "/");
        elsewhere.Start();
        using var endpoint = new HttpListener();
        endpoint.Prefixes.Add("http://127.0.0.1:" + endpointPort + "/");
        endpoint.Start();
        var elsewhereServing = Task.Run(async () =>
        {
            while (elsewhere.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await elsewhere.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                Interlocked.Increment(ref elsewhereHits);
                var bytes = Encoding.UTF8.GetBytes("""{ "access_token": "theirs" }""");
                context.Response.StatusCode = (int)HttpStatusCode.OK;
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();
            }
        });
        var endpointServing = Task.Run(async () =>
        {
            while (endpoint.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await endpoint.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                Interlocked.Increment(ref endpointHits);
                context.Response.StatusCode = (int)nextStatus;
                context.Response.RedirectLocation = elsewhereUrl;
                context.Response.ContentLength64 = 0;
                context.Response.Close();
            }
        });
        try
        {
            var statuses = new[]
            {
                HttpStatusCode.MovedPermanently,
                HttpStatusCode.Found,
                HttpStatusCode.TemporaryRedirect,
                HttpStatusCode.PermanentRedirect,
            };
            for (var index = 0; index < statuses.Length; index++)
            {
                nextStatus = statuses[index];
                var error = await Assert.ThrowsAsync<OAuthException>(() =>
                    TokenEndpoint.RequestAsync(
                        OAuthHttp.Shared,
                        "Acme",
                        endpointUrl,
                        new Dictionary<string, string>
                        {
                            ["grant_type"] = "refresh_token",
                            ["refresh_token"] = "rt-secret",
                        },
                        OAuthException.FlowFailed,
                        CancellationToken.None
                    )
                );

                Assert.Equal(
                    (
                        OAuthException.FlowFailed,
                        "http://127.0.0.1:"
                            + endpointPort
                            + " answered a token request with a redirect ("
                            + (int)statuses[index]
                            + "), which was not followed"
                    ),
                    (error.Code, error.Message)
                );
                Assert.Equal(index + 1, endpointHits);
                Assert.Equal(0, elsewhereHits);
            }
        }
        finally
        {
            elsewhere.Stop();
            endpoint.Stop();
            await elsewhereServing;
            await endpointServing;
        }
    }

    [Fact]
    public async Task Reports_a_null_body_as_a_failed_flow()
    {
        var error = await Assert.ThrowsAsync<OAuthException>(() => RequestAsync("null"));

        Assert.Equal(OAuthException.FlowFailed, error.Code);
    }

    [Fact]
    public async Task Reports_a_body_that_is_not_JSON_as_a_failed_flow()
    {
        var error = await Assert.ThrowsAsync<OAuthException>(() => RequestAsync("<html>maintenance</html>"));

        Assert.Equal((OAuthException.FlowFailed, "the Acme token response is not JSON"), (error.Code, error.Message));
    }

    [Fact]
    public async Task Drops_an_optional_token_of_the_wrong_type_and_keeps_vendor_fields()
    {
        var tokens = await RequestAsync(
            """{"access_token":"at","refresh_token":42,"id_token":null,"expires_in":"60","org_id":"org_1"}"""
        );

        Assert.Equal(
            ("at", null, null, "60"),
            (tokens.AccessToken, tokens.RefreshToken, tokens.IdToken, tokens.ExpiresIn!.GetValue<string>())
        );
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse("""{"access_token":"at","expires_in":"60","org_id":"org_1"}"""),
                tokens.Raw
            ),
            tokens.Raw.ToJsonString()
        );
    }

    private static async Task<TokenResponse> RequestAsync(string body)
    {
        using var http = new HttpClient(new FakeApi(_ => (HttpStatusCode.OK, body)));
        return await TokenEndpoint.RequestAsync(
            http,
            "Acme",
            "https://auth.test/token",
            new Dictionary<string, string>(),
            OAuthException.FlowFailed,
            CancellationToken.None
        );
    }
}
