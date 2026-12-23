// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.SessionScreenPolicy;

/// <summary>Upstream's <c>describe('locate')</c> (<c>session-screen-policy.test.ts</c>).</summary>
public sealed class LocateTests
{
    private const string Outside = "navigated outside the app";

    private const string Submit = """{"role":"button","name":"Submit"}""";

    [Fact]
    public async Task Is_refused_on_a_file_outside_the_app_without_reading_live_nodes()
    {
        var blocked = false;
        var reads = 0;
        var engine = new FakeEngine { OnObserve = () => Refuse(blocked), OnLocate = _ => reads++ };
        await using var session = await PolicySession.OpenAsync(engine, fileApp: true);
        blocked = true;

        var result = await session.CallAsync("locate", Submit);

        Assert.Equal("POLICY_DENIED", result.ErrorCode);
        Assert.Contains(Outside, PolicySession.Text(result), StringComparison.Ordinal);
        Assert.Equal(0, reads);
    }

    [Fact]
    public async Task Returns_the_matching_nodes_on_a_screen_the_model_may_read()
    {
        var reads = 0;
        var observations = 0;
        var engine = new FakeEngine { OnObserve = () => observations++, OnLocate = _ => reads++ };
        await using var session = await PolicySession.OpenAsync(engine, fileApp: false);
        var before = observations;

        var result = await session.CallAsync("locate", Submit);

        Assert.Contains("Submit", PolicySession.Text(result), StringComparison.Ordinal);
        Assert.Equal(1, reads);
        // The read itself is the fake's look at the screen: the tool observes nothing more.
        Assert.Equal(before + 1, observations);
    }

    [Fact]
    public async Task Is_refused_when_a_file_app_leaves_its_directory_while_live_nodes_are_read()
    {
        var blocked = false;
        var engine = new FakeEngine
        {
            OnObserve = () => Refuse(blocked),
            // The app leaves while the live nodes are read: the look after the read is refused.
            Locate = (_, _) =>
            {
                blocked = true;
                return [];
            },
        };
        await using var session = await PolicySession.OpenAsync(engine, fileApp: true);

        var result = await session.CallAsync("locate", Submit);

        Assert.Equal("POLICY_DENIED", result.ErrorCode);
        Assert.Contains(Outside, PolicySession.Text(result), StringComparison.Ordinal);
    }

    private static void Refuse(bool blocked)
    {
        if (blocked)
        {
            throw new ConfigurationException("POLICY_DENIED", Outside);
        }
    }
}
