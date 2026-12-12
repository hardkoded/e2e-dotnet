// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Actions;

/// <summary>Ported from <c>describe('type')</c> in upstream's <c>packages/bidi/tests/unit/actions.test.ts</c>.</summary>
public sealed class TypeTests
{
    [Fact]
    public async Task Asks_the_frame_that_holds_focus_whether_it_takes_text()
    {
        var inputs = 0;
        await using var browser = await FakeBrowser.StartAsync(command =>
        {
            if (command.Method == "input.performActions")
            {
                Interlocked.Increment(ref inputs);
                return FakeAnswer.Success("{}");
            }

            var inFrame = command.Params.GetProperty("target").GetProperty("context").GetString() == "frame";
            var name =
                command.Params.TryGetProperty("arguments", out var arguments) && arguments.GetArrayLength() > 0
                    ? arguments[0].GetProperty("value").GetString()
                    : null;

            // The document of the tab holds focus in an iframe, and only the frame's own document has a field.
            var result =
                name != "focusedFrame"
                    ? $$$"""{"type":"string","value":"{{{inFrame.ToString().ToLowerInvariant()}}}"}"""
                : inFrame ? """{"type":"null"}"""
                : """{"type":"window","value":{"context":"frame"}}""";
            return FakeAnswer.Success($$$"""{"type":"success","result":{{{result}}},"realm":"r"}""");
        });
        var tab = new E2E.Bidi.Tab(browser.Driver, "top");
        tab.AddFrame("frame");
        await E2E.Bidi.Actions.TypeTextAsync(tab, "a", false, ActionsFixtures.BudgetFor("type"));
        Assert.Equal(1, Volatile.Read(ref inputs));
    }
}
