// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.Windows;

/// <summary>
/// Ported from <c>describe('screen.keyboard.type')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.
/// .NET-only: the port's <c>ElectronSurface</c> is sealed and upstream's test hands <c>createKeyboard</c> a fake surface that records
/// <c>call.timeoutMs</c>; here <see cref="ElectronSurface.InputHook"/> records the operation timeout <c>keyboard.type</c> hands its input.
/// </summary>
public sealed class ScreenKeyboardTypeTests
{
    [Fact]
    public async Task Takes_the_test_timeout_when_it_is_paced_else_the_action_timeout()
    {
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var timeouts = new List<TimeSpan?>();
        surface.InputHook = (_, operation, _) =>
        {
            timeouts.Add(operation.Timeout);
            return Task.CompletedTask;
        };
        var keyboard = ElectronKeyboard.Create(
            TestSteps.Screen().Keyboard,
            surface,
            new TestSteps(
                TimeSpan.FromSeconds(5),
                test: TimeSpan.FromSeconds(60),
                screenId: OperationContext.FirstScreen
            )
        );

        await keyboard.TypeAsync("héllo", new ElectronTypeOptions { Delay = TimeSpan.FromMilliseconds(100) });
        await keyboard.TypeAsync("héllo");
        await keyboard.TypeAsync("héllo", new ElectronTypeOptions { Delay = TimeSpan.Zero });

        Assert.Equal([TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)], timeouts);
    }
}
