// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePool.EnginePoolHelpers;

namespace E2E.MobileExperimental.Tests.EnginePool;

/// <summary>The <c>it</c> outside any <c>describe</c> of <c>engine-pool.test.ts</c>.</summary>
[Collection("EnginePool")]
public sealed class EnginePoolTests : HarnessTestBase
{
    [Fact]
    public async Task Closes_the_device_session_that_opens_after_start_was_cancelled()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17"] });
        var opened = new Deferred<object?>();
        h.Fake.RespondAsync("openSession", () => opened.Promise);
        using var cancel = new CancellationTokenSource();
        var starting = h.StartAsync(signal: cancel.Token);
        var refused = Assert.ThrowsAsync<EngineException>(() => starting);
        await WaitFor(() => h.Fake.Methods().Contains("openSession"), "openSession was not called");
        cancel.Cancel();
        var error = await refused;
        Assert.Equal("CANCELLED", error.Code);
        Assert.DoesNotContain("close", h.Fake.Methods());
        opened.Resolve(null);
        await WaitFor(() => h.Fake.Of("close").Count == 1, "close was not called after the session opened");
    }
}
