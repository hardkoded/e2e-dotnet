// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.MobileExperimental.Core;

// What a field did with the text that was typed into it, as far as its value tells. Upstream's `typing.rs`, which counts in
// Unicode scalar values, so this counts in runes.

internal enum KeptKind
{
    /// <summary>All of the text, or the form the app gives it.</summary>
    Whole,

    /// <summary>
    /// Either a form the app gives it, such as all lowercase, or what is left after keys or their Shift were lost. Typing it again
    /// into the emptied field tells: an app does the same twice.
    /// </summary>
    Unsure,

    /// <summary>
    /// Just what it held before. The app refused the text, or the keys did nothing, or the text looks the same in the form the app
    /// gives it. Only emptying the field first tells.
    /// </summary>
    Old,

    /// <summary>Its start, and what did not follow: the field is full, or lost the last keys.</summary>
    Start,

    /// <summary>Only some of it, or all of it in another order.</summary>
    Part,
}

/// <summary>What a field shows next to the text it should hold. Upstream's <c>Kept</c>: <see cref="Rest"/> goes with a start.</summary>
internal readonly record struct Kept(KeptKind Kind, string? Rest = null)
{
    public static Kept Whole { get; } = new(KeptKind.Whole);

    public static Kept Unsure { get; } = new(KeptKind.Unsure);

    public static Kept Old { get; } = new(KeptKind.Old);

    public static Kept Part { get; } = new(KeptKind.Part);

    public static Kept Start(string rest) => new(KeptKind.Start, rest);
}

internal static class Typing
{
    private const string Shifted = "!@#$%^&*()_+{}|:\"~<>?";
    private const string Plain = "1234567890-=[]\\;'`,./";

    // What is Alphabetic and no letter (marks, letter numbers, circled letters), in order: what Perl's \p{Alphabetic} matches
    // and \p{L} does not.
    private static readonly (int First, int Last)[] s_otherAlphabetic =
    [
        (0x0345, 0x0345),
        (0x05B0, 0x05BD),
        (0x05BF, 0x05BF),
        (0x05C1, 0x05C2),
        (0x05C4, 0x05C5),
        (0x05C7, 0x05C7),
        (0x0610, 0x061A),
        (0x064B, 0x0657),
        (0x0659, 0x065F),
        (0x0670, 0x0670),
        (0x06D6, 0x06DC),
        (0x06E1, 0x06E4),
        (0x06E7, 0x06E8),
        (0x06ED, 0x06ED),
        (0x0711, 0x0711),
        (0x0730, 0x073F),
        (0x07A6, 0x07B0),
        (0x0816, 0x0817),
        (0x081B, 0x0823),
        (0x0825, 0x0827),
        (0x0829, 0x082C),
        (0x08D4, 0x08DF),
        (0x08E3, 0x08E9),
        (0x08F0, 0x0903),
        (0x093A, 0x093B),
        (0x093E, 0x094C),
        (0x094E, 0x094F),
        (0x0955, 0x0957),
        (0x0962, 0x0963),
        (0x0981, 0x0983),
        (0x09BE, 0x09C4),
        (0x09C7, 0x09C8),
        (0x09CB, 0x09CC),
        (0x09D7, 0x09D7),
        (0x09E2, 0x09E3),
        (0x0A01, 0x0A03),
        (0x0A3E, 0x0A42),
        (0x0A47, 0x0A48),
        (0x0A4B, 0x0A4C),
        (0x0A51, 0x0A51),
        (0x0A70, 0x0A71),
        (0x0A75, 0x0A75),
        (0x0A81, 0x0A83),
        (0x0ABE, 0x0AC5),
        (0x0AC7, 0x0AC9),
        (0x0ACB, 0x0ACC),
        (0x0AE2, 0x0AE3),
        (0x0AFA, 0x0AFC),
        (0x0B01, 0x0B03),
        (0x0B3E, 0x0B44),
        (0x0B47, 0x0B48),
        (0x0B4B, 0x0B4C),
        (0x0B56, 0x0B57),
        (0x0B62, 0x0B63),
        (0x0B82, 0x0B82),
        (0x0BBE, 0x0BC2),
        (0x0BC6, 0x0BC8),
        (0x0BCA, 0x0BCC),
        (0x0BD7, 0x0BD7),
        (0x0C00, 0x0C04),
        (0x0C3E, 0x0C44),
        (0x0C46, 0x0C48),
        (0x0C4A, 0x0C4C),
        (0x0C55, 0x0C56),
        (0x0C62, 0x0C63),
        (0x0C81, 0x0C83),
        (0x0CBE, 0x0CC4),
        (0x0CC6, 0x0CC8),
        (0x0CCA, 0x0CCC),
        (0x0CD5, 0x0CD6),
        (0x0CE2, 0x0CE3),
        (0x0CF3, 0x0CF3),
        (0x0D00, 0x0D03),
        (0x0D3E, 0x0D44),
        (0x0D46, 0x0D48),
        (0x0D4A, 0x0D4C),
        (0x0D57, 0x0D57),
        (0x0D62, 0x0D63),
        (0x0D81, 0x0D83),
        (0x0DCF, 0x0DD4),
        (0x0DD6, 0x0DD6),
        (0x0DD8, 0x0DDF),
        (0x0DF2, 0x0DF3),
        (0x0E31, 0x0E31),
        (0x0E34, 0x0E3A),
        (0x0E4D, 0x0E4D),
        (0x0EB1, 0x0EB1),
        (0x0EB4, 0x0EB9),
        (0x0EBB, 0x0EBC),
        (0x0ECD, 0x0ECD),
        (0x0F71, 0x0F83),
        (0x0F8D, 0x0F97),
        (0x0F99, 0x0FBC),
        (0x102B, 0x1036),
        (0x1038, 0x1038),
        (0x103B, 0x103E),
        (0x1056, 0x1059),
        (0x105E, 0x1060),
        (0x1062, 0x1064),
        (0x1067, 0x106D),
        (0x1071, 0x1074),
        (0x1082, 0x108D),
        (0x108F, 0x108F),
        (0x109A, 0x109D),
        (0x16EE, 0x16F0),
        (0x1712, 0x1713),
        (0x1732, 0x1733),
        (0x1752, 0x1753),
        (0x1772, 0x1773),
        (0x17B6, 0x17C8),
        (0x1885, 0x1886),
        (0x18A9, 0x18A9),
        (0x1920, 0x192B),
        (0x1930, 0x1938),
        (0x1A17, 0x1A1B),
        (0x1A55, 0x1A5E),
        (0x1A61, 0x1A74),
        (0x1ABF, 0x1AC0),
        (0x1ACC, 0x1ACE),
        (0x1B00, 0x1B04),
        (0x1B35, 0x1B43),
        (0x1B80, 0x1B82),
        (0x1BA1, 0x1BA9),
        (0x1BAC, 0x1BAD),
        (0x1BE7, 0x1BF1),
        (0x1C24, 0x1C36),
        (0x1DE7, 0x1DF4),
        (0x2160, 0x2182),
        (0x2185, 0x2188),
        (0x24B6, 0x24E9),
        (0x2DE0, 0x2DFF),
        (0x3007, 0x3007),
        (0x3021, 0x3029),
        (0x3038, 0x303A),
        (0xA674, 0xA67B),
        (0xA69E, 0xA69F),
        (0xA6E6, 0xA6EF),
        (0xA802, 0xA802),
        (0xA80B, 0xA80B),
        (0xA823, 0xA827),
        (0xA880, 0xA881),
        (0xA8B4, 0xA8C3),
        (0xA8C5, 0xA8C5),
        (0xA8FF, 0xA8FF),
        (0xA926, 0xA92A),
        (0xA947, 0xA952),
        (0xA980, 0xA983),
        (0xA9B4, 0xA9BF),
        (0xA9E5, 0xA9E5),
        (0xAA29, 0xAA36),
        (0xAA43, 0xAA43),
        (0xAA4C, 0xAA4D),
        (0xAA7B, 0xAA7D),
        (0xAAB0, 0xAAB0),
        (0xAAB2, 0xAAB4),
        (0xAAB7, 0xAAB8),
        (0xAABE, 0xAABE),
        (0xAAEB, 0xAAEF),
        (0xAAF5, 0xAAF5),
        (0xABE3, 0xABEA),
        (0xFB1E, 0xFB1E),
        (0x10140, 0x10174),
        (0x10341, 0x10341),
        (0x1034A, 0x1034A),
        (0x10376, 0x1037A),
        (0x103D1, 0x103D5),
        (0x10A01, 0x10A03),
        (0x10A05, 0x10A06),
        (0x10A0C, 0x10A0F),
        (0x10D24, 0x10D27),
        (0x10EAB, 0x10EAC),
        (0x11000, 0x11002),
        (0x11038, 0x11045),
        (0x11073, 0x11074),
        (0x11080, 0x11082),
        (0x110B0, 0x110B8),
        (0x110C2, 0x110C2),
        (0x11100, 0x11102),
        (0x11127, 0x11132),
        (0x11145, 0x11146),
        (0x11180, 0x11182),
        (0x111B3, 0x111BF),
        (0x111CE, 0x111CF),
        (0x1122C, 0x11234),
        (0x11237, 0x11237),
        (0x1123E, 0x1123E),
        (0x11241, 0x11241),
        (0x112DF, 0x112E8),
        (0x11300, 0x11303),
        (0x1133E, 0x11344),
        (0x11347, 0x11348),
        (0x1134B, 0x1134C),
        (0x11357, 0x11357),
        (0x11362, 0x11363),
        (0x11435, 0x11441),
        (0x11443, 0x11445),
        (0x114B0, 0x114C1),
        (0x115AF, 0x115B5),
        (0x115B8, 0x115BE),
        (0x115DC, 0x115DD),
        (0x11630, 0x1163E),
        (0x11640, 0x11640),
        (0x116AB, 0x116B5),
        (0x1171D, 0x1172A),
        (0x1182C, 0x11838),
        (0x11930, 0x11935),
        (0x11937, 0x11938),
        (0x1193B, 0x1193C),
        (0x11940, 0x11940),
        (0x11942, 0x11942),
        (0x119D1, 0x119D7),
        (0x119DA, 0x119DF),
        (0x119E4, 0x119E4),
        (0x11A01, 0x11A0A),
        (0x11A35, 0x11A39),
        (0x11A3B, 0x11A3E),
        (0x11A51, 0x11A5B),
        (0x11A8A, 0x11A97),
        (0x11C2F, 0x11C36),
        (0x11C38, 0x11C3E),
        (0x11C92, 0x11CA7),
        (0x11CA9, 0x11CB6),
        (0x11D31, 0x11D36),
        (0x11D3A, 0x11D3A),
        (0x11D3C, 0x11D3D),
        (0x11D3F, 0x11D41),
        (0x11D43, 0x11D43),
        (0x11D47, 0x11D47),
        (0x11D8A, 0x11D8E),
        (0x11D90, 0x11D91),
        (0x11D93, 0x11D96),
        (0x11EF3, 0x11EF6),
        (0x11F00, 0x11F01),
        (0x11F03, 0x11F03),
        (0x11F34, 0x11F3A),
        (0x11F3E, 0x11F40),
        (0x12400, 0x1246E),
        (0x16F4F, 0x16F4F),
        (0x16F51, 0x16F87),
        (0x16F8F, 0x16F92),
        (0x16FF0, 0x16FF1),
        (0x1BC9E, 0x1BC9E),
        (0x1E000, 0x1E006),
        (0x1E008, 0x1E018),
        (0x1E01B, 0x1E021),
        (0x1E023, 0x1E024),
        (0x1E026, 0x1E02A),
        (0x1E08F, 0x1E08F),
        (0x1E947, 0x1E947),
        (0x1F130, 0x1F149),
        (0x1F150, 0x1F169),
        (0x1F170, 0x1F189),
    ];

    // What is Uppercase and no uppercase letter, in order: Perl's \p{Uppercase} less \p{Lu}.
    private static readonly (int First, int Last)[] s_otherUppercase =
    [
        (0x2160, 0x216F),
        (0x24B6, 0x24CF),
        (0x1F130, 0x1F149),
        (0x1F150, 0x1F169),
        (0x1F170, 0x1F189),
    ];

    private enum Kind
    {
        Letter,
        Digit,
        Space,
        Sign,
    }

    /// <summary><paramref name="old"/> is what the field held before, and empty for one that was cleared.</summary>
    public static Kept Kept(string shown, string old, string text)
    {
        if (shown == text)
        {
            return Core.Kept.Whole;
        }

        if (old.Length != 0 && shown == old)
        {
            return Core.Kept.Old;
        }

        // Keys that came late were taken for lost and typed again, so the end of the text is there twice.
        var isDoubled =
            shown.StartsWith(text, StringComparison.Ordinal)
            && text.EndsWith(shown[text.Length..], StringComparison.Ordinal)
            && !IsPadded(shown, text);
        if (isDoubled || KeepsOld(shown, old, text))
        {
            return Core.Kept.Unsure;
        }

        var rest = Runes(text);
        var shownRunes = Runes(shown);
        if (!shownRunes.All(rest.Remove))
        {
            return Changed(shown, text);
        }

        // A field for digits drops every space and sign, and a lost key is one of a kind that is still there.
        bool Takes(Rune rune) => shownRunes.Any(other => KindOf(other) == KindOf(rune));
        var missing = new List<Rune>();
        var (next, at) = (0, 0);
        foreach (var rune in text.EnumerateRunes())
        {
            if (next < shownRunes.Count && shownRunes[next] == rune)
            {
                next++;
            }
            else if (!Takes(rune))
            {
                missing.Add(rune);
            }
            else if (next >= shownRunes.Count)
            {
                return Core.Kept.Start(text[at..]);
            }
            else
            {
                return Core.Kept.Part;
            }

            at += rune.Utf16SequenceLength;
        }

        // One alone, or a letter or digit, can as well be a lost key as something the field drops.
        return missing.Count == 1 || missing.Any(IsAlphanumeric) ? Core.Kept.Unsure : Core.Kept.Whole;
    }

    /// <summary>Whether a field that shows this can have it from the text: its letters and digits are the text's, in their order.</summary>
    public static bool IsFormOf(string shown, string text)
    {
        var (seen, typed) = (LettersAndDigits(shown), LettersAndDigits(text));
        return seen.Count != 0 && Picked(seen, typed, Folded) is not null;
    }

    /// <summary>The text did not arrive whole, though it was typed slowly too.</summary>
    public static DriverFailure Incomplete(string label) =>
        DriverFailure
            .Engine(
                $"{label}: the field does not hold the text as it was typed, and did not when it was typed slowly either"
            )
            .WithHint("check what the field accepts, and fill it with that")
            .AsDelivered();

    /// <summary>The field shows what it did before, though it was to be emptied first.</summary>
    public static DriverFailure Refused(string label) =>
        new DriverFailure(
            DriverErrorCode.ElementNotActionable,
            $"{label}: the field kept the text it had, and did not take the new one"
        )
            .WithHint("check what the field accepts, and fill it with that")
            .AsDelivered();

    private static List<Rune> Runes(string text) => [.. text.EnumerateRunes()];

    // Rust's `is_alphabetic` and `is_uppercase` are Unicode's properties, which .NET's categories alone do not give.
    internal static bool IsAlphabetic(Rune rune) => Rune.IsLetter(rune) || Contains(s_otherAlphabetic, rune.Value);

    private static bool IsUppercase(Rune rune) => Rune.IsUpper(rune) || Contains(s_otherUppercase, rune.Value);

    private static bool Contains((int First, int Last)[] ranges, int value)
    {
        foreach (var (first, last) in ranges)
        {
            if (value <= last)
            {
                return value >= first;
            }
        }

        return false;
    }

    internal static bool IsAlphanumeric(Rune rune) => IsAlphabetic(rune) || Rune.IsNumber(rune);

    private static Kind KindOf(Rune rune) =>
        IsAlphabetic(rune) ? Kind.Letter
        : Rune.IsNumber(rune) ? Kind.Digit
        : Rune.IsWhiteSpace(rune) ? Kind.Space
        : Kind.Sign;

    /// <summary>What the key of a shifted character types on a US keyboard when its Shift is lost.</summary>
    private static Rune WithoutShift(Rune rune)
    {
        var at = rune.IsBmp ? Shifted.IndexOf((char)rune.Value, StringComparison.Ordinal) : -1;
        if (at >= 0)
        {
            return new Rune(Plain[at]);
        }

        return rune.IsAscii ? Rune.ToLowerInvariant(rune) : rune;
    }

    private static bool Folded(Rune shown, Rune typed) => Rune.ToLowerInvariant(shown) == Rune.ToLowerInvariant(typed);

    private static bool AsKeyed(Rune shown, Rune typed) => shown == typed || shown == WithoutShift(typed);

    /// <summary>Whether <paramref name="shown"/> is some of <paramref name="text"/> in its order, by what counts as the same character, and all pairs that differ.</summary>
    private static List<(Rune Shown, Rune Typed)>? Picked(
        IEnumerable<Rune> shown,
        List<Rune> text,
        Func<Rune, Rune, bool> same
    )
    {
        var changed = new List<(Rune, Rune)>();
        var next = 0;
        foreach (var rune in shown)
        {
            while (next < text.Count && !same(rune, text[next]))
            {
                next++;
            }

            if (next == text.Count)
            {
                return null;
            }

            var typed = text[next++];
            if (rune != typed)
            {
                changed.Add((rune, typed));
            }
        }

        return changed;
    }

    /// <summary>Whether both are one number with a fraction, which an app may write with more zeros: <c>1.00</c> for <c>1.0</c>.</summary>
    private static bool IsPadded(string shown, string text)
    {
        static double? Number(string value)
        {
            var start = 0;
            while (start < value.Length && !char.IsAsciiDigit(value[start]))
            {
                start++;
            }

            var trimmed = value[start..];
            var dot = trimmed.IndexOf('.', StringComparison.Ordinal);
            if (dot < 0)
            {
                return null;
            }

            var whole = trimmed[..dot].Replace(",", "", StringComparison.Ordinal);
            return double.TryParse(
                $"{whole}.{trimmed[(dot + 1)..]}",
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture,
                out var number
            )
                ? number
                : null;
        }

        return Number(text) is { } expected && Number(shown) == expected;
    }

    /// <summary>Whether a field still has its old text next to the new one or around it, so that nothing was selected.</summary>
    private static bool KeepsOld(string shown, string old, string text)
    {
        if (old.Length == 0)
        {
            return false;
        }

        bool IsTyped(string rest) => Picked(Runes(rest), Runes(text), AsKeyed) is not null;
        if (
            (shown.StartsWith(old, StringComparison.Ordinal) && IsTyped(shown[old.Length..]))
            || (shown.EndsWith(old, StringComparison.Ordinal) && IsTyped(shown[..^old.Length]))
        )
        {
            return true;
        }

        // Every place of the new text, none of them inside another, as Rust's `match_indices` finds them.
        var from = 0;
        while (from <= shown.Length && shown.IndexOf(text, from, StringComparison.Ordinal) is var at and >= 0)
        {
            if (old.StartsWith(shown[..at], StringComparison.Ordinal) && old[at..] == shown[(at + text.Length)..])
            {
                return true;
            }

            from = at + Math.Max(text.Length, 1);
        }

        return false;
    }

    private static List<Rune> LettersAndDigits(string text) => [.. text.EnumerateRunes().Where(IsAlphanumeric)];

    /// <summary>What to make of a text that has characters nobody typed.</summary>
    private static Kept Changed(string shown, string text)
    {
        if (Picked(Runes(shown), Runes(text), AsKeyed) is { } unshifted)
        {
            // An app may show capitals small, but none turns `@` into `2`.
            return unshifted.All(pair => IsAlphabetic(pair.Typed)) ? Core.Kept.Unsure : Core.Kept.Part;
        }

        if (HasOtherKeys(shown, text))
        {
            return Core.Kept.Part;
        }

        // The spaces and signs are the app's own, and it leaves out no letter or digit of the text. One with fewer of them than
        // the text may have lost a key.
        static int Marks(string value) => value.EnumerateRunes().Count(rune => !IsAlphanumeric(rune));
        var lacksMarks = Marks(shown) < Marks(text);
        var (seen, typed) = (LettersAndDigits(shown), LettersAndDigits(text));
        if (Picked(seen, typed, Folded) is { } changed)
        {
            return lacksMarks || seen.Count < typed.Count || changed.Any(pair => IsUppercase(pair.Typed))
                ? Core.Kept.Unsure
                : Core.Kept.Whole;
        }

        // A number or a date has more than one way to write it. Other text the app only adds to.
        return !typed.Any(IsAlphabetic) || Picked(typed, seen, Folded) is not null ? Core.Kept.Whole : Core.Kept.Part;
    }

    /// <summary>Whether a field shows what the keys type under another layout, key for key: <c>yebraß1-z</c> for <c>zebra-1/y</c>, or <c>&amp;é"</c> for <c>123</c>.</summary>
    private static bool HasOtherKeys(string shown, string text)
    {
        static bool HasDigits(string value) => value.EnumerateRunes().Any(Rune.IsNumber);
        // A `*` hides what was typed.
        static bool IsSign(Rune rune) =>
            rune.IsAscii && (Rune.IsPunctuation(rune) || Rune.IsSymbol(rune)) && rune.Value != '*';
        var hasLetters = text.EnumerateRunes().Any(IsAlphabetic);
        bool IsOther(Rune seen, Rune typed) =>
            seen != typed
            && ((IsSign(typed) && IsAlphabetic(seen)) || (hasLetters && !Rune.IsWhiteSpace(typed) && IsSign(seen)));
        var lostDigits =
            !hasLetters
            && HasDigits(text)
            && !HasDigits(shown)
            && shown.EnumerateRunes().Any(rune => IsAlphabetic(rune) || IsSign(rune));
        var (seenRunes, typedRunes) = (Runes(shown), Runes(text));
        return lostDigits
            || (seenRunes.Count == typedRunes.Count && seenRunes.Zip(typedRunes).Any(p => IsOther(p.First, p.Second)));
    }
}
