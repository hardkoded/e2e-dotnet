// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.InPage;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronActions = E2E.Electron.Actions;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Actions;

/// <summary>Ported from <c>describe('selectOption')</c> in upstream's <c>packages/electron/tests/unit/actions.test.ts</c>.</summary>
public sealed class SelectOptionTests
{
    /// <summary>The DevTools whose first read says the option is not enabled, and whose second read ends the call and hangs.</summary>
    private sealed class EndingDevTools(Action ending) : DevTools
    {
        public List<string> Called { get; } = [];

        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        )
        {
            Called.Add(name);
            if (Called.Count == 1)
            {
                return Task.FromResult(
                    JsonSerializer.SerializeToElement(new { ok = false, reason = "the option is not enabled" })
                );
            }

            ending();
            return new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously).Task;
        }
    }

    // .NET-only: upstream ends the call by aborting its signal with an EngineError OPERATION_TIMEOUT. A CancellationToken carries no reason, so
    // the call's TimeoutSignal cancels with its Signal, as CallBudget reads a timeout.
    [Fact]
    public async Task Says_why_an_option_could_not_be_selected_when_the_call_ends_during_a_later_check()
    {
        using var ending = new CancellationTokenSource();
        var devtools = new EndingDevTools(ending.Cancel);
        var window = new AppWindow(new PageTarget("1", AnsweringSession.Create(), "file:///1.html"), 1);
        var context = new ActionContext(devtools, new WindowRegistry(), "/");
        var operation = new OperationContext(OperationOrigin.Test)
        {
            Timeout = TimeSpan.FromSeconds(10),
            Signal = ending.Token,
            TimeoutSignal = ending.Token,
        };

        var selected = Budgets.WithBudgetAsync(operation, "selectOption", budget =>
            ElectronActions.PerformOnNodeAsync(
                context,
                window,
                1,
                new LocatorAction.Select(new SelectOption { Value = "Rush" }),
                budget
            )
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => selected);
        Assert.Equal(EngineErrorCodes.NotActionable, failure.Code);
        Assert.Contains("the option is not enabled", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(NodeOps.SelectOption, devtools.Called);
    }
}
