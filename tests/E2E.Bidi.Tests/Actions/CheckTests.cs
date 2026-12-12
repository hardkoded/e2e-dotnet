// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('check')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class CheckTests
{
    /// <summary>The answers of a page whose node is an unchecked checkbox, ready for a click at its centre, that the click replaces. Upstream's <c>replacedCheckbox</c>.</summary>
    private static Func<string, PageAnswer> ReplacedCheckbox()
    {
        var clicked = false;
        return name =>
        {
            if (clicked && name == "readChecked")
            {
                return PageAnswer.Exception("Node is detached: it is no longer in the document");
            }

            if (name == "readChecked")
            {
                clicked = true;
                return PageAnswer.Value(false);
            }

            return name switch
            {
                "isNativeRadio" => PageAnswer.Value(false),
                "checkEnabled" => PageAnswer.Value(new { ok = true }),
                "stableBox" => PageAnswer.Value(
                    new
                    {
                        box = new
                        {
                            x = 10,
                            y = 10,
                            width = 20,
                            height = 20,
                        },
                        moving = false,
                    }
                ),
                "metrics" => PageAnswer.Value(new { width = 800, height = 600 }),
                "hitTest" => PageAnswer.Value(new { ok = true }),
                _ => PageAnswer.Value(null),
            };
        };
    }

    private static NodeHome Home(E2E.Bidi.Tab tab) => new(tab, "top", "n1");

    [Fact]
    public async Task Fails_when_the_click_replaced_the_box_and_the_one_that_left_was_still_unchecked()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(ReplacedCheckbox(), () =>
            """{"type":"boolean","value":false}"""
        );
        var context = new ActionContext(".", _ => Home(page.Tab));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.Bidi.Actions.PerformOnNodeAsync(
                context,
                Home(page.Tab),
                new LocatorAction.Check(),
                ActionsFixtures.BudgetFor("check")
            )
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("left the page unchecked", failure.Message);
        Assert.Single(page.Inputs);
    }

    [Fact]
    public async Task Passes_when_the_box_that_left_was_checked_as_a_row_removed_once_done_is()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(ReplacedCheckbox(), () =>
            """{"type":"boolean","value":true}"""
        );
        var context = new ActionContext(".", _ => Home(page.Tab));
        await E2E.Bidi.Actions.PerformOnNodeAsync(
            context,
            Home(page.Tab),
            new LocatorAction.Check(),
            ActionsFixtures.BudgetFor("check")
        );
    }
}
