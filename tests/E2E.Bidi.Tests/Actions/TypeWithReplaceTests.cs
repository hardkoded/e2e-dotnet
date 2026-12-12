// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('type with replace')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class TypeWithReplaceTests
{
    private static Func<string, JsonElement[], Task<PageAnswer>> FocusedOp(bool selected) =>
        (name, args) =>
            Task.FromResult(
                PageAnswer.Value(
                    name != "focused" ? null
                    : args[0].GetString() == "takesText" ? true
                    : selected ? true
                    : null
                )
            );

    [Fact]
    public async Task Sends_no_key_when_focus_left_before_the_content_was_selected()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(FocusedOp(false), ActionsFixtures.NullValue);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.Bidi.Actions.TypeTextAsync(page.Tab, "new", true, ActionsFixtures.BudgetFor("type"))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Matches("did not keep keyboard focus", failure.Message);
        Assert.Empty(page.Inputs);
    }

    [Fact]
    public async Task Deletes_the_selection_then_types()
    {
        await using var page = await ActionsFixtures.ScriptedTabAsync(FocusedOp(true), ActionsFixtures.NullValue);
        await E2E.Bidi.Actions.TypeTextAsync(page.Tab, "new", true, ActionsFixtures.BudgetFor("type"));
        var keys = page
            .Inputs.Select(input =>
                input
                    .GetProperty("actions")
                    .EnumerateArray()
                    .SelectMany(source => source.GetProperty("actions").EnumerateArray())
                    .Select(each => $"{each.GetProperty("type").GetString()} {each.GetProperty("value").GetString()}")
                    .ToArray()
            )
            .ToArray();

        // U+E017 is the protocol's Delete key.
        Assert.Equal(2, keys.Length);
        Assert.Equal(["keyDown ", "keyUp "], keys[0]);
        Assert.Equal(["keyDown n", "keyUp n", "keyDown e", "keyUp e", "keyDown w", "keyUp w"], keys[1]);
    }
}
