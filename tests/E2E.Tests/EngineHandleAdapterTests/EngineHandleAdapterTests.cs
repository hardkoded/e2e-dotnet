// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;
using E2E.Tests.Helpers;

namespace E2E.Tests.EngineHandleAdapterTests;

/// <summary>
/// .NET-only (#2410): <see cref="EngineHandleAdapter"/>, which expresses an in-tree <see cref="IEngine"/> as an <see cref="EngineHandle"/>.
/// Upstream's engines are handles, so it has no <c>it</c>.
/// </summary>
public sealed class EngineHandleAdapterTests
{
    private static OperationContext Operation { get; } =
        OperationContext.Test with
        {
            Timeout = TimeSpan.FromSeconds(5),
        };

    [Fact]
    public async Task Observes_locates_and_performs_through_the_handle()
    {
        var fake = new CoreFakeEngine(
            [new SemanticNode(new NodeRef("upgrade", ""), Role: "button", Name: "Upgrade")],
            locate: true
        );
        var handle = E2E.Engine.EngineHandleAdapter.ToHandle(fake, new EngineAppInfo { Origin = "https://app.test" });
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "attempt-1",
                ArtifactsDir = Path.GetTempPath(),
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        try
        {
            await handle.Session!.Open!("/", Operation);
            var snapshot = await handle.Observe!(Operation, null);
            Assert.Equal("root", snapshot.Root.Ref.Id);

            var matches = await handle.Locate!(
                new LocatorExpression
                {
                    Kind = "role",
                    Role = "button",
                    Value = TextMatch.FromString("Upgrade"),
                },
                Operation
            );
            var button = Assert.Single(matches);
            await handle.Perform!(button.Ref, new LocatorAction.Tap(), Operation);

            var (performedNode, performedAction) = Assert.Single(fake.Performed);
            Assert.Equal("Upgrade", performedNode.Name);
            Assert.IsType<LocatorAction.Tap>(performedAction);
        }
        finally
        {
            await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public async Task Refuses_a_ref_of_an_earlier_observation()
    {
        var fake = new CoreFakeEngine(
            [new SemanticNode(new NodeRef("upgrade", ""), Role: "button", Name: "Upgrade")],
            locate: true
        );
        var handle = E2E.Engine.EngineHandleAdapter.ToHandle(fake, new EngineAppInfo { Origin = "https://app.test" });
        await handle.StartAttempt!(
            new EngineAttemptContext
            {
                AttemptId = "attempt-1",
                ArtifactsDir = Path.GetTempPath(),
                ResolveSecret = (_, _) => Task.FromResult(""),
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
            }
        );
        try
        {
            await handle.Session!.Open!("/", Operation);
            var first = await handle.Observe!(Operation, null);
            var saved = first.Root.Children![0].Ref;
            await handle.Observe!(Operation, null);

            var error = await Assert.ThrowsAsync<EngineException>(() =>
                handle.Perform!(saved, new LocatorAction.Tap(), Operation)
            );
            Assert.Equal("NODE_STALE", error.Code);
        }
        finally
        {
            await handle.EndAttempt!(new EngineCleanupContext(CancellationToken.None, TimeSpan.FromSeconds(5)));
        }
    }

    [Fact]
    public void Carries_the_pointer_actions_a_web_engine_declares()
    {
        var handle = E2E.Engine.EngineHandleAdapter.ToHandle(new WebEngineAdapter(headless: true));

        Assert.NotNull(handle.PerformAt);
        Assert.Equal(EngineActionKinds.Pointer, handle.PointerActions);
        Assert.Null(handle.Keyboard!.Dismiss);
    }

    [Fact]
    public void Declares_no_pointer_actions_or_dismissal_for_an_engine_without_them()
    {
        var handle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine());

        Assert.Null(handle.PerformAt);
        Assert.Null(handle.PointerActions);
        Assert.Null(handle.Keyboard?.Dismiss);
    }
}
