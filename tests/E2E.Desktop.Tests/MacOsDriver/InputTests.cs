// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/input.rs</c>.</summary>
public sealed class InputTests
{
    private const ulong FlagShift = 0x0002_0000;
    private const ulong FlagControl = 0x0004_0000;
    private const ulong FlagAlternate = 0x0008_0000;
    private const ulong FlagCommand = 0x0010_0000;

    private static (ushort, Rune)[] Table(params (ushort, char)[] entries) =>
        [.. entries.Select(entry => (entry.Item1, new Rune(entry.Item2)))];

    [Fact]
    public void Hands_out_input_ids_no_two_threads_share()
    {
        var threads = Enumerable
            .Range(0, 4)
            .Select(_ => Task.Run(() => Enumerable.Range(0, 1000).Select(_ => Runs.NextInputId()).ToList()))
            .ToList();
        var ids = threads.SelectMany(thread => thread.Result).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.DoesNotContain(0u, ids);
    }

    [Fact]
    public void Tells_Copy_and_Cut_from_other_shortcuts()
    {
        // Built by hand, as above: parsing a Command combo reads this Mac's keyboard layout.
        static Input.Combo Combo(char @base, ulong flags) =>
            new(new Input.Key(0, new Rune(@base), new Rune(@base)), flags);

        Assert.True(Combo('c', FlagCommand).WritesClipboard);
        Assert.True(Combo('x', FlagCommand).WritesClipboard);
        Assert.False(Combo('v', FlagCommand).WritesClipboard);
        // Copy Style and a Control-C are other commands.
        Assert.False(Combo('c', FlagCommand | FlagAlternate).WritesClipboard);
        Assert.False(Combo('c', FlagControl).WritesClipboard);
    }

    [Fact]
    public void Gives_a_typed_character_the_key_that_types_it_on_the_layout()
    {
        // A US layout's a and b keys, and their Shift layer; no key types an emoji.
        var us = Table((0, 'a'), (11, 'b'));
        var usShifted = Table((0, 'A'), (11, 'B'));
        Assert.Equal(((ushort)11, false), Input.KeyCode("b", us, usShifted));
        Assert.Equal(((ushort)0, false), Input.KeyCode("a", us, usShifted));
        Assert.Equal(((ushort)11, true), Input.KeyCode("B", us, usShifted));
        Assert.Equal(((ushort)0, false), Input.KeyCode("😀", us, usShifted));

        // French AZERTY types a on the key a US keyboard has for q.
        Assert.Equal(((ushort)12, false), Input.KeyCode("a", Table((12, 'a'), (0, 'q')), []));
    }

    [Fact]
    public void Sends_one_character_per_key_event_and_keeps_a_surrogate_pair_in_one()
    {
        var typed = Input.Pieces("12😀x");
        Assert.Equal(["1", "2", "😀", "x"], typed.Select(piece => Assert.IsType<Input.Piece.Text>(piece).Units));
        Assert.Equal(2, ((Input.Piece.Text)typed[2]).Units.Length);
    }

    [Fact]
    public void Presses_return_once_for_a_windows_line_break()
    {
        Assert.Equal(
            new Input.Piece[]
            {
                new Input.Piece.Text("a"),
                new Input.Piece.Return(),
                new Input.Piece.Text("b"),
                new Input.Piece.Return(),
                new Input.Piece.Text("c"),
                new Input.Piece.Return(),
                new Input.Piece.Text("d"),
                new Input.Piece.Tab(),
                new Input.Piece.Text("e"),
            },
            Input.Pieces("a\r\nb\nc\rd\te")
        );
    }

    [Fact]
    public void Types_the_shifted_character_of_a_shift_combo()
    {
        // No Command, Control, or Option combo: those read the machine's keyboard layout, which a test cannot count on.
        foreach (var (combo, typed) in new[] { ("shift+a", 'A'), ("A", 'A'), ("shift+1", '!'), ("a", 'a') })
        {
            var parsed = Input.ParseCombo(combo);
            Assert.Equal(new Rune(typed), parsed.Key.Character);
        }

        Assert.True(Input.ParseCombo("shift+a").HasShift);
        Assert.Equal(FlagShift, Input.ParseCombo("shift+a").Flags);

        // A lone capital types a capital; under Command, Control, or Option it is its key alone, as on the web.
        Assert.True(Input.ParseCombo("A").HasShift);
        Assert.False(Input.AddsShift(new Rune('A'), FlagCommand));
        Assert.False(Input.AddsShift(new Rune('A'), FlagControl));
        Assert.False(Input.AddsShift(new Rune('A'), FlagAlternate));
        Assert.False(Input.AddsShift(new Rune('a'), 0));
    }

    [Fact]
    public void Keeps_a_cancel_that_came_before_its_run_while_an_older_run_starts()
    {
        Runs.CancelInput(1_000_021);
        using var older = Runs.TypingRun.Start(1_000_020);
        using var cancelled = Runs.TypingRun.Start(1_000_021);
        Assert.False(older.Cancelled());
        Assert.True(cancelled.Cancelled());
    }

    [MacOnlyFact]
    public void Says_nothing_was_sent_when_typing_stops_before_its_first_key()
    {
        var later = Instant.After(TimeSpan.FromSeconds(60));

        // A pid no process has: nothing below may reach it.
        var route = Route.Process(-1);
        using var first = Runs.TypingRun.Start(null);
        var lost = Assert.Throws<Failure>(() =>
            Input.TypeText(
                "ab",
                route,
                first,
                later,
                () => throw Failure.Refused(Codes.ActionFailed, "lost the keyboard"),
                () => { }
            )
        );
        Assert.Equal(Delivery.NotDelivered, lost.Delivery);
        Runs.CancelInput(1_000_041);
        using var run = Runs.TypingRun.Start(1_000_041);
        var cancelled = Assert.Throws<Failure>(() => Input.TypeText("ab", route, run, later, () => { }, () => { }));
        Assert.Equal(Delivery.NotDelivered, cancelled.Delivery);
    }

    [MacOnlyFact]
    public void Calls_finished_once_for_empty_text()
    {
        var later = Instant.After(TimeSpan.FromSeconds(60));
        var finished = 0;

        // No text sends no key, and still answers once the wait for the last one ran.
        using var run = Runs.TypingRun.Start(null);
        Input.TypeText("", Route.Process(-1), run, later, () => { }, () => finished++);
        Assert.Equal(1, finished);
    }

    [Fact]
    public void Gives_the_menu_equivalent_of_a_command_shortcut_only()
    {
        // Built by hand, not parsed: parsing a Command combo reads this Mac's keyboard layout, and on AZERTY no key types 1
        // without Shift.
        static Input.Combo Combo(char? @base, ulong flags)
        {
            Rune? rune = @base is { } c ? new Rune(c) : null;
            return new Input.Combo(new Input.Key(0, rune, rune), flags);
        }

        Assert.Equal((new Rune('b'), 0L), Combo('b', FlagCommand).MenuEquivalent());
        Assert.Equal((new Rune('t'), Input.MenuShift), Combo('t', FlagCommand | FlagShift).MenuEquivalent());
        Assert.Equal((new Rune('1'), Input.MenuShift), Combo('1', FlagCommand | FlagShift).MenuEquivalent());
        Assert.Equal((new Rune(' '), 0L), Combo(' ', FlagCommand).MenuEquivalent());
        Assert.Equal((new Rune('w'), Input.MenuOption), Combo('w', FlagCommand | FlagAlternate).MenuEquivalent());
        Assert.Equal((new Rune('f'), Input.MenuControl), Combo('f', FlagCommand | FlagControl).MenuEquivalent());
        Assert.Null(Combo('b', FlagControl).MenuEquivalent());
        Assert.Null(Combo(null, FlagCommand).MenuEquivalent());

        // What parsing gives a key: its unshifted character, and none for a key that types none.
        Assert.Equal(new Rune('1'), Input.ParseCombo("shift+1").Key.Base);
        Assert.Equal(new Rune(' '), Input.ParseCombo("space").Key.Base);
        Assert.Null(Input.ParseCombo("cmd+left").Key.Base);
    }

    [Fact]
    public void Refuses_command_q_however_it_is_written()
    {
        foreach (var combo in new[] { "cmd+q", "command+Q", "meta+q" })
        {
            Assert.Throws<Failure>(() => Input.ParseCombo(combo));
        }

        // Control-Q is no quit; whether it resolves depends on the layout this Mac has. Resolving a key needs the macOS keyboard layout.
        if (OperatingSystem.IsMacOS())
        {
            try
            {
                Input.ParseCombo("ctrl+q");
            }
            catch (Failure failure)
            {
                Assert.NotEqual(Codes.PolicyDenied, failure.Code);
            }
        }
    }

    [Fact]
    public void Accumulates_exact_rounded_delta_across_small_interpolated_steps()
    {
        // 10 pt spread over 30 sub-pixel steps (0.333 pt each) must still sum to 10, not 0.
        var points = Mouse.Waypoints((100.0, 20.0), (110.0, 20.0), 30, true);
        var previous = 100.0;
        var total = 0L;
        foreach (var (x, _) in points)
        {
            total += Input.RoundedDelta(previous, x);
            previous = x;
        }

        Assert.Equal(10, total);
    }
}
