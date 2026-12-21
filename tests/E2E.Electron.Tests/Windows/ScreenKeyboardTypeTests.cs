// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Windows;

/// <summary>
/// Ported from <c>describe('screen.keyboard.type')</c> in upstream's <c>packages/electron/tests/unit/windows.test.ts</c>.
/// .NET-only: the port's <c>ElectronSurface</c> is sealed and upstream's test hands <c>createKeyboard</c> a fake surface that records
/// <c>call.timeoutMs</c>; here <see cref="ElectronSurface.InputHook"/> records the operation timeout <c>keyboard.type</c> hands its input,
/// and <see cref="Electron.Declared"/> records the step budget its fixture declares.
/// </summary>
public sealed class ScreenKeyboardTypeTests
{
    [Fact]
    public async Task Takes_the_test_timeout_when_it_is_paced_else_the_action_timeout()
    {
        var clock = new FakeTimeProvider();
        var engine = new LocatorEngine(
            new LocatorEngineOptions
            {
                Observe = _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
                Locate = (_, _, _) => Task.FromResult<IReadOnlyList<SemanticNode>>([]),
                Perform = (_, _, _, _) => Task.CompletedTask,
                Cancellation = () => CancellationToken.None,
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(5),
                Clock = clock,
            }
        );
        engine.BudgetDeadline = new Deadline(TimeSpan.FromSeconds(60), clock);
        var screen = new Screen(engine, () => { });
        var fixture = new EngineFixtureContext(screen, () =>
            OperationContext.Test with
            {
                Screen = OperationContext.FirstScreen,
            }
        );
        var surface = new ElectronSurface(ElectronOptionsResolver.Resolve(null));
        var timeouts = new List<TimeSpan?>();
        surface.InputHook = (_, operation, _) =>
        {
            timeouts.Add(operation.Timeout);
            return Task.CompletedTask;
        };
        var budgets = new List<EngineStepBudget>();
        var electron = new Electron(surface, () => fixture, TimeSpan.FromSeconds(5))
        {
            Declared = (_, budget) => budgets.Add(budget),
        };
        var keyboard = electron.Keyboard;

        await keyboard.TypeAsync("héllo", TimeSpan.FromMilliseconds(100));
        await keyboard.TypeAsync("héllo");
        await keyboard.TypeAsync("héllo", TimeSpan.Zero);

        Assert.Equal([TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5)], timeouts);
        Assert.Equal([EngineStepBudget.Test, EngineStepBudget.Action, EngineStepBudget.Action], budgets);
    }
}
