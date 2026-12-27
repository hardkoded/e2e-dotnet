// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using E2E.Internal;
using Recorder = E2E.Cache.TraceRecorder;

namespace E2E.Tests.TraceCacheConfig;

/// <summary><c>flushStagedTraces</c>: how an attempt claims and settles its cache keys.</summary>
public sealed class FlushStagedTracesTests
{
    private static readonly string KeyA = new('a', 64);
    private static readonly string KeyB = new('b', 64);

    [Fact]
    public void Writes_only_the_acts_the_settlement_confirmed_and_evicts_an_unconfirmed_trailing_one()
    {
        var store = new MemoryCache();
        store.Write(KeyB, Trace("stale trailing flow"));

        // Flush writes only acts the settlement marked verified; an unverified trailing act is withheld and evicted.
        E2ESession.Flush(
            store,
            [Recorded(KeyA, "one", verified: true), Recorded(KeyB, "two", verified: false)],
            preserve: false
        );

        Assert.Equal([KeyA], store.Entries.Keys);
    }

    [Fact]
    public void Writes_nothing_when_no_verification_step_ever_passed()
    {
        var store = new MemoryCache();

        E2ESession.Flush(store, [Recorded(KeyA, "unchecked", verified: false)], preserve: false);

        Assert.Empty(store.Entries);
    }

    /// <summary>
    /// Upstream's <c>passed</c> of <c>AttemptSettlement</c>: a passed attempt confirms every completed step, even when no check ran
    /// after it, and each staged kind settles as upstream does (<c>write</c> saved, <c>keep</c> kept).
    /// </summary>
    [Fact]
    public void Confirms_completed_steps_when_the_attempt_passed_and_keeps_or_evicts_by_staged_kind()
    {
        var store = new MemoryCache();
        store.Write(KeyB, Trace("replayed flow"));
        var context = new AgentCacheContext(CacheMode.ReadWrite, store, ReplayEligible: true, Strict: null)
        {
            Staged =
            [
                new PendingAct
                {
                    Key = KeyA,
                    Completed = true,
                    Entry = Trace("confirmed by the passed attempt"),
                    Completion = new TraceStep
                    {
                        Index = 1,
                        FirstCheck = 2,
                        CompletionOrder = 1,
                    },
                },
                new PendingAct
                {
                    Key = KeyB,
                    Completed = true,
                    ReadEntry = true,
                    ConsumedReplay = true,
                    ReplayedWhole = true,
                    Entry = store.Read(KeyB).Entry,
                    Step = Step(),
                    Completion = new TraceStep
                    {
                        Index = 3,
                        FirstCheck = 4,
                        CompletionOrder = 3,
                    },
                },
            ],
        };

        var writes = CacheContexts.SettleStagedTraces(
            context,
            new AttemptSettlement(LastVerifiedStepIndex: -1, ImplicatesUnconfirmed: true, Survived: [], Passed: true)
        );

        Assert.True(store.Entries.ContainsKey(KeyA));
        Assert.True(store.Entries.ContainsKey(KeyB));
        Assert.Equal(CacheWrite.Saved, writes[1]);
        Assert.Equal(CacheWrite.Kept, writes[3]);
    }

    /// <summary>An unconfirmed completed step is withheld as <c>unconfirmed</c> and a kept entry is evicted when the failure implicates it.</summary>
    [Fact]
    public void Withholds_unconfirmed_completed_steps_and_evicts_a_kept_entry_when_the_failure_implicates_them()
    {
        var store = new MemoryCache();
        store.Write(KeyB, Trace("replayed flow"));
        var context = new AgentCacheContext(CacheMode.ReadWrite, store, ReplayEligible: true, Strict: null)
        {
            Staged =
            [
                new PendingAct
                {
                    Key = KeyA,
                    Completed = true,
                    Entry = Trace("unconfirmed write"),
                    Completion = new TraceStep { Index = 1, CompletionOrder = 1 },
                },
                new PendingAct
                {
                    Key = KeyB,
                    Completed = true,
                    ReadEntry = true,
                    ConsumedReplay = true,
                    ReplayedWhole = true,
                    Entry = store.Read(KeyB).Entry,
                    Step = Step(),
                    Completion = new TraceStep
                    {
                        Index = 3,
                        FirstCheck = 4,
                        CompletionOrder = 3,
                    },
                },
            ],
        };

        var writes = CacheContexts.SettleStagedTraces(
            context,
            new AttemptSettlement(LastVerifiedStepIndex: 0, ImplicatesUnconfirmed: true, Survived: [], Passed: false)
        );

        Assert.False(store.Entries.ContainsKey(KeyA));
        Assert.False(store.Entries.ContainsKey(KeyB));
        Assert.Equal(CacheWrite.Unconfirmed, writes[1]);
        Assert.Equal(CacheWrite.Evicted, writes[3]);
    }

    [Fact]
    public void Confirms_traces_followed_by_a_later_passed_verification_and_evicts_the_implicated_one()
    {
        var store = new MemoryCache();
        store.Write(KeyB, Trace("stale good flow"));

        E2ESession.Flush(
            store,
            [Recorded(KeyA, "confirmed", verified: true), Recorded(KeyB, "implicated", verified: false)],
            preserve: false
        );

        Assert.True(store.Entries.ContainsKey(KeyA));
        Assert.False(store.Entries.ContainsKey(KeyB));
    }

    [Fact]
    public void Leaves_a_confirmed_kept_entry_exactly_as_stored_and_evicts_an_unconfirmed_one()
    {
        var store = new MemoryCache();
        store.Write(KeyA, Trace("replayed flow"));
        store.Write(KeyB, Trace("replayed flow"));
        var stored = store.Entries[KeyA];

        E2ESession.Flush(
            store,
            [Kept(KeyA, store, verified: true), Kept(KeyB, store, verified: false)],
            preserve: false
        );

        // The same bytes: a replay is not a rewrite.
        Assert.Same(stored, store.Entries[KeyA]);
        Assert.False(store.Entries.ContainsKey(KeyB));
    }

    [Fact]
    public void Does_not_report_default_store_eviction_when_the_entry_directory_denies_deletion()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            // A directory mode does not deny deletion to root or on Windows.
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-cache-delete-").FullName;
        try
        {
            var store = new FileStepCache(directory);
            store.Write(KeyB, Trace("stale trailing flow"));
            var entryPath = Path.Combine(directory, $"{KeyB}.json");
            var before = File.ReadAllText(entryPath);
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);

            var writes = E2ESession.Flush(store, [Kept(KeyB, store, verified: false, stepIndex: 3)], preserve: false);

            Assert.Equal(before, File.ReadAllText(entryPath));
            Assert.Equal(CacheWrite.Unconfirmed, writes[3]);
            store.Delete(new string('c', 64));
        }
        finally
        {
            File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Deletes_nothing_without_throwing_when_the_default_store_has_no_such_entry_or_directory()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-cache-absent-").FullName;
        try
        {
            new FileStepCache(directory).Delete(new string('c', 64));
            new FileStepCache(Path.Combine(directory, "missing")).Delete(new string('c', 64));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Does_not_report_an_eviction_when_a_custom_store_rejects_deletion_and_still_settles_other_entries()
    {
        var store = new MemoryCache { DeleteFails = true };
        store.Write(KeyB, Trace("replayed flow"));
        var stored = store.Entries[KeyB];

        var writes = E2ESession.Flush(
            store,
            [
                Kept(KeyB, store, verified: false, stepIndex: 3),
                Recorded(KeyA, "confirmed", verified: true, stepIndex: 1),
            ],
            preserve: false
        );

        Assert.Equal(stored, store.Entries[KeyB]);
        Assert.Equal(CacheWrite.Unconfirmed, writes[3]);
        Assert.Equal(CacheWrite.Saved, writes[1]);
        Assert.True(store.Entries.ContainsKey(KeyA));
    }

    [Fact]
    public void Reports_a_new_recording_as_unconfirmed_when_a_custom_store_rejects_its_deletion()
    {
        var store = new MemoryCache { DeleteFails = true };

        var writes = E2ESession.Flush(
            store,
            [Recorded(KeyA, "unconfirmed", verified: false, stepIndex: 3)],
            preserve: false
        );

        Assert.Equal([KeyValuePair.Create(3, CacheWrite.Unconfirmed)], writes);
    }

    [Fact]
    public void Completes_the_provenance_of_a_confirmed_kept_entry_recorded_before_the_occurrence_fields_and_nothing_else()
    {
        var store = new MemoryCache();
        var recorded = Trace("open billing");
        recorded.Engine = null;
        recorded.ParamsDigest = null;
        recorded.CallIndex = null;
        recorded.Agent = null;
        store.Write(KeyA, recorded);

        E2ESession.Flush(store, [Kept(KeyA, store, verified: true)], preserve: false);

        var expected = Trace("open billing");
        Assert.Equal(JsonSerializer.Serialize(expected), store.Entries[KeyA]);
    }

    [Fact]
    public void Writes_the_identity_digest_into_a_confirmed_kept_entry_that_cut_a_long_test_id_before_entries_kept_one()
    {
        var store = new MemoryCache();
        var step = Step();
        step.Test += new string('x', 400);
        var recordedFor = Recorder.RecordedProvenance(step, text => text);
        Assert.Matches("^[a-f0-9]{64}$", recordedFor.IdentityDigest);
        var legacy = Trace("replayed flow");
        legacy.SetStep(recordedFor);
        legacy.IdentityDigest = null;
        store.Write(KeyA, legacy);

        E2ESession.Flush(store, [KeptFor(KeyA, store, recordedFor)], preserve: false);

        Assert.Equal(recordedFor.IdentityDigest, store.Read(KeyA).Entry!.IdentityDigest);
    }

    [Fact]
    public void Leaves_a_confirmed_kept_entry_that_already_keeps_the_steps_identity_digest_exactly_as_stored()
    {
        var store = new MemoryCache();
        var step = Step();
        step.Test += new string('x', 400);
        var recordedFor = Recorder.RecordedProvenance(step, text => text);
        Assert.Matches("^[a-f0-9]{64}$", recordedFor.IdentityDigest);
        var entry = Trace("replayed flow");
        entry.SetStep(recordedFor);
        store.Write(KeyA, entry);
        var stored = store.Entries[KeyA];

        var writes = E2ESession.Flush(store, [KeptFor(KeyA, store, recordedFor, stepIndex: 1)], preserve: false);

        Assert.Same(stored, store.Entries[KeyA]);
        Assert.Equal(CacheWrite.Kept, writes[1]);
    }

    [Fact]
    public void Replaces_the_identity_digest_of_a_confirmed_kept_entry_whose_names_redact_differently_now()
    {
        var store = new MemoryCache();
        var step = Step();
        step.Test += new string('x', 400) + " as hunter2";
        var entry = Trace("replayed flow");
        entry.SetStep(Recorder.RecordedProvenance(step, text => text));
        store.Write(KeyA, entry);
        var recordedFor = Recorder.RecordedProvenance(step, Redactor.For([("password", "hunter2")]).Redact);

        E2ESession.Flush(store, [KeptFor(KeyA, store, recordedFor)], preserve: false);

        Assert.Equal(recordedFor.IdentityDigest, store.Read(KeyA).Entry!.IdentityDigest);
        Assert.NotEqual(entry.IdentityDigest, recordedFor.IdentityDigest);
    }

    [Fact]
    public void Drops_the_identity_digest_of_a_confirmed_kept_entry_whose_names_no_longer_need_one()
    {
        var store = new MemoryCache();
        var step = Step();
        step.Test = new string('x', 290) + "hunter2";
        var recorded = Recorder.RecordedProvenance(step, Redactor.For([("password", "hunter2")]).Redact);
        Assert.Matches("^[a-f0-9]{64}$", recorded.IdentityDigest);
        var entry = Trace("replayed flow");
        entry.SetStep(recorded);
        store.Write(KeyA, entry);
        var recordedFor = Recorder.RecordedProvenance(step, text => text);

        E2ESession.Flush(store, [KeptFor(KeyA, store, recordedFor)], preserve: false);

        Assert.Null(store.Read(KeyA).Entry!.IdentityDigest);
    }

    [Fact]
    public void Writes_what_was_confirmed_and_leaves_every_unconfirmed_entry_as_stored_when_the_failure_implicates_nothing()
    {
        var keyC = new string('c', 64);
        var store = new MemoryCache();
        store.Write(KeyB, Trace("recorded flow"));
        store.Write(keyC, Trace("recorded flow"));
        var stored = store.Entries[KeyB];

        E2ESession.Flush(
            store,
            [
                Recorded(KeyA, "confirmed", verified: true),
                Recorded(KeyB, "re-recorded, unconfirmed", verified: false),
                Kept(keyC, store, verified: false),
            ],
            preserve: true
        );

        Assert.True(store.Entries.ContainsKey(KeyA));
        Assert.Equal(stored, store.Entries[KeyB]);
        Assert.Equal(stored, store.Entries[keyC]);
    }

    [Fact]
    public void Invalidates_later_acts_when_an_earlier_prompt_or_parameter_changes()
    {
        static string Payment(string instruction, int quantity)
        {
            var context = Fresh();
            var agent = new ResolvedAgent { Name = "buyer" };
            context.ClaimKey(
                instruction,
                new Dictionary<string, object?> { ["quantity"] = quantity },
                agent,
                out _,
                out _
            );
            context.ClaimKey("open cart", null, agent, out _, out _);
            return context.ClaimKey("pay", null, agent, out _, out _);
        }

        Assert.Equal(Payment("add mugs", 3), Payment("add mugs", 3));
        Assert.NotEqual(Payment("add mugs", 3), Payment("add mugs", 4));
        Assert.NotEqual(Payment("add mugs", 3), Payment("add books", 3));
    }

    [Fact]
    public void Claims_a_key_per_agent_and_per_agent_context_so_one_agent_never_replays_anothers_recording()
    {
        var buyer = Claim(Fresh(), "buyer", null);
        var admin = Claim(Fresh(), "admin", null);
        var monthly = Claim(Fresh(), "buyer", "Monthly");

        Assert.Equal(3, new HashSet<string> { buyer, admin, monthly }.Count);
        Assert.Equal(buyer, Claim(Fresh(), "buyer", null));

        // The previous act's key chains into this one, so an earlier prompt or parameter change invalidates it.
        var shared = Fresh();
        Claim(shared, "admin", null);
        var following = shared.ClaimKey(
            "approve the order",
            null,
            new ResolvedAgent { Name = "buyer" },
            out var followingCallIndex,
            out _
        );
        Assert.Equal(0, followingCallIndex);
        Assert.NotEqual(buyer, following);
    }

    [Fact]
    public void Claims_distinct_key_hashes_per_occurrence_of_the_same_signature()
    {
        var scope = Fresh();
        var agent = new ResolvedAgent { Name = "default" };

        var first = scope.ClaimKey("open billing", null, agent, out _, out _);
        var repeat = scope.ClaimKey("open billing", null, agent, out _, out _);
        var other = scope.ClaimKey(
            "open billing",
            new Dictionary<string, object?> { ["fast"] = true },
            agent,
            out _,
            out _
        );

        Assert.Matches("^[a-f0-9]{64}$", first);
        Assert.NotEqual(first, repeat);
        Assert.NotEqual(first, other);
    }

    private static CacheEntry Trace(string summary)
    {
        var entry = Step();
        entry.Instruction = summary;
        entry.Route = "/";
        entry.EndRoute = "/customers";
        entry.Actions = [new RecordedAction { Kind = "navigate", Url = "/customers" }];
        entry.Verify = [new ReplayCheck { Text = "Done", Check = "visible" }];
        return entry;
    }

    // The step every staged entry here was recorded for, whole.
    private static CacheEntry Step()
    {
        return new CacheEntry
        {
            Test = "tests/a.e2e.ts::a",
            Instruction = "open billing",
            Engine = "web",
            ParamsDigest = new string('e', 64),
            CallIndex = 0,
            Agent = "default",
        };
    }

    // An act that ran live and passed, with its recording.
    private static PendingAct Recorded(string key, string summary, bool verified, int? stepIndex = null)
    {
        return new PendingAct
        {
            Key = key,
            Completed = true,
            Verified = verified,
            Entry = Trace(summary),
            Completion = stepIndex is { } index ? new TraceStep { Index = index } : null,
        };
    }

    // An act a replay finished whole: the stored entry is already its flow.
    private static PendingAct Kept(string key, IStepCache store, bool verified, int? stepIndex = null)
    {
        return new PendingAct
        {
            Key = key,
            Completion = stepIndex is { } index ? new TraceStep { Index = index } : null,
            Completed = true,
            Verified = verified,
            ReadEntry = true,
            ConsumedReplay = true,
            ReplayedWhole = true,
            Entry = store.Read(key).Entry,
            Step = Step(),
        };
    }

    // An act a replay finished whole for the step <paramref name="step"/>, as an entry stores it.
    private static PendingAct KeptFor(string key, IStepCache store, CacheEntry step, int? stepIndex = null)
    {
        return new PendingAct
        {
            Key = key,
            Completion = stepIndex is { } index ? new TraceStep { Index = index } : null,
            Completed = true,
            Verified = true,
            ReadEntry = true,
            ConsumedReplay = true,
            ReplayedWhole = true,
            Entry = store.Read(key).Entry,
            Step = step,
        };
    }

    private static AttemptScope Fresh()
    {
        return new AttemptScope
        {
            Target = null!,
            Agents = new Dictionary<string, ResolvedAgent>(),
            Cache = null,
            CacheEnabled = true,
            TestTitle = "billing > case",
            EnginePlatform = "document",
        };
    }

    private static string Claim(AttemptScope scope, string agent, string? context)
    {
        return scope.ClaimKey(
            "approve the order",
            null,
            new ResolvedAgent { Name = agent, Context = context },
            out _,
            out _
        );
    }

    /// <summary>A store that keeps each entry as the JSON text it was written as.</summary>
    private sealed class MemoryCache : IStepCache
    {
        public Dictionary<string, string> Entries { get; } = new(StringComparer.Ordinal);

        public bool Writable => true;

        public CacheLookup Read(string key)
        {
            return Entries.TryGetValue(key, out var text)
                ? new CacheLookup { Entry = JsonSerializer.Deserialize<CacheEntry>(text) }
                : new CacheLookup { Reason = "no-entry" };
        }

        public int? Write(string key, CacheEntry entry)
        {
            var text = JsonSerializer.Serialize(entry);
            Entries[key] = text;
            return Encoding.UTF8.GetByteCount(text);
        }

        public bool DeleteFails { get; init; }

        public void Delete(string key)
        {
            if (DeleteFails)
            {
                throw new InvalidOperationException("store unavailable");
            }

            Entries.Remove(key);
        }
    }
}
