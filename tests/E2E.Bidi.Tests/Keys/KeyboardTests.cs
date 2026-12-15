// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Keys;

/// <summary>Ported from <c>describe('Keyboard')</c> in upstream's <c>packages/bidi/tests/unit/keys.test.ts</c>.</summary>
public sealed class KeyboardTests
{
    /// <summary>A keyboard over a connection that answers every command with success.</summary>
    private static async Task<(FakeBrowser Browser, Keyboard Keys)> KeyboardAsync()
    {
        var browser = await FakeBrowser.StartAsync(_ => FakeAnswer.Success("{}"));
        return (browser, new Keyboard(browser.Driver, () => "context"));
    }

    [Fact]
    public async Task Holds_a_plain_modifier_while_either_side_of_it_is_down()
    {
        var (browser, keys) = await KeyboardAsync();
        await using var _ = browser;
        await keys.DownAsync("ShiftRight");
        Assert.True(keys.Holds("Shift"));
        Assert.False(keys.Holds("ShiftLeft"));
        await keys.UpAsync("ShiftRight");
        Assert.False(keys.Holds("Shift"));
    }

    [Fact]
    public async Task Forgets_a_held_key_once_a_press_released_it()
    {
        var (browser, keys) = await KeyboardAsync();
        await using var _ = browser;
        await keys.DownAsync("Shift");
        await keys.PressAsync("Shift");
        Assert.False(keys.Holds("Shift"));
    }

    [Fact]
    public async Task Forgets_a_held_key_once_typing_it_released_it()
    {
        var (browser, keys) = await KeyboardAsync();
        await using var _ = browser;
        await keys.DownAsync("a");
        await keys.TypeAsync("ab");
        Assert.False(keys.Holds("a"));
    }

    /// <summary>A keyboard over a connection that answers every command with success and keeps each command's parameters.</summary>
    private static async Task<(
        FakeBrowser Browser,
        Keyboard Keys,
        List<System.Text.Json.JsonElement> Sent
    )> RecordingAsync()
    {
        List<System.Text.Json.JsonElement> sent = [];
        var browser = await FakeBrowser.StartAsync(command =>
        {
            lock (sent)
            {
                sent.Add(command.Params.Clone());
            }

            return FakeAnswer.Success("{}");
        });
        return (browser, new Keyboard(browser.Driver, () => "context"), sent);
    }

    private static void AssertSame(string expected, System.Text.Json.JsonElement actual) =>
        Assert.True(
            System.Text.Json.Nodes.JsonNode.DeepEquals(
                System.Text.Json.Nodes.JsonNode.Parse(expected),
                System.Text.Json.Nodes.JsonNode.Parse(actual.GetRawText())
            ),
            actual.GetRawText()
        );

    [Fact]
    public async Task Batches_modifier_chords_into_one_input_performActions_call_and_skips_modifiers_already_held()
    {
        var (browser, keys, sent) = await RecordingAsync();
        await using var _ = browser;
        await keys.PressChordAsync("a", ["Control", "Shift"]);
        Assert.Single(sent);
        AssertSame(
            """
            {"context":"context","actions":[{"type":"key","id":"e2e-keyboard","actions":[
              {"type":"keyDown","value":"\uE009"},
              {"type":"keyDown","value":"\uE008"},
              {"type":"keyDown","value":"a"},
              {"type":"keyUp","value":"a"},
              {"type":"keyUp","value":"\uE008"},
              {"type":"keyUp","value":"\uE009"}]}]}
            """,
            sent[0]
        );
        await keys.DownAsync("Shift");
        await keys.PressChordAsync("a", ["Control", "Shift"]);
        Assert.Equal(3, sent.Count);
        AssertSame(
            """
            {"context":"context","actions":[{"type":"key","id":"e2e-keyboard","actions":[
              {"type":"keyDown","value":"\uE009"},
              {"type":"keyDown","value":"a"},
              {"type":"keyUp","value":"a"},
              {"type":"keyUp","value":"\uE009"}]}]}
            """,
            sent[2]
        );
        Assert.True(keys.Holds("Shift"));
    }

    [Fact]
    public async Task Deduplicates_resolved_modifier_key_codes_in_pressChord()
    {
        var (browser, keys, sent) = await RecordingAsync();
        await using var _ = browser;
        await keys.PressChordAsync("Enter", ["Meta", "MetaLeft"]);
        var only = Assert.Single(sent);
        AssertSame(
            """
            {"context":"context","actions":[{"type":"key","id":"e2e-keyboard","actions":[
              {"type":"keyDown","value":"\uE03D"},
              {"type":"keyDown","value":"\uE006"},
              {"type":"keyUp","value":"\uE006"},
              {"type":"keyUp","value":"\uE03D"}]}]}
            """,
            only
        );
    }
}
