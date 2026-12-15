// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Bidi.Tests.Keys;

/// <summary>Ported from <c>describe('Mouse')</c> in upstream's <c>packages/bidi/tests/unit/keys.test.ts</c>.</summary>
public sealed class MouseTests
{
    private static void AssertSame(string expected, JsonElement actual) =>
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual.GetRawText())),
            actual.GetRawText()
        );

    [Fact]
    public async Task Releases_modifiers_on_a_failed_batched_modified_click_before_rethrowing()
    {
        List<JsonElement> sent = [];
        await using var browser = await FakeBrowser.StartAsync(command =>
        {
            int count;
            lock (sent)
            {
                sent.Add(command.Params.Clone());
                count = sent.Count;
            }

            return count == 1
                ? FakeAnswer.Error("move target out of bounds", "out of bounds")
                : FakeAnswer.Success("{}");
        });
        var mouse = new Mouse(browser.Driver, () => "context");
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            mouse.ClickAsync(9999, 9999, MouseButton.Left, 1, ["", ""])
        );
        Assert.Contains("out of bounds", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, sent.Count);
        AssertSame(
            """
            {"context":"context","actions":[{"type":"key","id":"e2e-keyboard","actions":[
              {"type":"keyUp","value":""},
              {"type":"keyUp","value":""}]}]}
            """,
            sent[1]
        );
    }

    [Fact]
    public async Task Preserves_pressed_button_pressure_on_pointerMove_in_wheelAt()
    {
        List<JsonElement> sent = [];
        await using var browser = await FakeBrowser.StartAsync(command =>
        {
            lock (sent)
            {
                sent.Add(command.Params.Clone());
            }

            return FakeAnswer.Success("{}");
        });
        var mouse = new Mouse(browser.Driver, () => "context");
        await mouse.DownAsync(MouseButton.Left);
        await mouse.WheelAtAsync(20, 30, 0, 120);
        AssertSame(
            """
            {"context":"context","actions":[
              {"type":"pointer","id":"e2e-mouse","parameters":{"pointerType":"mouse"},"actions":[{"type":"pointerMove","x":20,"y":30,"origin":"viewport","pressure":0.5}]},
              {"type":"wheel","id":"e2e-wheel","actions":[{"type":"pause","duration":0},{"type":"scroll","x":20,"y":30,"deltaX":0,"deltaY":120,"origin":"viewport"}]}]}
            """,
            sent[1]
        );
    }
}
