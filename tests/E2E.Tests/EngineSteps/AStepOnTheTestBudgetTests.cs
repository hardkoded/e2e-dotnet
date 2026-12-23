// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineSteps;

/// <summary>
/// Upstream: packages/core/tests/unit/engine-steps.test.ts, <c>describe('a step on the test budget')</c>. A step whose
/// <c>timeout</c> names the test budget is handed the time left in the test, or the action timeout in a session with no
/// deadline, such as one <c>launch()</c> opened.
/// </summary>
public sealed class AStepOnTheTestBudgetTests
{
    private sealed class Gadget
    {
        public Func<Task> TestBudget { get; init; } = () => Task.CompletedTask;
    }

    /// <summary>An engine whose <c>Extend</c> adds what <paramref name="members"/> builds with its step factory to the context.</summary>
    private static EngineHandle Extended(Func<EngineStepFactory, object> members) =>
        EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fake",
                Version = "1",
                Platform = "fake",
                Observe = (_, _) =>
                    Task.FromResult(EngineHandleWrap.SnapshotOf(new Observation { Route = "/", Roots = [] })),
                Extend = (step, _) => new EngineExtension { Context = members(step) },
            }
        );

    private static Task<E2ESession> RuntimeAsync(EngineHandle engine, TimeSpan? testTimeout = null) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = engine,
                TestTitle = "a step on the test budget",
                CacheEnabled = false,
                TestTimeout = testTimeout ?? E2EDefaults.TestTimeout,
                ActionTimeout = E2EDefaults.ActionTimeout,
                AssertionTimeout = E2EDefaults.AssertionTimeout,
            }
        );

    private static T Read<T>(E2ESession session)
        where T : class => session.Context.Context!.Members<T>();

    /// <summary>An engine with one member, <c>gadget.testBudget</c>, a step whose <c>timeout</c> names the test budget.</summary>
    private static EngineHandle TestBudgetEngine(List<TimeSpan> budgets) =>
        Extended(step =>
        {
            var testBudget = step.Step<object?>(
                new EngineStepOptions { Name = "gadget.testBudget", Timeout = _ => EngineStepBudget.Test },
                call =>
                {
                    budgets.Add(call.Timeout);
                    return Task.FromResult<object?>(null);
                }
            );
            return new Gadget { TestBudget = () => testBudget() };
        });

    [Fact]
    public async Task Gets_the_action_timeout_in_a_session_with_no_deadline()
    {
        var budgets = new List<TimeSpan>();
        await using var session = await RuntimeAsync(TestBudgetEngine(budgets), testTimeout: Timeout.InfiniteTimeSpan);
        var gadget = Read<Gadget>(session);

        await gadget.TestBudget();

        Assert.Equal([E2EDefaults.ActionTimeout], budgets);
    }

    [Fact]
    public async Task Gets_what_is_left_of_test()
    {
        var budgets = new List<TimeSpan>();
        await using var session = await RuntimeAsync(TestBudgetEngine(budgets), testTimeout: TimeSpan.FromSeconds(60));
        var gadget = Read<Gadget>(session);

        await gadget.TestBudget();

        var budget = budgets.Single();
        Assert.True(budget > TimeSpan.FromSeconds(59), $"the budget was {budget}");
        Assert.True(budget <= TimeSpan.FromSeconds(60), $"the budget was {budget}");
    }
}
