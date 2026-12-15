// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderKeyEcho;

/// <summary>
/// Upstream: packages/e2e/tests/integration/provider-key-echo.test.ts, describe('a key only the environment handed to a run or a host holds'). Only the
/// <c>launch()</c> one is ported: the other two hand the key through <c>runOptions.env</c> of a run started from a config file and through the public
/// <c>list()</c>, which the port does not have (its config is data, so no config loads a key and then fails).
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class AKeyOnlyTheEnvironmentHandedToARunOrAHostHoldsTests
{
    [Fact]
    public async Task Is_redacted_by_the_process_that_launches_a_core_host_before_the_engine_prepares()
    {
        SecretsSharedBySessionsInOneProcessTests.ClearShared();
        var key = "sk-launch-env-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        Assert.Equal(key, global::E2E.OpenSession.Redact(key));
        var previous = Environment.GetEnvironmentVariable("XAI_API_KEY");
        Environment.SetEnvironmentVariable("XAI_API_KEY", key);
        try
        {
            await using var launched = await Launch.LaunchAsync(
                (IEngine)new CoreFakeEngine(),
                new LaunchOptions
                {
                    App = new LaunchApp { Url = "http://127.0.0.1:4500" },
                    Env = new Dictionary<string, string?>(),
                }
            );

            Assert.Equal("<secret:XAI_API_KEY>", global::E2E.OpenSession.Redact(key));
        }
        finally
        {
            Environment.SetEnvironmentVariable("XAI_API_KEY", previous);
            SecretsSharedBySessionsInOneProcessTests.ClearShared();
        }
    }
}
