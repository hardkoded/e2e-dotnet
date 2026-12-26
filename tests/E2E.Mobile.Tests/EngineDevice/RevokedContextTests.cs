// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>
/// .NET-only: upstream binds the device members to the attempt's <c>RevocableHandle</c> when the handle is made (<c>extend</c>), so upstream has no
/// <c>it</c> for a context first read after the next attempt started. The port's extension binds its context members to the same handle, so this
/// checks a context kept past its attempt (#3372).
/// </summary>
public sealed class RevokedContextTests
{
    private static Screen ScreenOf(MobileSurface session) =>
        new(
            session.ObserveAsync,
            session.PerformAsync,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: async (expression, timeout, token) =>
                (await session.LocateAsync(expression, timeout, token)).ToArray()
        );

    [Fact]
    public async Task A_context_kept_past_its_attempt_fails_with_INVALID_STATE_and_never_reaches_the_next_attempt()
    {
        var harness = Harness.Create();
        var worker = await TestWorker.StartAsync(harness);
        var handle = await worker.OpenAsync("a1");
        try
        {
            var firstSession = Assert.Single(harness.Engine.ActiveSurfaces);
            var firstScreen = ScreenOf(firstSession);
            var first = Assert.IsType<Device>(handle.Extend!(new TestEngineSteps(firstScreen), firstScreen).Context);
            Assert.NotNull(first.UnstableRaw);

            await handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
            handle = await worker.OpenAsync("a2");

            var stale = Assert.Throws<EngineException>(() => first.UnstableRaw);
            Assert.Equal("INVALID_STATE", stale.Code);
            Assert.Equal("this mobile handle was disposed", stale.Message);
            var nextSession = Assert.Single(harness.Engine.ActiveSurfaces);
            var nextScreen = ScreenOf(nextSession);
            var next = Assert.IsType<Device>(handle.Extend!(new TestEngineSteps(nextScreen), nextScreen).Context);
            Assert.NotSame(first, next);
            Assert.NotNull(next.UnstableRaw);
        }
        finally
        {
            await handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
            await worker.DisposeAsync();
        }
    }
}
