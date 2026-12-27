// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using static E2E.MobileExperimental.Core.Typing;

namespace E2E.MobileExperimental.Tests.Core.Typing;

/// <summary>Upstream's <c>typing.rs</c> tests.</summary>
public sealed class TypingTests
{
    private static void All(Kept expected, params (string Shown, string Text)[] cases) =>
        Assert.All(cases, pair => Assert.Equal((pair, expected), (pair, Kept(pair.Shown, "", pair.Text))));

    [Fact]
    public void A_lost_key_is_told_from_a_full_field_and_from_the_form_an_app_gives_the_text()
    {
        All(
            E2E.MobileExperimental.Core.Kept.Whole,
            ("tester", "tester"),
            ("(555) 123", "555123"),
            ("NEW", "new"),
            ("555123", "(555) 123"),
            ("123", "1-2-3"),
            ("anna", "anna  ")
        );
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Start("56"), Kept("1234", "", "123456"));
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Start("45"), Kept("555123", "", "(555) 123-45"));
        All(
            E2E.MobileExperimental.Core.Kept.Part,
            ("tster", "tester"),
            ("ester", "tester"),
            ("tesetr", "tester"),
            ("124", "1234"),
            ("ab c", "a b c")
        );
    }

    [Fact]
    public void The_only_digit_space_or_sign_of_a_text_does_not_go_missing_unseen() =>
        All(
            E2E.MobileExperimental.Core.Kept.Unsure,
            ("user@example.com", "user1@example.com"),
            ("JohnSmith", "John Smith"),
            ("SHOUTIT", "shout it"),
            ("Hello", "Hello!"),
            ("123", "abc 1-2-3")
        );

    [Fact]
    public void Keys_that_were_typed_twice_are_not_taken_for_what_an_app_adds()
    {
        All(
            E2E.MobileExperimental.Core.Kept.Unsure,
            ("say \"hi\" nowhi\" now", "say \"hi\" now"),
            ("abcc", "abc"),
            ("100", "10"),
            ("1.2.00", "1.2.0"),
            ("1,000.55", "1,000.5")
        );
        All(
            E2E.MobileExperimental.Core.Kept.Whole,
            ("12 kg", "12"),
            ("1.00", "1.0"),
            ("$1.50", "$1.5"),
            ("$1,000.00", "$1,000.0")
        );
    }

    [Fact]
    public void Text_that_lost_its_shift_is_never_taken_for_the_form_an_app_gives_it()
    {
        All(
            E2E.MobileExperimental.Core.Kept.Unsure,
            ("ada", "Ada"),
            ("grace hopper", "Grace Hopper"),
            ("ada Lovelace", "Ada Lovelace"),
            ("ada", "A da")
        );
        All(
            E2E.MobileExperimental.Core.Kept.Part,
            ("ad", "Ada"),
            ("jane2shop.com", "jane@shop.com"),
            ("jane2shop.com", "Jane@Shop.com"),
            ("hi1", "Hi!"),
            ("a-b", "a_b")
        );
    }

    [Fact]
    public void The_keys_of_another_layout_are_no_form_an_app_gives_the_text()
    {
        All(
            E2E.MobileExperimental.Core.Kept.Part,
            ("yebraß1-z", "zebra-1/y"),
            ("wébrq)&!y", "zebra-1/y"),
            ("ㅋ듁ㅁ-1/ㅛ", "zebra-1/y"),
            ("ぜbらー1・y", "zebra-1/y"),
            ("httpsÖ--e2e.dev", "https://e2e.dev"),
            ("snake?case", "snake_case"),
            ("item(", "item5"),
            ("&é\"", "123"),
            ("1ß2", "1-2")
        );
        // What an app adds, and what it writes in its own way.
        All(
            E2E.MobileExperimental.Core.Kept.Whole,
            ("Ada Lovelace", "ada"),
            ("$1,000.00", "1000"),
            ("say “hi”", "say \"hi\""),
            ("hello-world", "hello world")
        );
        // A mask.
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Unsure, Kept("***", "", "a12"));
    }

    // .NET-only: the port keeps its own table of the marks that Rust counts as letters.
    [Fact]
    public void A_lost_vowel_mark_of_a_script_that_writes_vowels_as_marks_is_a_lost_letter() =>
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Part, Kept("กน ด", "", "กิน ดี"));

    // .NET-only, as the one above: Alphabetic symbols, and Uppercase characters that are no uppercase letters.
    [Fact]
    public void Circled_letters_are_letters_and_a_roman_numeral_has_a_case()
    {
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Part, Kept("c", "", "ⓐⓑc"));
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Unsure, Kept("ⅰ", "", "Ⅰ"));
    }

    [Fact]
    public void A_format_hides_neither_a_lost_key_nor_the_old_text()
    {
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Unsure, Kept("555-123", "", "5551234"));
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Unsure, Kept("$1,00", "", "1000"));
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Whole, Kept("555-1234", "", "5551234"));
        // A text of the app's own.
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Whole, Kept("Dec 24, 2026", "", "2026-12-24"));
        const string old = "grace hopper";
        foreach (var shown in new[] { "grace hopperAda", "grace hopperada", "Adagrace hopper", "grace Adahopper" })
        {
            Assert.Equal((shown, E2E.MobileExperimental.Core.Kept.Unsure), (shown, Kept(shown, old, "Ada")));
        }

        Assert.Equal(E2E.MobileExperimental.Core.Kept.Old, Kept(old, old, "Ada"));
        Assert.Equal(E2E.MobileExperimental.Core.Kept.Whole, Kept("Ada", old, "Ada"));
    }

    [Fact]
    public void An_old_text_that_came_back_is_told_from_a_new_one_in_the_same_form()
    {
        foreach (var (shown, text) in new[] { ("ADA", "ada"), ("555-1234", "5551234"), ("1234", "123456") })
        {
            Assert.True(IsFormOf(shown, text), $"{shown} of {text}");
        }

        foreach (var (shown, text) in new[] { ("12", "21"), ("34", "12"), ("Bob", "Ada"), ("-", "+") })
        {
            Assert.False(IsFormOf(shown, text), $"{shown} of {text}");
        }
    }
}
