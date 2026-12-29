// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

// Upstream's agent/assertion-cache.ts: agent.assert() reuses recorded checks when the full observation matches.
public sealed partial class Agent
{
    /// <summary>What a store's read of a recording found (upstream's <c>RecordingRead</c>).</summary>
    private readonly record struct RecordingRead(string Status, CacheEntry? Entry, bool Edited, bool Locked);

    /// <summary>
    /// Upstream's <c>agent/assertion-cache.ts</c> <c>judgeAssertion</c>: judges an assertion live, or answers from a recorded assertion
    /// whose evidence digest matches the current screen and whose checks hold, and records the checks a passing live judgment names in
    /// read-write mode.
    /// </summary>
    private async Task<Verdict> JudgeAssertionAsync(
        string statement,
        string? parameters,
        IReadOnlyDictionary<string, object?>? claimParams,
        bool hasUniqueParams,
        VisionMode vision,
        Look look,
        ResolvedAgent agent,
        Deadline deadline,
        Action<Exception?> guard,
        CancellationToken token,
        CancellationToken cancellationToken
    )
    {
        var screen = look.Observation;

        async Task<Verdict> JudgeLiveAsync(bool record)
        {
            var answer = await AskJudgmentAsync(
                    "agent.assert",
                    statement,
                    parameters,
                    look,
                    agent,
                    JudgmentModelCalls,
                    token,
                    cancellationToken,
                    record
                )
                .ConfigureAwait(false);
            return ToVerdict(answer);
        }

        var cache = _scope.ActCache();
        if (
            cache is null
            || vision != VisionMode.Off
            || hasUniqueParams
            || screen.Kind != PreparedKind.Semantic
            || screen.Truncated
            || screen.Pixels is not null
        )
        {
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        var prompt = _scope.Redactor.Redact(statement);
        if (
            !string.Equals(prompt, statement, StringComparison.Ordinal)
            || (
                agent.Context is { } agentContext
                && !string.Equals(_scope.Redactor.Redact(agentContext), agentContext, StringComparison.Ordinal)
            )
        )
        {
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        var claimed = cache.ClaimKey(Identity.AssertKind, prompt, claimParams, _scope.IdentityOf(agent));
        var keyHash = claimed.Key;
        var assertionDigest = EvidenceDigest(screen);
        var nodes = screen.Nodes.Values.ToList();
        guard(null);
        var shouldRead = cache.ReplayEligible || cache.Mode == CacheMode.ReadWrite;
        var read = shouldRead
            ? await ReadAssertionRecordingAsync(cache.Store, keyHash, deadline, _scope.Token(), guard)
                .ConfigureAwait(false)
            : (RecordingRead?)null;
        if (shouldRead && read is null)
        {
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        guard(null);
        var saved = read is { Status: "hit" } ? read.Value.Entry : null;
        var locked = read is { Locked: true };
        CacheInfo Details(string mode, string? reason = null, string? detail = null) =>
            new()
            {
                Mode = mode,
                Reason = reason,
                ReplayedActions = 0,
                TotalActions = 0,
                Entry = keyHash,
                Detail = detail ?? (locked ? FileStepCache.LockNotice(keyHash) : null),
            };
        void Attach(CacheInfo info) => _scope.Steps.AttachAgentDetails(new StepAgentDetails { Cache = info });

        if (
            cache.ReplayEligible
            && saved is not null
            && string.Equals(saved.AssertionDigest, assertionDigest, StringComparison.Ordinal)
            && Checks.AssertionHolds(saved.Verify ?? [], nodes)
        )
        {
            guard(null);
            Attach(Details("self-finalized"));
            return new Verdict("passed", "Verified the recorded assertion on the current screen.", null);
        }

        if (read is { Status: not "miss", Edited: true })
        {
            Attach(
                Details(
                    "missed",
                    saved is not null ? "end-mismatch" : "invalid-entry",
                    "The edited assertion recording no longer matches. Fix or delete it to record again."
                )
            );
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        if (saved is not null && !string.Equals(saved.AssertionDigest, assertionDigest, StringComparison.Ordinal))
        {
            const string kept =
                "The screen differs from the recorded one, so the assertion requires a model. Delete the recording to record it again.";
            var detail = locked ? FileStepCache.LockNotice(keyHash) + " " + kept : kept;
            Attach(Details("missed", "end-mismatch", detail));
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        if (saved is not null)
        {
            Attach(Details("missed", "end-mismatch"));
        }

        if (cache.Mode != CacheMode.ReadWrite)
        {
            return await JudgeLiveAsync(false).ConfigureAwait(false);
        }

        var judgment = await AskJudgmentAsync(
                "agent.assert",
                statement,
                parameters,
                look,
                agent,
                JudgmentModelCalls,
                token,
                cancellationToken,
                record: true
            )
            .ConfigureAwait(false);
        var verdict = ToVerdict(judgment);
        if (judgment.Verdict != JudgmentVerdict.Holds || judgment.Verify is not { Count: > 0 })
        {
            return verdict;
        }

        var verify = ResolveChecks(screen, judgment.Verify);
        if (verify is null || !Checks.AssertionHolds(verify, nodes))
        {
            return verdict;
        }

        if (verify.Any(check => CheckFields(check).Any(value => _scope.Redactor.Redact(value) != value)))
        {
            return verdict;
        }

        var completion = _scope.Steps.TrackCompletion();
        if (completion is null)
        {
            return verdict;
        }

        if (saved is null)
        {
            Attach(Details("missed", "no-entry"));
        }

        var provenance = Provenance(
            cache.TestId,
            statement,
            claimParams,
            claimed.CallIndex,
            agent.Name,
            claimed.Context,
            _scope.Actor
        );
        var step = TraceRecorder.RecordedProvenance(provenance, _scope.Redactor.Redact);
        var entry = step.Copy();
        entry.AssertionDigest = assertionDigest;
        entry.Verify = verify;
        entry.Summary = "Verify the assertion on the current screen";
        entry.Actions = [];
        var pending = new PendingAct
        {
            Key = keyHash,
            Step = step,
            Entry = entry,
            Completed = true,
            Completion = completion,
            Redact = text => _scope.Redactor.Redact(text),
        };
        if (cache.Staged is { } staged)
        {
            lock (staged)
            {
                staged.Add(pending);
            }
        }
        else
        {
            _scope.Acts.Add(pending);
        }

        return verdict;
    }

    /// <summary>
    /// Upstream's <c>evidenceDigest</c>: SHA-256 of the screen's judged location text, viewport size, and listing with node references
    /// stripped, so a check-only assertion rejudges whenever any part of the observed screen changes.
    /// </summary>
    private static string EvidenceDigest(PreparedObservation screen)
    {
        var text = Regex.Replace(
            screen.Text,
            @"^( *)#\S+",
            "$1#",
            RegexOptions.CultureInvariant | RegexOptions.Multiline,
            TimeSpan.FromSeconds(2)
        );
        var viewport = screen.Viewport ?? new TraceViewport(0, 0);
        var evidence = new JsonArray(
            screen.JudgedLocation is { } judged ? JsonValue.Create(judged.Text) : null,
            JsonValue.Create(viewport.Width),
            JsonValue.Create(viewport.Height),
            JsonValue.Create(text)
        );
        return Ids.Sha256Hex(Ids.CanonicalJson(evidence));
    }

    /// <summary>
    /// Upstream's <c>resolveChecks</c> of <c>agent.assert</c>: the checks a passing judgment proposed, bound to durable locators on the
    /// screen it saw. Null when any pick names a missing, hidden or sensitive node, or names no stable locator.
    /// </summary>
    private List<ReplayCheck>? ResolveChecks(PreparedObservation screen, IReadOnlyList<JudgmentPick> picks)
    {
        var checks = new List<ReplayCheck?>(picks.Count);
        foreach (var pick in picks)
        {
            var id = pick.Node.StartsWith('#') ? pick.Node[1..] : pick.Node;
            if (
                !screen.Nodes.TryGetValue(id, out var node)
                || node.States?.Hidden == true
                || node.States?.Secure == true
            )
            {
                checks.Add(null);
                continue;
            }

            if (Relocate.ResultLocator(node, pick.Check, screen, _scope.Redactor) is not { } locator)
            {
                checks.Add(null);
                continue;
            }

            checks.Add(
                new ReplayCheck
                {
                    TestId = locator.TestId,
                    Role = locator.Role,
                    Name = locator.Name,
                    Text = locator.Text,
                    WithinTestId = locator.WithinTestId,
                    WithinLabel = locator.WithinLabel,
                    Check = pick.Check,
                    Expected = pick.Check == "exact" ? Checks.ResultText(node) : null,
                }
            );
        }

        return Checks.ReadChecks(checks);
    }

    // The readable fields of one check, as upstream reads Object.values of it to keep a secret value out of a recording.
    private static IEnumerable<string> CheckFields(ReplayCheck check)
    {
        if (check.TestId is { } testId)
        {
            yield return testId;
        }

        if (check.Role is { } role)
        {
            yield return role;
        }

        if (check.Name is { } name)
        {
            yield return name;
        }

        if (check.Text is { } text)
        {
            yield return text;
        }

        if (check.WithinTestId is { } withinTestId)
        {
            yield return withinTestId;
        }

        if (check.WithinLabel is { } withinLabel)
        {
            yield return withinLabel;
        }

        if (check.BeforeLabel is { } beforeLabel)
        {
            yield return beforeLabel;
        }

        yield return check.Check;
        if (check.Expected is { } expected)
        {
            yield return expected;
        }
    }

    /// <summary>
    /// Upstream's <c>withTimeout(withAbort(() =&gt; readRecording(store, key), engine.signal))</c>: reads the recording bounded by
    /// half the step's remaining time (at most one second), so a stalled store still leaves the judge time to verify live. The port's
    /// <see cref="IStepCache.Read"/> is synchronous, so the read runs on a worker and its wait is bounded and cancellable.
    /// </summary>
    private async Task<RecordingRead?> ReadAssertionRecordingAsync(
        IStepCache store,
        string keyHash,
        Deadline deadline,
        CancellationToken signal,
        Action<Exception?> guard
    )
    {
        var remaining = deadline.Remaining(DateTimeOffset.UtcNow);
        var limit = TimeSpan.FromMilliseconds(Math.Min(1_000, remaining.TotalMilliseconds / 2));
        var read = Task.Run(() => ReadAssertionRecording(store, keyHash));
        try
        {
            return await read.WaitAsync(limit, signal).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        catch (OperationCanceledException) when (signal.IsCancellationRequested)
        {
            guard(null);
            throw;
        }
    }

    // Upstream's readRecording: the store's read with its entry validated by readTraceEntry, or null when the store threw.
    private static RecordingRead? ReadAssertionRecording(IStepCache store, string keyHash)
    {
        CacheLookup lookup;
        try
        {
            lookup = store.Read(keyHash);
        }
        catch (Exception)
        {
            return null;
        }

        if (lookup.Entry is { } entry)
        {
            return TraceRead.ReadTraceEntry(entry) is { } valid
                ? new RecordingRead("hit", valid, lookup.Edited, lookup.Locked)
                : new RecordingRead("invalid", null, lookup.Edited, false);
        }

        var invalid = lookup.Reason is { } reason && !string.Equals(reason, "no-entry", StringComparison.Ordinal);
        return new RecordingRead(invalid ? "invalid" : "miss", null, lookup.Edited, lookup.Locked);
    }
}
