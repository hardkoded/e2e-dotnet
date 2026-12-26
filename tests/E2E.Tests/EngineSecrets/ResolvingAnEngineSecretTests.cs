// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineSecrets;

/// <summary>
/// Ported from upstream's <c>engine-secrets.test.ts</c>, <c>describe('resolving an engine secret')</c>. Partial: upstream runs a project of two
/// tests through <c>runProject</c> and reads the run's results; the port starts one session per attempt (the first asks for the declared secret,
/// the second for the undeclared one) and reads the error the second start throws, since the port has no runner to collect it as an attempt's
/// error. The fake engine's <c>onStartAttempt</c> is the engine's <c>StartAsync</c>, which asks <see cref="EngineStartOptions.ResolveSecret"/>
/// (the port's <c>context.resolveSecret</c>).
/// </summary>
public sealed class ResolvingAnEngineSecretTests
{
    [Fact]
    public async Task Partial_Hands_the_engine_a_declared_value_and_refuses_one_it_did_not_declare()
    {
        var declared = Secret.Create("declared", "declared-value");
        var undeclared = Secret.Create("undeclared", "undeclared-value");
        var resolved = new List<string>();
        var engine = new AskingEngine([declared], async (options, attemptIndex) =>
            resolved.Add(await options.ResolveSecret!(attemptIndex == 0 ? declared : undeclared, null))
        );

        await using (await StartAsync(EngineHandleAdapter.ToHandle(engine), "first")) { }

        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            StartAsync(EngineHandleAdapter.ToHandle(engine), "second")
        );

        Assert.Equal(["declared-value"], resolved);
        Assert.Equal("SECRET_UNAVAILABLE", refused.Code);
        Assert.Contains(
            "asked for secret \"undeclared\", which it did not declare in its secrets",
            refused.Message,
            StringComparison.Ordinal
        );
    }

    private static Task<E2ESession> StartAsync(EngineHandle engine, string title) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                BaseUrl = "https://billing.test",
                TestTitle = title,
            }
        );

    /// <summary>A document engine that declares secrets and asks for one when an attempt starts (upstream's fake engine with <c>secrets</c> and <c>onStartAttempt</c>).</summary>
    private sealed class AskingEngine(IReadOnlyList<Secret> secrets, Func<EngineStartOptions, int, Task> onStartAttempt)
        : IEngine
    {
        private int _started = -1;

        public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "document";

        public string Platform => "document";

        public string Version => "1.0.0";

        public IReadOnlyList<Secret> Secrets => secrets;

        public EngineCapabilities Capabilities => EngineCapabilities.Observation;

        public async Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
        {
            await onStartAttempt(options, Interlocked.Increment(ref _started)).ConfigureAwait(false);
            return new Session();
        }

        private sealed class Session : IEngineSession
        {
            public string Route => "/";

            public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

            public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
                Task.FromResult(
                    new Observation
                    {
                        Route = "/",
                        Location = "/",
                        Roots = [],
                    }
                );

            public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
                Task.CompletedTask;

            public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
