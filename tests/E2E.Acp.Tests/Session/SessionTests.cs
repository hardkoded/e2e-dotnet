// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp.Tests.Session;

/// <summary>The tests of <c>packages/acp/tests/session.test.ts</c> (3d247e8) that sit outside any <c>describe</c>.</summary>
public sealed class SessionTests : SessionTestBase
{
    [Fact]
    public void Drops_e2e_authentication_variables_from_the_agent_environment()
    {
        var env = AcpSession.AgentEnvironment(
            new Dictionary<string, string>
            {
                ["E2E_OAUTH_CREDENTIALS"] = """{"openai":{"access":"secret"}}""",
                ["e2e_oauth_credentials"] = """{"openai":{"access":"lower"}}""",
                ["E2E_SECRET_KEY"] = "secret",
                ["E2E_USER_ADMIN_PASSWORD"] = "secret",
                ["NODE_DEBUG"] = "child_process",
                ["E2E_PROBE_KEPT"] = "kept",
            }
        );

        Assert.Equal(new Dictionary<string, string> { ["E2E_PROBE_KEPT"] = "kept" }, env);
    }

    [Theory]
    [InlineData("GEMINI_API_KEY")]
    [InlineData("WINDSURF_API_KEY")]
    public void Redacts_the_effective_Windows_value_of_the_key(string name)
    {
        var key = $"provider-key-{Guid.NewGuid()}";
        var env = new Dictionary<string, string> { [name.ToLowerInvariant()] = key };
        AcpSession.RegisterAgentProviderKeys(env, windows: false);
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));
        AcpSession.RegisterAgentProviderKeys(new Dictionary<string, string>(env) { [name] = "" }, windows: true);
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));
        var effective = AcpSession.AgentEnvironment(
            new Dictionary<string, string> { [name] = "inherited" },
            env,
            windows: true
        );
        Assert.Equal(env, effective);
        AcpSession.RegisterAgentProviderKeys(effective, windows: true);
        Assert.Equal($"<secret:{name}>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public async Task Requires_the_Devin_preset_to_accept_its_discovery_metadata()
    {
        var turn = await TurnAsync([Move(("ran", "list tools"), ("meta", Meta("mcp_list_tools", Scope)))]);

        Assert.Equal(["list tools"], turn.Report.Ran);
    }
}
