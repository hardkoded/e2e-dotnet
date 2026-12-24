// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>
/// .NET-only: upstream binds the device members to the attempt's <c>RevocableHandle</c> when the handle is made (<c>extend</c>), so upstream has no
/// <c>it</c> for a context first read after the next attempt started. The port builds members on first read, so it checks the context's attempt (#3372).
/// </summary>
public sealed class RevokedContextTests
{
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
        var deviceOf = (Func<EngineFixtureContext, Device>)handle.Members!.Context!;
        var first = new EngineFixtureContext(null!, null, "a1");
        var second = new EngineFixtureContext(null!, null, "a2");
        var cleanup = new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5));
        try
        {
            await handle.StartAttempt!(Attempt(harness, "a1"));
            var live = deviceOf(first);
            Assert.Same(live, deviceOf(first));

            await handle.EndAttempt!(cleanup);
            await handle.StartAttempt!(Attempt(harness, "a2"));

            var stale = Assert.Throws<EngineException>(() => deviceOf(first));
            Assert.Equal("INVALID_STATE", stale.Code);
            Assert.Equal("this mobile handle was disposed", stale.Message);
            var next = deviceOf(second);
            Assert.NotSame(live, next);
            Assert.Throws<EngineException>(() => live.Session);
            Assert.Same(next, deviceOf(second));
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
