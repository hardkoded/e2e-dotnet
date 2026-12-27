// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.CliCache;

/// <summary><c>describe('e2e cache ls')</c> of upstream <c>tests/unit/cli-cache.test.ts</c>.</summary>
public sealed class E2eCacheLsTests : IDisposable
{
    private static readonly string A = new('a', 64);
    private static readonly string B = new('b', 64);
    private static readonly string C = new('c', 64);

    private readonly CacheCli _cli = new();

    public void Dispose() => _cli.Dispose();

    private string[] Lines() => [.. _cli.Stdout.TrimEnd().Split('\n').Select(line => line.TrimEnd('\r'))];

    [Fact]
    public void Prints_the_provenance_age_step_count_and_file_of_every_entry()
    {
        _cli.Seed(
            (A, CacheCli.Trace("tests/signup.e2e.ts::signs%20up", "web", 3)),
            (B, CacheCli.Trace("tests/billing.e2e.ts::upgrades", "safari", 1))
        );
        _cli.Invoke("ls");
        var lines = Lines();
        Assert.Equal(0, _cli.ExitCode);
        Assert.Matches(@"^TEST +TARGET +AGE +STEPS +FILE\z", lines[0]);
        Assert.Matches(
            @"^tests/billing\.e2e\.ts::upgrades +safari +<1m +1 +billing-upgrades\.b{16}\.replay\.yaml\z",
            lines[1]
        );
        Assert.Matches(
            @"^tests/signup\.e2e\.ts::signs up +web +<1m +3 +signup-signs-up\.a{16}\.replay\.yaml\z",
            lines[2]
        );
    }

    [Fact]
    public void Marks_a_recording_the_action_cap_cut_short()
    {
        var entry = CacheCli.Trace(null, null, 2);
        entry.Truncated = true;
        _cli.Seed((B, entry));
        _cli.Invoke("ls");
        Assert.Matches(@" 2 \(truncated\) +step\.b{16}\.replay\.yaml\z", Lines()[1]);
    }

    [Fact]
    public void Marks_a_recording_changed_by_hand()
    {
        _cli.Seed((B, CacheCli.Trace(null, null, 1)));
        _cli.Edit(CacheCli.RecordingName("step", B));
        _cli.Invoke("ls");
        Assert.Matches(@" step\.b{16}\.replay\.yaml \(edited\)\z", Lines()[1]);
    }

    [Theory]
    [InlineData("tests/中文.e2e.ts::passes", "passes", 2, 5)]
    [InlineData("tests/e\u0301.e2e.ts::passes", "e-passes", 2, 2)]
    [InlineData("tests/👩‍💻.e2e.ts::passes", "passes", 2, 3)]
    public void Aligns_columns_by_displayed_width(string testId, string slug, int padding, int asciiPadding)
    {
        const string asciiId = "tests/a.e2e.ts::passes";
        _cli.Seed((A, CacheCli.Trace(asciiId, "web", 1)), (B, CacheCli.Trace(testId, "web", 1)));
        _cli.Invoke("ls");
        var lines = Lines();
        Assert.Equal(0, _cli.ExitCode);
        Assert.Equal(3, lines.Length);
        Assert.Equal(
            asciiId + new string(' ', asciiPadding) + "web     <1m  1      " + CacheCli.RecordingName("a-passes", A),
            lines.Single(line => line.StartsWith(asciiId, StringComparison.Ordinal))
        );
        Assert.Equal(
            testId + new string(' ', padding) + "web     <1m  1      " + CacheCli.RecordingName(slug, B),
            lines.Single(line => line.StartsWith(testId, StringComparison.Ordinal))
        );
    }

    [Fact]
    public void Reports_an_empty_store_instead_of_failing()
    {
        _cli.Invoke("ls");
        Assert.Contains("no replay cache entries in", _cli.Stdout, StringComparison.Ordinal);
        Assert.Equal(0, _cli.ExitCode);
    }

    [Fact]
    public void Reports_the_location_of_invalid_YAML_without_printing_the_affected_line()
    {
        Directory.CreateDirectory(_cli.Store);
        var file = CacheCli.RecordingName("step", C);
        File.WriteAllText(_cli.PathOf(file), "steps: [private recording text");
        _cli.Invoke("ls");
        Assert.Contains("no replay cache entries in", _cli.Stdout, StringComparison.Ordinal);
        Assert.Contains("1 recording(s)", _cli.Stderr, StringComparison.Ordinal);
        Assert.Contains(file + ": invalid YAML at line 1, column ", _cli.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("private recording text", _cli.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public void Tells_a_JSON_entry_from_an_earlier_release_to_be_recorded_again()
    {
        Directory.CreateDirectory(_cli.Store);
        File.WriteAllText(_cli.PathOf(C + ".json"), "{}");
        _cli.Invoke("ls");
        Assert.Contains("1 JSON entry", _cli.Stderr, StringComparison.Ordinal);
        Assert.Contains("Record those steps again", _cli.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("cache clear", _cli.Stderr, StringComparison.Ordinal);
    }
}
