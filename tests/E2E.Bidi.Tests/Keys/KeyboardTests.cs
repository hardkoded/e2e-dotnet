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
}
