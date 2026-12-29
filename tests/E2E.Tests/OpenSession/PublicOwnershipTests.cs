// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.OpenSession;

/// <summary>.NET-only: <c>PublicOwnership</c> and <c>RedactOpening</c> (upstream's <c>run/public-ownership.ts</c> and <c>redactOpening</c>), which upstream's tests reach only through a runner.</summary>
[Collection(SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class PublicOwnershipTests : IDisposable
{
    // RegisterStaticSecrets shares a value for the life of the process, which every session in the process then redacts: the test runs alone
    // and leaves no value shared, as upstream's file gets a worker of its own.
    public PublicOwnershipTests() => SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();

    public void Dispose() => SessionSecrecy.SecretsSharedBySessionsInOneProcessTests.ClearShared();

    [Fact]
    public async Task Refuses_an_exploration_from_a_running_attempt_or_suite_hook()
    {
        Attempts.Reserve();
        using (Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "attempt" }))
        {
            var attempt = await Assert.ThrowsAsync<ConfigurationException>(() =>
                global::E2E.Explore.ExploreAsync(new ExploreOptions())
            );
            Assert.Equal("an attempt is still running; await it before starting a suite", attempt.Message);
        }

        using var budget = new AttemptBudget(new CancellationTokenSource());
        var hook = new global::E2E.Internal.RunningSuiteHook(
            "a beforeAll hook",
            budget,
            TimeSpan.FromSeconds(1),
            new PassOptions(),
            ExpectRetry.DefaultIntervals
        );
        await global::E2E.Internal.TestTimeout.InSuiteHookAsync(hook, async () =>
        {
            var busy = await Assert.ThrowsAsync<ConfigurationException>(() =>
                global::E2E.Explore.ExploreAsync(new ExploreOptions())
            );
            Assert.Equal("a suite hook is still running; await it before starting a suite", busy.Message);
        });
    }

    [Fact]
    public async Task Redacts_the_config_secrets_from_an_opening_failure_and_keeps_a_cancel_a_cancel()
    {
        const string value = "s3cr3t-token-value";
        Secrecy.SeedProcess([Secret.Create("api", value)]);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            global::E2E.OpeningRedaction.RedactOpening<int>(() =>
                throw new EngineException(
                    "ENGINE_FAILURE",
                    "device said " + value,
                    new InvalidOperationException(value)
                )
            )
        );
        Assert.DoesNotContain(value, failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
        Assert.Equal("ENGINE_FAILURE", failure.Code);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            global::E2E.OpeningRedaction.RedactOpening<int>(() => throw new OperationCanceledException())
        );
    }
}
