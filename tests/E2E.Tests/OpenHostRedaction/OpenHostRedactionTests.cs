// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.OpenSession;
using E2E.Tests.ProviderCredentials;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.OpenHostRedaction;

/// <summary>
/// Upstream's <c>describe('openHost: redaction')</c> (<c>tests/integration/open-host-redaction.test.ts</c>), the <c>it</c> that registers a provider
/// key. The other three <c>it</c> of the file read a secret a session resolves, not a provider key, and are tracked in issue #2608.
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class OpenHostRedactionTests : ProviderEnvironment, IDisposable
{
    private static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-open-host-redaction-").FullName;

    public new void Dispose()
    {
        base.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Throws_an_agent_steps_provider_failure_redacted_and_without_its_raw_cause()
    {
        var key = "sk-hosted-echo-6d1f9a3c8e2b4705";
        ProviderKeys.RegisterProviderKey("hosted.echo-key", key);
        // The provider answers 401 and echoes the key it was sent, in its message and in the body.
        using var http = new HttpClient(
            new Rejecting("{\"error\":{\"message\":\"Incorrect API key provided: " + key + "\"}}")
        );
        using var model = new AnthropicModel(
            new AnthropicModelOptions { Model = "claude-haiku-4.5", ApiKey = key },
            http
        );
        var config = E2EConfig
            .Parse(
                """{ "cache": { "mode": "off" }, "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir
            )
            .WithModel(model);
        var host = await E2EHost.OpenAsync(
            new OpenHostOptions
            {
                Cwd = _dir,
                Config = config,
                Env = NoEnv,
                EngineFactory = _ => new HostFakeEngine(),
            }
        );
        try
        {
            var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "provider echo" });
            AgentException error;
            try
            {
                error = await Assert.ThrowsAsync<AgentException>(() => session.Agent.ActAsync("look around"));
            }
            finally
            {
                await session.CloseAsync();
            }

            Assert.Equal("MODEL_PROVIDER_FAILED", error.Code);
            Assert.Contains("<secret:hosted.echo-key>", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(key[^12..], error.ToString(), StringComparison.Ordinal);
            Assert.Null(error.InnerException);
        }
        finally
        {
            await host.CloseAsync();
        }
    }

    private sealed class Rejecting(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
                }
            );
    }
}
