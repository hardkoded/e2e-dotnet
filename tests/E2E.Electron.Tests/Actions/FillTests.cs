// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Electron.InPage;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronActions = E2E.Electron.Actions;
using ElectronBudget = E2E.Electron.Budget;
using WindowRegistry = E2E.Electron.Windows;

namespace E2E.Electron.Tests.Actions;

/// <summary>Ported from <c>describe('fill')</c> in upstream's <c>packages/electron/tests/unit/actions.test.ts</c>.</summary>
public sealed class FillTests
{
    /// <summary>A <see cref="DevTools"/> whose label names control 5 the first time it is followed and its replacement, node 9, from then on.</summary>
    private sealed class LabelledDevTools(List<(int Node, string Name)> calls) : DevTools
    {
        private static readonly Dictionary<string, JsonElement> Answers = new()
        {
            [NodeOps.CheckEditable] = JsonSerializer.SerializeToElement(new { ok = true }),
            [NodeOps.SetValue] = JsonSerializer.SerializeToElement<object?>(null),
            [NodeOps.SelectContents] = JsonSerializer.SerializeToElement("selected"),
        };

        // The label text, node 1, names control 5 when the fill starts. By any later read, the label names its replacement, node 9.
        private int _named = 5;

        public override Task<int> FollowLabelAsync(PageTarget page, int backendNodeId)
        {
            var answer = _named;
            _named = 9;
            return Task.FromResult(answer);
        }

        public override Task<JsonElement> CallOnAsync(
            PageTarget page,
            int backendNodeId,
            string name,
            params object?[] args
        )
        {
            calls.Add((backendNodeId, name));
            return Answers.TryGetValue(name, out var answer)
                ? Task.FromResult(answer)
                : throw new InvalidOperationException($"the test has no answer for {name}");
        }
    }

    [Fact]
    public async Task Checks_and_writes_only_the_control_that_a_label_names_when_fill_starts_not_a_control_that_the_label_later_names()
    {
        var calls = new List<(int Node, string Name)>();
        var devtools = new LabelledDevTools(calls);
        // The window's protocol session answers every command at once, with no accessibility nodes.
        var sent = new List<string>();
        var session = AnsweringSession.Create(method =>
        {
            lock (sent)
            {
                sent.Add(method);
            }

            return new JsonObject { ["nodes"] = new JsonArray() };
        });
        var window = new AppWindow(new PageTarget("1", session, "file:///1.html"), 1);
        var budget = new ElectronBudget(
            new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromSeconds(1) },
            "fill"
        );

        await ElectronActions.PerformOnNodeAsync(
            new ActionContext(devtools, new WindowRegistry(), "/"),
            window,
            1,
            new LocatorAction.Fill("Ada", false),
            budget
        );

        Assert.Equal([(5, NodeOps.CheckEditable), (5, NodeOps.SetValue), (5, NodeOps.SelectContents)], calls);
        Assert.Contains("Input.insertText", sent);
    }
}
