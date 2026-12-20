// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile.Tests.DaemonTransport;

/// <summary>
/// .NET-only: no upstream <c>it</c>. agent-device 0.22 refuses to send a credential over plain http to a host that is not loopback, inside
/// its own client; this port's client sends the daemon's token itself, so <c>AgentDeviceDaemon.CredentialTransportRefusal</c> applies the rule.
/// </summary>
public sealed class DaemonTransportTests
{
    /// <summary>An explicit environment, so an inherited <c>AGENT_DEVICE_ALLOW_INSECURE_TRANSPORT</c> cannot change the answer.</summary>
    private static readonly Dictionary<string, string?> NoOverride = [];

    [Theory]
    [InlineData("https://daemon.example")]
    [InlineData("http://127.0.0.1:4310")]
    [InlineData("http://localhost:4310")]
    [InlineData("http://[::1]:4310")]
    [InlineData("http://[::ffff:127.0.0.2]:4310")]
    public void Sends_a_credential_over_https_or_to_a_loopback_host(string url)
    {
        Assert.Null(AgentDeviceDaemon.CredentialTransportRefusal(url, NoOverride));
    }

    [Theory]
    [InlineData("http://daemon.example:4310", "http://daemon.example:4310")]
    [InlineData("http://admin:hunter2@daemon.example:4310", "http://daemon.example:4310")]
    [InlineData("not a url", "an invalid URL")]
    public void Refuses_a_credential_in_cleartext_to_another_host(string url, string origin)
    {
        var refusal = AgentDeviceDaemon.CredentialTransportRefusal(url, NoOverride);

        Assert.NotNull(refusal);
        Assert.Equal("INVALID_ARGS", refusal.Code);
        Assert.Contains(origin, refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", refusal.Message, StringComparison.Ordinal);
        Assert.Equal("insecure_credential_transport", refusal.Details!["reason"]);
    }
}
