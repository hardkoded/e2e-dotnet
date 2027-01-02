// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using E2E.Engine.InPage;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;

namespace E2E.Electron.Tests.Actions;

/// <summary>Ported from <c>describe('check')</c> in upstream's <c>packages/electron/tests/unit/actions.test.ts</c>.</summary>
public sealed class CheckTests
{
    [Fact]
    public async Task Passes_when_the_last_read_before_the_deadline_finds_the_control_that_replaced_the_clicked_one_checked()
    {
        await CheckAfterReplacementAsync(isChecked: true, late: true);
    }

    [Fact]
    public async Task Counts_a_click_that_loads_another_document_as_done_and_reads_no_lookalike_control_in_the_new_document()
    {
        await CheckAfterReplacementAsync(isChecked: false, navigates: true);
        await CheckAfterReplacementAsync(isChecked: false, torn: true);
    }

    /// <summary>A check on a box the click replaces with another. Upstream's <c>checkAfterReplacement</c>.</summary>
    private static async Task CheckAfterReplacementAsync(
        bool isChecked,
        bool navigates = false,
        bool late = false,
        bool torn = false
    )
    {
        var clicked = false;
        var time = new MovedClock();
        PageTarget? page = null;
        page = new PageTarget(
            "1",
            AnsweringSession.Create(method =>
            {
                if (method == "Input.dispatchMouseEvent" && !clicked)
                {
                    clicked = true;
                    if (navigates)
                    {
                        page!.DocumentChanged();
                    }
                }

                return method == "Runtime.evaluate"
                    ? new JsonObject { ["result"] = new JsonObject { ["value"] = true } }
                    : new JsonObject();
            }),
            "file:///1.html"
        );
        var windows = new E2E.Electron.Windows();
        var window = windows.Add(page)!;
        windows.Show(0);
        var located = new ActionLocated(
            new NodeRef($"1.{page.Generation}.e1", ""),
            new LocatorExpression { Kind = "custom", Type = "selector" },
            _ =>
            {
                if (late)
                {
                    time.Moved = TimeSpan.FromSeconds(20);
                }

                return torn
                    ? Task.FromException<IReadOnlyList<NodeRef>>(
                        new InvalidOperationException("Execution context was destroyed.")
                    )
                    : Task.FromResult<IReadOnlyList<NodeRef>>([new NodeRef($"1.{page.Generation}.e2", "")]);
            }
        );
        var budget = new ElectronBudget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromSeconds(late ? 10 : 2) },
            "check",
            time
        );

        await ElectronActions.PerformOnNodeAsync(
            new ActionContext(new ReplacedBoxDevTools(isChecked, () => clicked), windows, "/", Located: located),
            window,
            1,
            new LocatorAction.Check(),
            budget
        );
    }

    /// <summary>The system clock and its timers, with a date the test can move. Upstream fakes <c>Date</c> alone.</summary>
    private sealed class MovedClock : TimeProvider
    {
        public TimeSpan Moved { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Moved;
    }

    private sealed class ReplacedBoxDevTools(bool isChecked, Func<bool> clicked) : DevTools
    {
        public override Task<int> FollowLabelAsync(PageTarget page, int backendNodeId) =>
            Task.FromResult(backendNodeId);

        public override Task<int> BackendNodeOfAsync(PageTarget page, string id) => Task.FromResult(2);

        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        )
        {
            object? answer = name switch
            {
                NodeOps.ReadChecked when backendNodeId == 2 => isChecked,
                NodeOps.ReadChecked when clicked() => throw new InvalidOperationException(
                    "No node with given id found"
                ),
                NodeOps.ReadChecked => false,
                NodeOps.CheckState => new { kind = "toggle", native = false },
                NodeOps.CheckEnabled => new { ok = true },
                NodeOps.WatchChecked => false,
                NodeOps.ProbeActionable => new { ok = true, point = new { x = 5, y = 5 } },
                NodeOps.ReadCheckedAsLeft => null,
                _ => throw new InvalidOperationException($"the test has no answer for {name}"),
            };
            return Task.FromResult(JsonSerializer.SerializeToElement(answer));
        }
    }
}
