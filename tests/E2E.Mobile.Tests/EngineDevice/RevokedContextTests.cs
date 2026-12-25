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
    private static Screen ScreenOf(DeviceSession session) =>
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
        var handle = MobileEngine.BuildHandle(harness.Engine.Runtime);
        await handle.Init!(
            new EngineInitInfo
            {
                RunId = "run",
                TargetName = "ios",
                WorkerSlot = 0,
                Env = new Dictionary<string, string?>(),
                ProjectRoot = harness.Root,
                Log = _ => { },
            }
        );
        var cleanup = new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5));
        try
        {
            await handle.StartAttempt!(Attempt(harness, "a1"));
            var firstSession = Assert.Single(harness.Engine.ActiveSessions);
            var firstScreen = ScreenOf(firstSession);
            var first = Assert.IsType<Device>(handle.Extend!(new TestEngineSteps(firstScreen), firstScreen).Context);
            Assert.NotNull(first.UnstableRaw);

            await handle.EndAttempt!(cleanup);
            await handle.StartAttempt!(Attempt(harness, "a2"));

            var stale = Assert.Throws<EngineException>(() => first.UnstableRaw);
            Assert.Equal("INVALID_STATE", stale.Code);
            Assert.Equal("this mobile handle was disposed", stale.Message);
            var nextSession = Assert.Single(harness.Engine.ActiveSessions);
            var nextScreen = ScreenOf(nextSession);
            var next = Assert.IsType<Device>(handle.Extend!(new TestEngineSteps(nextScreen), nextScreen).Context);
            Assert.NotSame(first, next);
            Assert.NotNull(next.UnstableRaw);
        }
        finally
        {
            await handle.EndAttempt!(cleanup);
            await handle.Dispose!(
                new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
            );
        }
    }

    private static EngineAttemptContext Attempt(Harness harness, string id) =>
        new()
        {
            AttemptId = id,
            ArtifactsDir = Path.Combine(harness.Root, "artifacts"),
            ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
            AppLog = _ => { },
            Navigation = _ => { },
            Environment = _ => { },
        };
}
