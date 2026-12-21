// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.PacedTyping;

/// <summary>Upstream's <c>describe('screen.keyboard.type')</c> of <c>paced-typing.test.ts</c>.</summary>
public sealed class ScreenKeyboardTypeTests
{
    [Fact]
    public async Task Stops_a_paced_typing_between_characters_once_its_signal_aborts()
    {
        using var controller = new CancellationTokenSource();
        var keyboard = new TypingKeyboard(controller, 2);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PageTyping.TypeTextAsync(keyboard, "hunter2", 5, controller.Token)
        );
        Assert.Equal(["h", "u"], keyboard.Typed);
    }

    [Fact]
    public async Task Types_unpaced_text_in_one_call()
    {
        using var controller = new CancellationTokenSource();
        var keyboard = new TypingKeyboard(controller, 99);
        await PageTyping.TypeTextAsync(keyboard, "hello", 0, controller.Token);
        Assert.Equal(["hello"], keyboard.Typed);
    }

    /// <summary>A keyboard that records what each <c>type</c> was given, cancelling <c>controller</c> once <c>after</c> calls went out.</summary>
    private sealed class TypingKeyboard(CancellationTokenSource controller, int after) : IKeyboard
    {
        public List<string> Typed { get; } = [];

        public Task TypeAsync(string text, KeyboardTypeOptions? options = default)
        {
            Typed.Add(text);
            if (Typed.Count == after)
            {
                controller.Cancel();
            }

            return Task.CompletedTask;
        }

        public Task DownAsync(string key) => throw new NotSupportedException();

        public Task UpAsync(string key) => throw new NotSupportedException();

        public Task PressAsync(string key, KeyboardPressOptions? options = default) =>
            throw new NotSupportedException();

        public Task InsertTextAsync(string text) => throw new NotSupportedException();
    }
}
