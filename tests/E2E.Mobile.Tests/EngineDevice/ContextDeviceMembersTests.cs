// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>Upstream's <c>describe('context device members')</c> of <c>engine-device.test.ts</c> (tester-army/e2e#2830).</summary>
public sealed class ContextDeviceMembersTests
{
    [Fact]
    public async Task Adds_the_device_members_to_context_flat_names_the_device_in_metadata_and_keeps_device_as_the_deprecated_alias()
    {
        var harness = Harness.Create();
        var handle = await Started(harness);
        try
        {
            var session = Assert.Single(harness.Engine.ActiveSessions);
            var screen = new Screen(
                session.ObserveAsync,
                session.PerformAsync,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                locate: async (expression, timeout, token) =>
                    (await session.LocateAsync(expression, timeout, token)).ToArray()
            );
            var members = handle.Members!;
            var fixture = new EngineFixtureContext(screen);
            var init = new ContextInit(
                "default",
                "ios",
                null!,
                screen,
                () => null!,
                new EngineMembers("the context", members.Context, () => fixture)
            );

            var context = Assert.IsType<MobileContext>(members.ContextFactory!(init));

            Assert.NotNull(context.SetLocaleAsync("fr-FR"));
            var deprecated = Assert.IsType<Func<EngineFixtureContext, Device>>(
                handle.Fixtures![MobileEngine.FixtureName]
            );
            Assert.Same(context.Device, deprecated(fixture));
            Assert.Same(session.Device, context.Device);
            var raw = context.UnstableRaw;
            Assert.Equal(new MobileMetadata(raw.DeviceId, raw.DeviceName, raw.Session), context.Metadata);
        }
        finally
        {
            await Ended(handle);
        }
    }

    private static async Task<EngineHandle> Started(Harness harness)
    {
        var handle = MobileEngine.BuildEngine(harness.Engine.Runtime);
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
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "a1",
                ArtifactsDir = Path.Combine(harness.Root, "artifacts"),
                ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        return handle;
    }

    private static async Task Ended(EngineHandle handle)
    {
        await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        await handle.Dispose!(
            new EngineDisposeContext { CleanupTimeout = TimeSpan.FromSeconds(5), Signal = CancellationToken.None }
        );
    }
}
