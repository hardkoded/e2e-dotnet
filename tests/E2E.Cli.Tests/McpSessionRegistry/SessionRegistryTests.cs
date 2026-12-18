// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Mcp;

namespace E2E.Cli.Tests.McpSessionRegistry;

/// <summary>
/// The session registry's shutdown. Upstream's <c>SessionHost</c> test <c>closes every session at shutdown when one close fails, and waits for
/// the others</c> makes the close fail through an <c>onSessionEnd</c> hook; the port has no usage summary, so no hook, and the test runs on the registry
/// that settles the closes (hardkoded/e2e-dotnet#3935).
/// </summary>
public sealed class SessionRegistryTests
{
    [Fact]
    public async Task Partial_closes_every_session_at_shutdown_when_one_close_fails_and_waits_for_the_others()
    {
        var registry = new SessionRegistry<Named>(2);
        var first = await OpenAsync(registry);
        var second = await OpenAsync(registry);
        var closed = new List<string>();
        var ends = 0;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            registry.CloseAllAsync("server shutdown", async session =>
            {
                if (Interlocked.Increment(ref ends) == 1)
                {
                    throw new InvalidOperationException("session end hook failed");
                }

                // The other session takes a while to close, so it is still closing when the first one fails.
                await Task.Delay(300);
                lock (closed)
                {
                    closed.Add(session.Id);
                }

                return "closed";
            })
        );

        Assert.Equal("session end hook failed", failure.Message);
        Assert.Equal(2, ends);
        Assert.Single(closed);
        Assert.Equal(0, registry.LiveCount);
        Assert.Contains(closed[0], new[] { first, second });
    }

    private static async Task<string> OpenAsync(SessionRegistry<Named> registry)
    {
        string? id = null;
        await registry.AdmitAsync(sessionId =>
        {
            id = sessionId;
            registry.Activate(new Named(sessionId));
            return Task.FromResult("open");
        });
        return id!;
    }

    private sealed record Named(string Id) : INamedSession
    {
        public string TargetName => "web";
    }
}
