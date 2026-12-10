// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ScreenPinning;

namespace E2E.Tests.ContextFixture;

/// <summary>Upstream's <c>describe('context.newScreen')</c> of <c>context-fixture.test.ts</c> (tester-army/e2e#2689).</summary>
public sealed class ContextNewScreenTests
{
    // Partial: upstream's `newScreen` is there only when the engine opens screens; C# has no optional member, so `CanOpenScreens` says where it is, and a
    // call without it is UNSUPPORTED_CAPABILITY.
    [Fact]
    public async Task Partial_Is_there_only_when_the_engine_opens_screens_and_returns_the_blank_screen_it_opened()
    {
        await using (var plain = await Windowed.StartAsync())
        {
            Assert.False(plain.Context.CanOpenScreens);
            var refused = await Assert.ThrowsAsync<TestException>(() => plain.Context.NewScreenAsync());
            Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        }

        await using var windowed = await Windowed.StartAsync(new FakeEngineBehavior { OpensScreens = true });
        var (fake, context, windows) = (windowed.Fake, windowed.Context, windowed.Windows);
        Assert.True(context.CanOpenScreens);

        var opened = await context.NewScreenAsync();

        Assert.Equal("", await opened.TitleAsync());
        Assert.Same(opened, (await context.ScreensAsync())[1]);
        Assert.Equal([true, false], windows.List().Select(screen => screen.Active));
        var step = windowed.Session.StepRecords[0];
        Assert.Equal(("context.newScreen", StepStatus.Passed), (step.Api, step.Status));
        await opened.GetByRole("button").TapAsync();
        Assert.Equal(
            [windows.List()[1].Id],
            fake.OperationsOf("perform").Select(operation => operation.Screen)
        );
    }
}
