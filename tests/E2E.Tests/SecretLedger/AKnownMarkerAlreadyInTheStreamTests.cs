// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Internal;

namespace E2E.Tests.SecretLedger;

/// <summary>Upstream's <c>describe('a known marker already in the stream')</c>, nested in <c>describe('StreamRedactor')</c>.</summary>
public sealed class AKnownMarkerAlreadyInTheStreamTests
{
    public static TheoryData<string, (string Name, string Value)[], string> TwoWriteShapes =>
        new()
        {
            {
                "a name with spaces, longer than the held tail, before a value starting with >",
                [("api key with long name", ">Zabcd"), ("c", "zabcdefgh1")],
                "xxxxx <secret:api key with long name>zabcdefgh1 tail tail"
            },
            {
                "a marker starting inside a complete one redact picks first",
                [("x<secret:a", "outerpass"), ($"a>{new string('q', 30)}", "unusedpass"), ("b", "q>Zab1x")],
                $"<secret:x<secret:a>{new string('q', 30)}>Zab1x tail tail tail"
            },
            {
                "a longer marker starting where a complete shorter one does",
                [("a", "abcdef1"), ($"a>{new string('Q', 20)}", "abcdefghijk2"), ("c", "QQ>Xyz"), ("d", "Xyzsecret9")],
                $"<secret:a>{new string('Q', 20)}>Xyzsecret9 tail tail tail"
            },
            {
                "an unfinished marker around a complete one",
                [("s", "AAAAAA"), ("a", "xxxxxx"), ("AAAAAA<secret:a>z", "yyyyyy")],
                "qqq<secret:AAAAAA<secret:a>z>qqq"
            },
            {
                "a name holding a line break",
                [("line\nbreak", ">Zabcd"), ("b", "zabcdefgh1")],
                "pad\n<secret:line\nbreak>zabcdefgh1 tail"
            },
        };

    public static TheoryData<string, string> RandomChunkingNames =>
        new()
        {
            { "a", "b" },
            { "api key with long name", "clé<1>" },
            { "line\nbreak", "b" },
            { "x<secret:a", $"a>{new string('q', 30)}" },
        };

    /// <summary>What <paramref name="text"/> streams to when it arrives in two writes, cut after <paramref name="split"/> characters.</summary>
    private static string Streamed(Redactor registered, string text, int split)
    {
        var stream = new StreamRedactor(registered);
        return stream.Push(text[..split]) + stream.Push(text[split..]) + stream.Flush();
    }

    /// <summary>A small seeded PRNG (mulberry32), so a failing chunking reproduces.</summary>
    private static Func<double> Seeded(int seed)
    {
        var state = seed;
        return () =>
        {
            state = unchecked(state + 0x6d2b79f5);
            var t = unchecked((int)Imul(state ^ (int)((uint)state >> 15), 1 | state));
            t = unchecked(t + (int)Imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
            return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296.0;
        };
    }

    private static uint Imul(int a, int b) => unchecked((uint)a * (uint)b);

    // `>Zabcd` matches `>zabcd` across the end of `<secret:a>` and the start of `b`, which `redact` never reads.
    [Fact]
    public void Keeps_the_cut_out_of_a_marker_a_value_starting_with_gt_runs_into()
    {
        var registered = Ledger.Of(("a", ">Zabcd"), ("b", "zabcdefgh1"));
        const string text = "<secret:a>zabcdefgh1 (end)";
        var stream = new StreamRedactor(registered);
        Assert.Equal("<secret:a><secret:b> (end)", stream.Push(text) + stream.Flush());
        Assert.Equal("<secret:a><secret:b> (end)", registered.Redact(text));
    }

    [Fact]
    public void Lets_a_finished_line_through_at_once_when_a_name_holds_a_line_break_but_no_marker_can_run_into_the_line()
    {
        var stream = new StreamRedactor(Ledger.Of(("team\nname", "0123456789")));
        Assert.Equal("READY\n", stream.Push("READY\n"));
    }

    // Each shape streams wrong on main at some split; every split must redact to what the whole text does.
    [Theory]
    [MemberData(nameof(TwoWriteShapes))]
    public void Redacts_every_two_write_split_like_the_whole_text(
        string shape,
        (string Name, string Value)[] entries,
        string text
    )
    {
        Assert.NotEmpty(shape);
        var registered = Ledger.Of(entries);
        for (var split = 1; split < text.Length; split++)
        {
            Assert.True(registered.Redact(text) == Streamed(registered, text, split), $"split at {split}");
        }
    }

    [Theory]
    [MemberData(nameof(RandomChunkingNames))]
    public void Redacts_any_chunking_of_text_with_markers_named_a_and_b_in_it_to_what_the_whole_text_redacts_to(
        string a,
        string b
    )
    {
        var registered = Ledger.Of((a, ">Zabcd"), (b, "zabcdefgh1"));
        string[] parts =
        [
            $"<secret:{a}>",
            $"<secret:{b}>",
            $"<secret:{a}",
            $"<secret:{b}",
            ">Zabcd",
            "zabcdefgh1",
            ">",
            "<",
            "z",
            "ab",
            " ",
            "\n",
            "<secret:",
        ];
        var random = Seeded(1423);
        for (var run = 0; run < 500; run++)
        {
            var length = 1 + (int)Math.Floor(random() * 12);
            var builder = new StringBuilder();
            for (var index = 0; index < length; index++)
            {
                builder.Append(parts[(int)Math.Floor(random() * parts.Length)]);
            }

            var text = builder.ToString();
            var stream = new StreamRedactor(registered);
            var output = new StringBuilder();
            for (var at = 0; at < text.Length; )
            {
                var size = 1 + (int)Math.Floor(random() * 24);
                var take = Math.Min(size, text.Length - at);
                output.Append(stream.Push(text.Substring(at, take)));
                at += size;
            }

            Assert.True(registered.Redact(text) == output + stream.Flush(), text);
        }
    }
}
