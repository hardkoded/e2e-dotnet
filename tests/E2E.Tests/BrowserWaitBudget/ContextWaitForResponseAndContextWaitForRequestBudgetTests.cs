// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using E2E.Engine;

namespace E2E.Tests.BrowserWaitBudget;

/// <summary><c>describe('context.waitForResponse and context.waitForRequest budget')</c> of upstream's <c>browser-wait-budget.test.ts</c>.</summary>
public sealed class ContextWaitForResponseAndContextWaitForRequestBudgetTests
{
    [Fact]
    public async Task Passes_the_configured_timeout_to_the_operation_guard_without_subtracting_the_wait_margin_first()
    {
        var budgets = new List<TimeSpan>();
        var session = DispatchProxy.Create<IBrowserSession, BudgetSession>();
        ((BudgetSession)(object)session).Budgets = budgets;
        var browser = new Browser(
            session,
            "web",
            "http://localhost:3000/",
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );

        var response = await Assert.ThrowsAsync<EngineException>(() =>
            browser.WaitForResponseAsync("**/never", TimeSpan.FromSeconds(1))
        );
        var request = await Assert.ThrowsAsync<EngineException>(() =>
            browser.WaitForRequestAsync("**/never", TimeSpan.FromSeconds(1))
        );

        Assert.Equal("ACTION_FAILED", response.Code);
        Assert.Equal("ACTION_FAILED", request.Code);
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)], budgets);
    }

    /// <summary>.NET-only: a recording stand-in for the session, since C# cannot spread a hand-made object over an interface.</summary>
    public class BudgetSession : DispatchProxy
    {
        public List<TimeSpan> Budgets { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name is "WaitForResponseAsync" or "WaitForRequestAsync")
            {
                Budgets.Add((TimeSpan)args![1]!);
                var result = targetMethod.ReturnType.GetGenericArguments()[0];
                return typeof(BudgetSession)
                    .GetMethod(nameof(Stopped), BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(result)
                    .Invoke(null, null);
            }

            throw new NotSupportedException(targetMethod?.Name);
        }

        private static Task<T> Stopped<T>() => Task.FromException<T>(new EngineException("ACTION_FAILED", "stopped"));
    }
}
