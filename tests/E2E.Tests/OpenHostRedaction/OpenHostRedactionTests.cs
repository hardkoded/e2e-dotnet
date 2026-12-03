// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.OpenSession;
using E2E.Tests.ProviderCredentials;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.OpenHostRedaction;

/// <summary>
/// Upstream's <c>describe('openHost: redaction')</c> (<c>tests/integration/open-host-redaction.test.ts</c>): the <c>it</c> of the secrets a session or
/// the host resolves, and the one that registers a provider key.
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

    private E2EConfig Config(params (string Name, string Plaintext)[] providers)
    {
        var config = E2EConfig.Parse(
            """{ "cache": { "mode": "off" }, "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
            _dir
        );
        foreach (var (name, plaintext) in providers)
        {
            config = config.WithSecretProvider(name, _ => Task.FromResult(plaintext));
        }

        return config;
    }

    private static Task<E2EHost> OpenAsync(
        string dir,
        E2EConfig config,
        HostFakeEngine engine,
        Action<string, string>? onNotice = null
    ) =>
        E2EHost.OpenAsync(
            new OpenHostOptions
            {
                Cwd = dir,
                Config = config,
                Env = NoEnv,
                EngineFactory = _ => engine,
                OnNotice = onNotice,
            }
        );

    private static List<(string File, string Content)> ContentsUnder(string directory) =>
        Directory.Exists(directory)
            ?
            [
                .. Directory
                    .EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                    .Select(file => (file, File.ReadAllText(file))),
            ]
            : [];

    [Fact]
    public async Task Redacts_provider_valued_session_opening_errors_before_an_external_runner_can_report_them()
    {
        var plaintext = "opening-provider-secret-19JX";
        var config = Config(("openingToken", plaintext));
        var token = config.Secrets.Get("openingToken");
        var fake = new HostFakeEngine
        {
            Secrets = [token],
            OnStartAttempt = async options =>
            {
                var value = await options.ResolveSecret!(token, null);
                throw new InvalidOperationException(
                    $"start failed with {value}",
                    new InvalidOperationException($"nested cause {value}")
                );
            },
        };
        var host = await OpenAsync(_dir, config, fake);
        try
        {
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                host.OpenSessionAsync(new OpenSessionOptions { Name = "failed launch" })
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.DoesNotContain(plaintext, error.ToString(), StringComparison.Ordinal);
            Assert.Null(error.InnerException);
            Assert.Equal(1, fake.Starts);
            Assert.Equal(0, fake.Disposes);
            Assert.Equal(0, fake.WorkerDisposes);
        }
        finally
        {
            await host.CloseAsync();
        }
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

    [Fact]
    public async Task Redacts_static_secrets_from_host_initialization_errors()
    {
        var plaintext = "host-init-secret-81XX";
        var fake = new HostFakeEngine
        {
            OnPrepare = _ => throw new InvalidOperationException($"init failed {plaintext}"),
        };
        var config = E2EConfig.Parse(
            $$"""{ "cache": { "mode": "off" }, "secrets": { "initToken": "{{plaintext}}" }, "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
            _dir
        );
        var error = await Assert.ThrowsAsync<EngineException>(() => OpenAsync(_dir, config, fake));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.DoesNotContain(plaintext, error.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, fake.WorkerDisposes);
    }

    [Fact]
    public async Task Redacts_provider_values_resolved_by_an_attempt_from_host_finish_failures_and_notices()
    {
        var plaintext = "provider-finish-secret-8Zq-22";
        var config = Config(("finishToken", plaintext));
        var handle = config.Secrets.Get("finishToken");
        var resolved = "";
        var finishes = 0;
        var notices = new List<string>();
        var fake = new HostFakeEngine
        {
            Secrets = [handle],
            OnStartAttempt = async options => resolved = await options.ResolveSecret!(handle, null),
            OnFinish = info =>
            {
                finishes++;
                info.Log($"releasing {resolved}");
                throw new InvalidOperationException($"finish refused {resolved}");
            },
        };
        var host = await OpenAsync(_dir, config, fake, (_, message) => notices.Add(message));
        var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "resolved during launch" });
        Assert.Equal(plaintext, resolved);
        Assert.Empty(await session.CloseAsync());
        var failures = await host.CloseAsync();
        var failure = Assert.Single(failures);
        Assert.Contains("finish refused", failure.Message, StringComparison.Ordinal);
        Assert.Contains("<secret:finishToken>", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(plaintext, failure.ToString(), StringComparison.Ordinal);
        Assert.Equal(failures, await host.CloseAsync());
        var disposed = await Assert.ThrowsAsync<AggregateException>(() => host.DisposeAsync().AsTask());
        Assert.DoesNotContain(plaintext, disposed.Message, StringComparison.Ordinal);
        Assert.Equal(1, finishes);
        foreach (var (file, content) in ContentsUnder(Path.Combine(_dir, ".e2e")))
        {
            Assert.DoesNotContain(plaintext, file, StringComparison.Ordinal);
            Assert.DoesNotContain(plaintext, content, StringComparison.Ordinal);
        }

        var noticed = string.Join("\n", notices);
        Assert.Contains("releasing <secret:finishToken>", noticed, StringComparison.Ordinal);
        Assert.DoesNotContain(plaintext, noticed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("180-character")]
    public async Task Never_puts_a_provider_valued_session_name_in_paths_or_a_clipped_trace_title(string length)
    {
        var plaintext =
            length == "short"
                ? "provider-path-secret-5Jx-12"
                : string.Concat(Enumerable.Repeat("ProviderTitleSecret-", 10))[..180];
        if (length == "180-character")
        {
            Assert.Equal(180, plaintext.Length);
        }

        var config = Config(("titleToken", plaintext));
        var handle = config.Secrets.Get("titleToken");
        var resolved = new List<string>();
        var fake = new HostFakeEngine
        {
            Secrets = [handle],
            OnStartAttempt = async options => resolved.Add(await options.ResolveSecret!(handle, null)),
        };
        var host = await OpenAsync(_dir, config, fake);
        try
        {
            var directories = new List<string>();
            for (var index = 0; index < 2; index++)
            {
                var session = await host.OpenSessionAsync(
                    new OpenSessionOptions { Name = $"{plaintext} readable suffix" }
                );
                // The attempt is the directory's own in upstream; here the trace page sits beside the `attempt-1` directory, as for a test of a run.
                var testDirectory = Path.GetDirectoryName(session.ArtifactsDir)!;
                var segment = Path.GetRelativePath(Path.Combine(_dir, ".e2e", "results", "host"), testDirectory);
                Assert.Single(segment.Split(Path.DirectorySeparatorChar));
                Assert.Matches(@"^host-session-[a-f0-9]+\z", segment);
                Assert.DoesNotContain(plaintext[..18], session.ArtifactsDir, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(Path.Combine(testDirectory, "trace.md"), session.TracePath);
                Assert.Empty(await session.CloseAsync());
                var trace = await File.ReadAllTextAsync(session.TracePath);
                Assert.Contains("secret:titleToken", trace, StringComparison.Ordinal);
                Assert.Contains("readable suffix", trace, StringComparison.Ordinal);
                Assert.DoesNotContain(plaintext, trace, StringComparison.Ordinal);
                Assert.DoesNotContain(plaintext[..18], trace, StringComparison.Ordinal);
                directories.Add(session.ArtifactsDir);
            }

            Assert.Equal([plaintext, plaintext], resolved);
            Assert.NotEqual(directories[0], directories[1]);
            foreach (var (file, content) in ContentsUnder(Path.Combine(_dir, ".e2e")))
            {
                Assert.DoesNotContain(plaintext[..18], file, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(plaintext[..18], content, StringComparison.Ordinal);
            }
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
