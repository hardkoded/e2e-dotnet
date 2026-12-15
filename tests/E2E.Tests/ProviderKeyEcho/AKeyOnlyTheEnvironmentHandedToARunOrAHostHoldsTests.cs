// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderKeyEcho;

/// <summary>
/// Upstream: packages/e2e/tests/integration/provider-key-echo.test.ts, describe('a key only the environment handed to a run or a host holds'). The
/// <c>launch()</c> and <c>is redacted by the process that starts the run, before the config loads</c> its are ported; <c>is redacted in the error of
/// list() when the config loads the key itself and then fails</c> is not ported (the port has no public <c>list()</c> and its config is data, so no
/// config loads a key and then fails).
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

    [Fact]
    public async Task Is_redacted_by_the_process_that_starts_the_run_before_the_config_loads()
    {
        SecretsSharedBySessionsInOneProcessTests.ClearShared();
        var key = "sk-run-env-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        Assert.Equal(key, global::E2E.OpenSession.Redact(key));
        var project = RunProject.CreateProject();
        try
        {
            await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [],
                    Env = new Dictionary<string, string?> { ["OPENAI_API_KEY"] = key },
                }
            );
            Assert.Equal("quoted <secret:OPENAI_API_KEY>", global::E2E.OpenSession.Redact("quoted " + key));
        }
        finally
        {
            project.Cleanup();
            SecretsSharedBySessionsInOneProcessTests.ClearShared();
        }
    }
}
