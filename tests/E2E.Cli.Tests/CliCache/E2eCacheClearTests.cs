// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Cli.Tests.CliCache;

/// <summary><c>describe('e2e cache clear')</c> of upstream <c>tests/unit/cli-cache.test.ts</c>.</summary>
public sealed class E2eCacheClearTests : IDisposable
{
    private static readonly string A = new('a', 64);
    private static readonly string B = new('b', 64);
    private static readonly string C = new('c', 64);
    private static readonly string D = new('d', 64);

    private readonly CacheCli _cli = new();

    public void Dispose() => _cli.Dispose();

    [Fact]
    public void Clears_interrupted_replacements_whether_or_not_a_newer_recording_was_published()
    {
        _cli.Seed((A, CacheCli.Trace(null, null, 1)), (B, CacheCli.Trace(null, null, 1)));
        var a = CacheCli.RecordingName("step", A);
        var b = CacheCli.RecordingName("step", B);
        var interrupted = "." + a + ".replacing";
        File.Move(_cli.PathOf(a), _cli.PathOf(interrupted));
        File.Copy(_cli.PathOf(b), _cli.PathOf("." + b + ".replacing"));
        _cli.Invoke("ls");
        Assert.Contains(interrupted, _cli.Stdout, StringComparison.Ordinal);
        Assert.Contains("writes: " + interrupted, _cli.Stderr, StringComparison.Ordinal);
        _cli.Invoke("clear");
        Assert.Contains("cleared 3 file(s)", _cli.Stdout, StringComparison.Ordinal);
        Assert.Equal(["e2e.config.json"], _cli.Names(_cli.Root));
        Assert.Equal(0, _cli.ExitCode);
    }

    [Fact]
    public void Lists_and_counts_recovery_backups_and_leaves_them_in_place_when_clearing()
    {
        _cli.Seed((A, CacheCli.Trace(null, null, 1)));
        var active = CacheCli.RecordingName("step", A);
        var backup = active + ".0123456789abcdef.bak";
        File.Copy(_cli.PathOf(active), _cli.PathOf(backup));
        foreach (
            var (command, output) in new[]
            {
                ("ls", @"(?m)^TEST +TARGET +AGE +STEPS +FILE\r?$"),
                ("stats", @"(?m)^backups +1\r?$"),
                ("clear", @"cleared 1 file\(s\)"),
            }
        )
        {
            _cli.Invoke(command);
            Assert.Contains("Recovery backups", _cli.Stderr, StringComparison.Ordinal);
            Assert.Contains(backup, _cli.Stderr, StringComparison.Ordinal);
            Assert.Contains("delete the .bak files manually", _cli.Stderr, StringComparison.Ordinal);
            Assert.Matches(output, _cli.Stdout);
        }

        Assert.Equal([backup], _cli.Names(_cli.Store));
    }

    [Fact]
    public void Removes_edited_unreadable_and_legacy_entries_and_a_crashed_writers_temporary_file()
    {
        _cli.Seed((A, CacheCli.Trace(null, null, 1)));
        _cli.Edit(CacheCli.RecordingName("step", A));
        File.WriteAllText(_cli.PathOf(CacheCli.RecordingName("step", C)), "torn");
        File.WriteAllText(_cli.PathOf(C + ".json"), "{}");
        File.WriteAllText(_cli.PathOf(CacheCli.RecordingName("step", D) + ".0123456789abcdef.tmp"), "");
        File.WriteAllText(_cli.PathOf("." + CacheCli.RecordingName("step", D) + ".0123456789abcdef.previous"), "");
        _cli.Invoke("clear");
        Assert.Contains("cleared 5 file(s), 1 of them edited by hand,", _cli.Stdout, StringComparison.Ordinal);
        Assert.Equal(["e2e.config.json"], _cli.Names(_cli.Root));
    }

    [Fact]
    public void Leaves_files_the_runner_never_wrote_and_says_so()
    {
        Directory.CreateDirectory(_cli.Store);
        File.WriteAllText(_cli.PathOf("notes.md"), "keep me");
        const string writerLock = ".0123456789abcdef.lock";
        File.WriteAllText(_cli.PathOf(writerLock), "");
        _cli.Invoke("clear");
        Assert.Contains("notes.md", _cli.Stderr, StringComparison.Ordinal);
        Assert.Contains("Cache writer lock " + writerLock, _cli.Stderr, StringComparison.Ordinal);
        Assert.Equal([writerLock, "notes.md"], _cli.Names(_cli.Store));
    }

    [Fact]
    public void Clears_the_rest_and_exits_2_when_a_file_cannot_be_deleted()
    {
        _cli.Seed((A, CacheCli.Trace(null, null, 1)), (B, CacheCli.Trace(null, null, 1)));
        var stuck = CacheCli.RecordingName("step", A);
        _cli.Invoke(["clear"], env: null, delete: file =>
        {
            if (file.EndsWith(stuck, StringComparison.Ordinal))
            {
                throw new UnauthorizedAccessException("permission denied");
            }

            File.Delete(file);
        });
        Assert.Contains("cleared 1 file(s)", _cli.Stdout, StringComparison.Ordinal);
        Assert.Contains(
            $"could not be deleted and were left in place: {stuck} (EACCES)",
            _cli.Stderr,
            StringComparison.Ordinal
        );
        Assert.Equal([stuck], _cli.Names(_cli.Store));
        Assert.Equal(2, _cli.ExitCode);
    }

    [Fact]
    public void Has_nothing_to_clear_when_the_store_was_never_written()
    {
        _cli.Invoke("clear");
        Assert.Contains("no replay cache entries to clear", _cli.Stdout, StringComparison.Ordinal);
        Assert.Equal(0, _cli.ExitCode);
    }
}
