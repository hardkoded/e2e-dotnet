// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;

namespace E2E.NUnit.Tests.LeftRunningBody;

/// <summary>
/// A body that ends with a step and a poll still running (.NET-only: upstream's runner abandons them in <c>execute.ts</c>; here the adapter does
/// when the test method ends, before any teardown). Explicit, so a normal run never starts it.
/// </summary>
[Explicit("Run by UnawaitedCallsTests")]
public sealed class UnawaitedCallsFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    protected override string? ResultsDirectory => UnawaitedResults.Results;

    [Test]
    public Task Returns_without_awaiting()
    {
        Leave();
        return Task.CompletedTask;
    }

    [Test]
    public Task Throws_without_awaiting()
    {
        Leave();
        throw new InvalidOperationException("the body gave up");
    }

    [Test]
    public Task Passes_by_throwing_without_awaiting()
    {
        Leave();
        Assert.Pass();
        return Task.CompletedTask;
    }

    [Test]
    public Task Warns_without_awaiting()
    {
        Assert.Warn("slow");
        Leave();
        return Task.CompletedTask;
    }

    public static bool TeardownDroveApp;

    /// <summary>Whether the teardown read the test's own timeout as fired: cancelling what the body left running is not a timeout.</summary>
    public static bool TeardownSawTimeout;

    [TearDown]
    public async Task DriveTheAppAsync()
    {
        await Screen.NavigateAsync("/");
        TeardownDroveApp = true;
        TeardownSawTimeout = CurrentSession!.TimeoutSignal.IsCancellationRequested;
    }

    // The poll starts first: the step is still the one told first.
    private void Leave()
    {
        _ = Expect.Poll(() => false, new PollOptions { Timeout = TimeSpan.Zero }).ToBeAsync(true);
        _ = Screen.NavigateAsync("/browser");
    }
}
