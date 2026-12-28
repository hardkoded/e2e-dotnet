// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace E2E.Tests.TraceStore;

/// <summary>
/// <c>describe('FileCacheStore')</c> of upstream <c>tests/unit/trace-store.test.ts</c>. Not ported: "accepts custom store provenance extensions
/// but rejects extra action and target fields" (a .NET <see cref="CacheEntry"/> cannot hold a field it does not declare).
/// </summary>
public sealed class FileCacheStoreTests : IDisposable
{
    private static readonly string Key = new('a', 64);

    private static readonly string FileName = "billing-upgrades-the-plan." + new string('a', 16) + ".replay.yaml";

    private readonly string _directory = CoreTests.TempCache();
    private readonly FileStepCache _store;

    public FileCacheStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _store = new FileStepCache(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private static CacheEntry Payload(
        string summary = "upgraded the plan",
        string? test = "tests/billing.e2e.ts::upgrades%20the%20plan"
    ) =>
        new()
        {
            Test = test,
            TargetId = "web",
            Summary = summary,
            Route = "/settings",
            Verify =
            [
                new ReplayCheck
                {
                    TestId = "receipt",
                    Check = "exact",
                    Expected = "Paid",
                },
            ],
            Actions =
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap button \"Upgrade\"",
                    Role = "button",
                    Name = "Upgrade",
                },
            ],
        };

    private string PathOf(string name) => Path.Combine(_directory, name);

    private string[] Names() =>
        [
            .. Directory
                .GetFileSystemEntries(_directory)
                .Select(path => Path.GetFileName(path))
                .Order(StringComparer.Ordinal),
        ];

    private string Recorded() => File.ReadAllText(PathOf(FileName));

    private static Action<string, string> Once(Action<string, string> first)
    {
        var called = false;
        return (source, destination) =>
        {
            if (called)
            {
                File.Move(source, destination);
                return;
            }

            called = true;
            first(source, destination);
        };
    }

    [Fact]
    public void Round_trips_one_entry_as_a_flat_YAML_file_named_for_its_test_and_key()
    {
        var entry = Payload();
        entry.Verify!.Add(
            new ReplayCheck
            {
                Role = "heading",
                Name = "Pro",
                Check = "visible",
            }
        );
        Assert.True(_store.Write(Key, entry) > 0);
        Assert.Equal([FileName], Names());
        var text = Recorded();
        Assert.Contains(
            "# Edit checks and steps here. Delete this file to record again.\n",
            text,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "\n\nverify:\n  - testId: receipt\n    check: exact\n    expected: Paid\n\n  - role: heading\n    name: Pro\n    check: visible\n\nsteps:\n  - name: tap\n",
            text,
            StringComparison.Ordinal
        );
        Assert.Contains("\nmetadata:\n  key: " + Key + "\n", text, StringComparison.Ordinal);
        Assert.DoesNotMatch("recordedFor|executor|instructionDigest|keyedBy", text);
        Assert.DoesNotMatch(@"[{}]", text);
        var read = _store.Read(Key);
        var stored = Assert.IsType<CacheEntry>(read.Entry);
        var action = Assert.Single(stored.Actions);
        Assert.Equal(("tap", "button", "Upgrade"), (action.Kind, action.Role, action.Name));
        Assert.Equal(entry.Verify, stored.Verify);
        Assert.Equal(("upgraded the plan", "/settings"), (stored.Summary, stored.Route));
        Assert.Equal(("tests/billing.e2e.ts::upgrades the plan", "web"), (stored.Test, stored.TargetId));
        Assert.False(read.Edited);
    }

    [Fact]
    public void Uses_portable_filenames_and_review_only_headers_for_assertion_and_gap_recordings()
    {
        var assertion = Payload(test: "tests/CON.ts");
        assertion.Actions = [];
        assertion.AssertionDigest = new string('c', 64);
        _store.Write(Key, assertion);
        var gap = Payload(test: "tests/lPt9.ts");
        gap.Actions =
        [
            new RecordedAction
            {
                Kind = "tool",
                Derived = DerivedReason.Date,
                Summary = "used a date",
            },
        ];
        gap.Verify = [];
        _store.Write(new string('b', 64), gap);
        var files = Names();
        Assert.Equal(
            ["step-con." + new string('a', 16) + ".replay.yaml", "step-lpt9." + new string('b', 16) + ".replay.yaml"],
            files
        );
        foreach (var file in files)
        {
            Assert.StartsWith(
                "# Review only. Delete this file to record again.\n",
                File.ReadAllText(PathOf(file)),
                StringComparison.Ordinal
            );
        }
    }

    // .NET-only: a session's test id is its plain title, which upstream's file-path rules must not cut.
    [Fact]
    public void Names_the_file_of_a_plain_title_by_the_whole_title()
    {
        _store.Write(Key, Payload(test: "Upgrades to v2.0 from /settings/billing"));
        Assert.Equal(["upgrades-to-v2-0-from-settings-billing." + new string('a', 16) + ".replay.yaml"], Names());
    }

    [Fact]
    public void Spells_letters_that_have_no_accent_to_strip_such_as_l_o_and_ss_in_the_filename()
    {
        var title = Uri.EscapeDataString("Zażółć gęślą jaźń: Straße, Køb æbler");
        _store.Write(Key, Payload(test: "tests/koszyk.e2e.ts::" + title));
        Assert.Equal(["koszyk-zazolc-gesla-jazn-strasse-kob-aebler." + new string('a', 16) + ".replay.yaml"], Names());
    }

    [Fact]
    public void Misses_on_an_absent_entry_and_rejects_a_malformed_key_hash()
    {
        Assert.Equal("no-entry", _store.Read(Key).Reason);
        Assert.Equal("invalid-entry", _store.Read("../escape").Reason);
        Assert.Null(_store.Write("../escape", Payload()));
    }

    [Fact]
    public void Fails_closed_on_unparseable_aliased_oversized_and_misnamed_recordings()
    {
        var store = new FileStepCache(_directory, 4_096, true);
        store.Write(Key, Payload());
        var recorded = Recorded();
        string[] cases =
        [
            "steps: [torn",
            recorded.Replace("summary: upgraded the plan", "summary: &summary upgraded the plan\nagain: *summary"),
            recorded.Replace("format: ", "format: !custom "),
            recorded + "pad: " + new string('x', 8_192) + "\n",
            recorded.Replace("key: " + Key, "key: " + new string('a', 16) + new string('b', 48)),
        ];
        foreach (var text in cases)
        {
            File.WriteAllText(PathOf(FileName), text);
            Assert.Equal("invalid-entry", store.Read(Key).Reason);
        }
    }

    [Fact]
    public void Ignores_a_JSON_entry_an_earlier_release_wrote_so_the_step_records_again()
    {
        File.WriteAllText(PathOf(Key + ".json"), """{ "schema": 2, "actions": [] }""");
        Assert.Equal("no-entry", _store.Read(Key).Reason);
        _store.Write(Key, Payload());
        Assert.Equal(new[] { FileName, Key + ".json" }.Order(StringComparer.Ordinal), Names());
    }

    [Fact]
    public void Names_the_field_and_the_broken_rule_in_a_hand_edited_check_without_printing_its_value()
    {
        _store.Write(Key, Payload());
        var recorded = Recorded();
        const string check = "  - testId: receipt\n    check: exact\n    expected: Paid\n";
        Assert.Contains(check, recorded, StringComparison.Ordinal);
        foreach (
            var (edited, reason) in new[]
            {
                (
                    check.Replace("Paid", "654321", StringComparison.Ordinal),
                    "verify[0].expected: must be a quoted string"
                ),
                (
                    check.Replace("exact", "exactly", StringComparison.Ordinal),
                    "verify[0].check: must be one of visible, hidden"
                ),
                (check + "    note: \"654321\"\n", "verify[0]: has an unknown field"),
                (
                    check.Replace("exact", "contains", StringComparison.Ordinal),
                    "verify: needs a positive check such as exact"
                ),
                (string.Concat(Enumerable.Repeat(check, 7)), "verify: must be a list of 1 to 6 checks"),
            }
        )
        {
            File.WriteAllText(PathOf(FileName), recorded.Replace(check, edited, StringComparison.Ordinal));
            var read = _store.Read(Key);
            Assert.Equal("invalid-entry", read.Reason);
            Assert.Contains(reason, read.Detail, StringComparison.Ordinal);
            Assert.True(read.Edited);
            Assert.DoesNotContain("654321", read.Detail, StringComparison.Ordinal);
        }
    }

    // .NET-only: upstream names every field its readActionTrace checks, but its tests only name a broken check.
    [Fact]
    public void Names_the_field_that_makes_a_hand_edited_recording_invalid()
    {
        var entry = Payload();
        entry.EndRoute = "/billing";
        _store.Write(Key, entry);
        var recorded = Recorded();
        var oversized = new string('x', Trace.MaxTraceInputChars + 1);
        var longSummary = new string('x', Trace.MaxTraceSummaryChars + 1);
        var cases = new (string Edited, string Field)[]
        {
            (
                recorded.Replace(
                    "summary: upgraded the plan",
                    "summary: \"" + longSummary + "\"",
                    StringComparison.Ordinal
                ),
                "invalid summary"
            ),
            (
                recorded.Replace("target: web", "target: \"   \"", StringComparison.Ordinal),
                "invalid provenance (test, target, actor, metadata.call, or metadata.repeat)"
            ),
            (
                recorded.Replace("startPath: /settings", "startPath: \"" + oversized + "\"", StringComparison.Ordinal),
                "invalid startPath"
            ),
            (
                recorded.Replace("endPath: /billing", "endPath: \"" + oversized + "\"", StringComparison.Ordinal),
                "invalid endPath"
            ),
            (
                recorded.Replace("verify:", "truncated: yes please\nverify:", StringComparison.Ordinal),
                "invalid truncated"
            ),
            (
                recorded.Replace(
                    "    summary: tap button \"Upgrade\"\n",
                    "    summary: tap button \"Upgrade\"\n    alertDigest: not-a-digest\n",
                    StringComparison.Ordinal
                ),
                "invalid steps[0].alertDigest"
            ),
            (
                recorded.Replace(
                    "    summary: tap button \"Upgrade\"\n",
                    "    summary: tap button \"Upgrade\"\n    onPath: \"\"\n",
                    StringComparison.Ordinal
                ),
                "invalid steps[0].onPath"
            ),
            (
                recorded
                    .Replace("summary: upgraded the plan", "summary: \"" + longSummary + "\"", StringComparison.Ordinal)
                    .Replace("expected: Paid", "expected: 654321", StringComparison.Ordinal),
                "invalid summary"
            ),
        };
        foreach (var (edited, field) in cases)
        {
            File.WriteAllText(PathOf(FileName), edited);
            var read = _store.Read(Key);
            Assert.Equal("invalid-entry", read.Reason);
            Assert.Contains(field, read.Detail, StringComparison.Ordinal);
            Assert.True(read.Edited);
        }
    }

    // .NET-only: YamlDotNet reads a whole number as a long, so the document check must still accept the repeat index.
    [Fact]
    public void Reads_a_recording_with_a_repeat_index()
    {
        var entry = Payload();
        entry.CallIndex = 1;
        Assert.NotNull(_store.Write(Key, entry));
        Assert.Equal(1, _store.Read(Key).Entry?.CallIndex);
    }

    // .NET-only: upstream names metadata.evidence and truncated, but its tests only name a broken check.
    [Fact]
    public void Names_metadata_evidence_when_an_assertion_recording_is_hand_edited()
    {
        var assertion = Payload();
        assertion.Actions = [];
        assertion.AssertionDigest = new string('c', 64);
        _store.Write(Key, assertion);
        var recorded = Recorded();
        var digest = new string('c', 64);
        var cases = new (string Edited, string Field)[]
        {
            (
                recorded.Replace("evidence: " + digest, "evidence: not-a-digest", StringComparison.Ordinal),
                "invalid metadata.evidence"
            ),
            (
                recorded.Replace("evidence: " + digest, "evidence:", StringComparison.Ordinal),
                "invalid metadata.evidence"
            ),
            (recorded.Replace("verify:", "truncated: true\nverify:", StringComparison.Ordinal), "invalid truncated"),
        };
        foreach (var (edited, field) in cases)
        {
            File.WriteAllText(PathOf(FileName), edited);
            var read = _store.Read(Key);
            Assert.Equal("invalid-entry", read.Reason);
            Assert.Contains(field, read.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Replays_a_hand_edited_recording_but_never_overwrites_or_evicts_it()
    {
        _store.Write(Key, Payload());
        var edited = Recorded().Replace("expected: Paid", "expected: Confirmed");
        File.WriteAllText(PathOf(FileName), edited);

        var read = _store.Read(Key);
        Assert.NotNull(read.Entry);
        Assert.True(read.Edited);
        Assert.Null(_store.Write(Key, Payload("recorded again")));
        Assert.Contains("kept", Assert.Throws<IOException>(() => _store.Delete(Key)).Message, StringComparison.Ordinal);
        Assert.Equal(edited, Recorded());

        File.WriteAllText(PathOf(FileName), "steps: [torn");
        Assert.Null(_store.Write(Key, Payload()));
        Assert.Contains("kept", Assert.Throws<IOException>(() => _store.Delete(Key)).Message, StringComparison.Ordinal);
        Assert.Equal("steps: [torn", Recorded());
    }

    [Theory]
    [InlineData("replace")]
    [InlineData("evict")]
    [InlineData("publish")]
    [InlineData("save during eviction")]
    public void Keeps_an_editor_save_racing_a_cache(string operation)
    {
        _store.Write(Key, Payload());
        var edited = Recorded().Replace("summary: upgraded the plan", "summary: hand-edited plan");
        _store.Rename = Once(
            (source, destination) =>
            {
                var late = operation is "publish" or "save during eviction";
                if (!late)
                {
                    File.WriteAllText(PathOf(FileName), edited);
                }

                File.Move(source, destination);
                if (late)
                {
                    File.WriteAllText(PathOf(FileName), edited);
                }
            }
        );
        if (operation is "evict" or "save during eviction")
        {
            Assert.Contains(
                "kept",
                Assert.Throws<IOException>(() => _store.Delete(Key)).Message,
                StringComparison.Ordinal
            );
        }
        else
        {
            Assert.Null(_store.Write(Key, Payload()));
        }

        Assert.Equal(edited, Recorded());
        Assert.Single(_store.Recordings());
    }

    [Fact]
    public void Notices_a_second_recording_and_a_writer_lock_added_between_reads()
    {
        _store.Write(Key, Payload());
        Assert.NotNull(_store.Read(Key).Entry);
        var other = PathOf("another-" + FileName);
        File.Copy(PathOf(FileName), other);
        Assert.Equal("invalid-entry", _store.Read(Key).Reason);
        Assert.Equal(
            ["invalid-entry", "invalid-entry"],
            _store.Recordings().Select(recording => recording.Read.Reason)
        );
        File.Delete(other);
        var writerLock = PathOf("." + Key[..16] + ".lock");
        File.Copy(PathOf(FileName), writerLock);
        var locked = _store.Read(Key);
        Assert.NotNull(locked.Entry);
        Assert.True(locked.Locked);
        Assert.Null(_store.Write(Key, Payload()));
        Assert.Contains(
            "writer lock",
            Assert.Throws<IOException>(() => _store.Delete(Key)).Message,
            StringComparison.Ordinal
        );
        File.Delete(writerLock);
        _store.Delete(Key);
        Assert.Equal("no-entry", _store.Read(Key).Reason);
    }

    [Fact]
    public void Retains_the_first_editor_save_in_a_backup_when_a_second_save_prevents_restoration()
    {
        _store.Write(Key, Payload());
        var original = Recorded();
        var first = original.Replace("summary: upgraded the plan", "summary: first edit");
        var second = original.Replace("summary: upgraded the plan", "summary: second edit");
        _store.Rename = Once(
            (source, destination) =>
            {
                File.WriteAllText(source, first);
                File.Move(source, destination);
                File.WriteAllText(source, second);
            }
        );
        Assert.Null(_store.Write(Key, Payload()));
        var backup = Names().Single(name => FileStepCache.StoreFileKind(name) == FileKind.Backup);
        Assert.Matches(@"\.replay\.yaml\.[0-9a-f]{16}\.bak\z", backup);
        Assert.Equal(first, File.ReadAllText(PathOf(backup)));
        Assert.Equal(second, Recorded());
        Assert.Equal([FileName], _store.Recordings().Select(recording => recording.Name));
    }

    [Fact]
    public void Reads_a_recording_moved_between_the_size_check_and_the_content_read()
    {
        _store.Write(Key, Payload());
        var replacing = "." + FileName + ".replacing";
        var moved = false;
        _store.SizeRead = _ =>
        {
            if (!moved)
            {
                moved = true;
                File.Move(PathOf(FileName), PathOf(replacing));
            }
        };
        Assert.Equal("upgraded the plan", _store.Read(Key).Entry?.Summary);
        Assert.Equal([replacing], Names());
    }

    [Fact]
    public void Lists_the_recovery_file_left_by_an_interrupted_writer_and_keeps_it_readable()
    {
        _store.Write(Key, Payload());
        var replacing = "." + FileName + ".replacing";
        File.Move(PathOf(FileName), PathOf(replacing));
        var recording = Assert.Single(_store.Recordings());
        Assert.Equal(replacing, recording.Name);
        Assert.NotNull(recording.Read.Entry);
        Assert.Null(_store.Write(Key, Payload()));
        Assert.Equal([replacing], Names());
    }

    [Fact]
    public void Keeps_the_displaced_recording_readable_and_blocks_a_second_writer_during_replacement()
    {
        _store.Write(Key, Payload());
        _store.Rename = Once(
            (source, destination) =>
            {
                File.Move(source, destination);
                File.WriteAllText(
                    destination,
                    File.ReadAllText(destination).Replace("summary: upgraded the plan", "summary: hand-edited plan")
                );
                var other = new FileStepCache(_directory);
                var read = other.Read(Key);
                Assert.NotNull(read.Entry);
                Assert.True(read.Edited);
                Assert.Null(other.Write(Key, Payload()));
            }
        );
        Assert.Null(_store.Write(Key, Payload()));
        var after = _store.Read(Key);
        Assert.NotNull(after.Entry);
        Assert.True(after.Edited);
    }

    [Fact]
    public void Retains_an_in_place_save_through_a_handle_held_across_two_replacements()
    {
        _store.Write(Key, Payload());
        using var editor = new FileStream(
            PathOf(FileName),
            FileMode.Append,
            FileAccess.Write,
            FileShare.ReadWrite | FileShare.Delete
        );
        Assert.NotNull(_store.Write(Key, Payload("updated")));
        var previous = Names().Single(name => name.EndsWith(".previous", StringComparison.Ordinal));
        Assert.NotNull(_store.Write(Key, Payload("updated again")));
        editor.Write("# manual change\n"u8);
        editor.Flush();
        Assert.Contains("# manual change", File.ReadAllText(PathOf(previous)), StringComparison.Ordinal);
        Assert.Equal("updated again", _store.Read(Key).Entry?.Summary);
    }

    [Fact]
    public void Rejects_an_edited_target_or_route_whose_misspelling_would_remove_a_replay_constraint()
    {
        var entry = Payload();
        entry.EndRoute = "/billing";
        _store.Write(Key, entry);
        var yaml = Recorded();
        string[] cases =
        [
            yaml.Replace("endPath:", "endpath:"),
            yaml.Replace("role: button", "role: button\n      withIn: trial"),
        ];
        foreach (var changed in cases)
        {
            File.WriteAllText(PathOf(FileName), changed);
            Assert.Equal("invalid-entry", _store.Read(Key).Reason);
            Assert.Null(_store.Write(Key, Payload()));
            Assert.Equal(changed, Recorded());
        }
    }

    [Fact]
    public void Does_not_count_reformatting_comments_or_converted_line_endings_as_an_edit()
    {
        _store.Write(Key, Payload());
        var reformatted =
            Recorded()
                .Replace("expected: Paid", "expected: \"Paid\" # formatted")
                .Replace("startPath: /billing", "startPath: \"/billing\"\n")
                .Replace("\n", "\r\n") + "\r\n# reviewed\r\n";
        File.WriteAllText(PathOf(FileName), reformatted);
        var read = _store.Read(Key);
        Assert.NotNull(read.Entry);
        Assert.False(read.Edited);
        Assert.NotNull(_store.Write(Key, Payload()));
    }

    [Fact]
    public void Writes_no_line_that_ends_in_whitespace_so_a_tool_that_trims_them_leaves_the_recording_unedited()
    {
        const string note = "Dear team, \n\t\nthanks for the long and detailed review ";
        var typed = Payload();
        typed.Instruction = "Fill in the form with these values: \n- name: Ada\n  ";
        typed.Actions =
        [
            new RecordedAction
            {
                Kind = "fill",
                Summary = "type into textbox \"Note\"",
                Role = "textbox",
                Name = "Note",
                Value = note,
            },
        ];
        _store.Write(Key, typed);
        Assert.DoesNotMatch(new Regex(@"[ \t]$", RegexOptions.Multiline), Recorded());
        Assert.Equal(note, Assert.Single(_store.Read(Key).Entry!.Actions).Value);
    }

    [Fact]
    public void Refuses_to_write_an_entry_over_its_byte_cap()
    {
        var store = new FileStepCache(_directory, 64, true);
        Assert.Null(store.Write(Key, Payload()));
        Assert.Equal("no-entry", store.Read(Key).Reason);
    }

    [Fact]
    public void Never_writes_when_not_writable()
    {
        var store = new FileStepCache(_directory, FileStepCache.MaxCacheWireBytes, false);
        Assert.Null(store.Write(Key, Payload()));
        Assert.Empty(Names());
    }

    [Fact]
    public void Reports_the_filesystem_code_and_cache_directory_advice_when_hard_links_are_unsupported()
    {
        var details = new List<string>();
        var step = new TraceStep { Index = 0, ReportWriteFailure = details.Add };
        var act = new PendingAct
        {
            Key = Key,
            Completion = step,
            Entry = Payload(),
            Completed = true,
            Verified = true,
        };
        _store.Link = (_, _) => throw new HardLinkException("ENOTSUP");

        var writes = E2ESession.Flush(_store, [act], preserve: false);

        Assert.Equal(CacheWrite.NotWritten, writes[step.Index]);
        Assert.Matches("ENOTSUP.*E2E_CACHE_DIR", Assert.Single(details));
        Assert.Empty(Names());
    }

    [Fact]
    public void Evicts_an_entry_on_delete_tolerating_absence_and_read_only_mode()
    {
        _store.Write(Key, Payload());
        _store.Delete(Key);
        Assert.Equal("no-entry", _store.Read(Key).Reason);
        _store.Delete(Key);
        var readOnly = new FileStepCache(_directory, FileStepCache.MaxCacheWireBytes, false);
        _store.Write(Key, Payload());
        readOnly.Delete(Key);
        Assert.NotNull(_store.Read(Key).Entry);
    }
}
