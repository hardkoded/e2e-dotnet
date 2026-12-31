// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E;

/// <summary>
/// A test's options once resolved, as selection reads them (upstream's <c>ResolvedTestOptions</c>, <c>collect/select.ts</c>). Not ported:
/// <c>timeout</c> and <c>agentContext</c>, which only a runner reads.
/// </summary>
/// <param name="Platforms">The platforms the test declares; null runs it on any.</param>
/// <param name="Targets">The names of the config's targets the test runs on; null runs it on every target.</param>
/// <param name="Requires">The capabilities the test needs.</param>
/// <param name="Session">The session the test consumes.</param>
/// <param name="Agents">The configured agents the test runs as, one pair each, in order. Never empty; a setup test has exactly one.</param>
/// <param name="SkipReason">Why the test is skipped; null when it is not.</param>
/// <param name="Serial">Whether the test is a member of a serial group.</param>
/// <param name="Retries">How many times a failed test runs again; 0 runs it once.</param>
/// <param name="Trace">The test's own <c>trace</c> mode, over the target's (<see cref="RecordingModes.PairRecording"/>); a serial group records one trace per group attempt, so its members share the group's value. Null defers to the target.</param>
/// <param name="Video">The test's own <c>video</c> mode, on the same terms as <paramref name="Trace"/>.</param>
/// <param name="FailOnAppError">The test's own <c>failOnAppError</c> option, over its target's; null leaves it to the target.</param>
internal sealed record ResolvedTestOptions(
    IReadOnlyList<string>? Platforms,
    IReadOnlyList<string>? Targets,
    IReadOnlyList<string> Requires,
    string? Session,
    IReadOnlyList<string> Agents,
    string? SkipReason,
    bool Serial,
    int Retries = 0,
    RecordingMode? Trace = null,
    RecordingMode? Video = null,
    bool? FailOnAppError = null
)
{
    /// <summary>The saved sessions the test starts more contexts from, beside <see cref="Session"/> (upstream's <c>sessions</c>).</summary>
    public IReadOnlyList<string> Sessions { get; init; } = [];

    /// <summary>
    /// Every saved session a test starts a context from: its own (<see cref="Session"/>), then the ones it makes more contexts from
    /// (<see cref="Sessions"/>), each once (upstream's <c>consumedSessions</c>).
    /// </summary>
    public IReadOnlyList<string> ConsumedSessions() =>
        [.. (Session is null ? Sessions : [Session, .. Sessions]).Distinct(StringComparer.Ordinal)];
}

/// <summary>What a pair does (upstream's <c>disposition</c>): run it, report it skipped, or report it as unselected.</summary>
public enum Disposition
{
    /// <summary>The test runs.</summary>
    Run,

    /// <summary>The test or the run skips it.</summary>
    Skip,

    /// <summary>The selection left it out.</summary>
    Filtered,
}

/// <summary>
/// Why a pair did not run (upstream's <c>SkipInfo</c>). <see cref="Cause"/> is <c>filtered</c>, <c>explicit</c>, <c>platform-unavailable</c>,
/// <c>target-unavailable</c>, <c>capability-unavailable</c>, <c>setup-failed</c>, <c>serial-predecessor-failed</c>, <c>hook-failed</c>, <c>infrastructure-unavailable</c>,
/// <c>failure-limit</c>, or <c>time-limit</c>; only a <c>filtered</c> one can name the test filter that left it out.
/// </summary>
internal sealed record SkipInfo(string Cause, string Reason, string? RelatedId = null, string? Filter = null);

/// <summary>One test on one target as one agent (upstream's <c>TestTargetPair</c>).</summary>
internal sealed record TestTargetPair
{
    public required CollectedTest Test { get; init; }

    public required ResolvedTarget Target { get; init; }

    /// <summary>The configured agent this pair runs as: one of <c>Options.Agents</c>.</summary>
    public required string Agent { get; init; }

    /// <summary>Which run of the test this is under <c>--repeat-each</c>: 0 for the one every run has.</summary>
    public int Repeat { get; init; }

    public required ResolvedTestOptions Options { get; init; }

    public required Disposition Disposition { get; init; }

    public SkipInfo? Skip { get; init; }
}

/// <summary>All pairs for one selected target, in report order (upstream's <c>TargetSelection</c>).</summary>
internal sealed record TargetSelection(ResolvedTarget Target, IReadOnlyList<TestTargetPair> Pairs);

/// <summary>What selection chose (upstream's <c>Selection</c>).</summary>
/// <param name="Pairs">Every pair across all selected targets, in report order.</param>
/// <param name="PerTarget">Selected targets with their pairs, in config order.</param>
internal sealed record Selection(IReadOnlyList<TestTargetPair> Pairs, IReadOnlyList<TargetSelection> PerTarget);

/// <summary>How several <c>--tag</c> values combine: a test carries any of them, or every one (upstream's <c>TagMode</c>).</summary>
internal enum TagMode
{
    Any,
    All,
}

/// <summary>The flags a selection is made with (upstream's <c>SelectionFilters</c>).</summary>
internal sealed record SelectionFilters
{
    public IReadOnlyList<string>? Tags { get; init; }

    public TagMode? TagMode { get; init; }

    /// <summary>Tags that leave a test out whatever else selects it (<c>--exclude-tag</c>).</summary>
    public IReadOnlyList<string>? ExcludeTags { get; init; }

    /// <summary>Patterns a test's title must match, any of them (<c>--grep</c>); see <c>Selector.GrepText</c>.</summary>
    public IReadOnlyList<Regex>? Grep { get; init; }

    /// <summary>Patterns that leave a test out when its title matches any of them (<c>--grep-invert</c>).</summary>
    public IReadOnlyList<Regex>? GrepInvert { get; init; }

    /// <summary>
    /// The result ids (<c>Ids.ResultId(testId, target, agent)</c>) of the tests the previous run did not pass (<c>--last-failed</c>): only
    /// those run, and the consumers of a setup among them. Empty means nothing failed, so nothing is selected.
    /// </summary>
    public IReadOnlySet<string>? LastFailed { get; init; }

    /// <summary>Tests the filters left out, by test id. A serial group with a kept member stays whole.</summary>
    public IReadOnlyDictionary<string, TestExclusion>? Excluded { get; init; }

    public IReadOnlyList<string>? TargetIds { get; init; }
}

/// <summary>Test-target selection (upstream's <c>collect/select.ts</c>). .NET-only name: a C# member cannot share its type's name, and <see cref="Select"/> is upstream's <c>select</c>.</summary>
internal static class Selector
{
    /// <summary>
    /// The reasons a <c>filtered</c> pair carries. <c>ClassifyPair</c> writes them and <c>DescribeNoTests</c> reads them back; the strings
    /// also reach the report on unselected results, which is why they are prose rather than codes.
    /// </summary>
    private static class FilteredReason
    {
        public const string File = "file not selected by a positional argument";
        public const string Line = "not declared at a line a positional named";
        public const string Focus = "not focused by .only";
        public const string Tags = "tag filter did not match";
        public const string ExcludedTag = "carries an excluded tag";
        public const string Grep = "title does not match --grep";
        public const string GrepInvert = "title matches --grep-invert";
        public const string LastFailed = "did not fail in the last run";
    }

    /// <summary>At most this many file names are spelled out in a <c>NO_TESTS</c> message.</summary>
    private const int MaxNamedFiles = 3;

    /// <summary>Validates target IDs and selects targets once each, in config order (upstream's <c>selectTargets</c>).</summary>
    public static IReadOnlyList<ResolvedTarget> SelectTargets(
        IReadOnlyList<ResolvedTarget> targets,
        IReadOnlyList<string>? targetIds
    )
    {
        if (targetIds is null || targetIds.Count == 0)
        {
            return targets;
        }

        var names = targets.Select(target => target.Name).ToList();
        var known = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var id in targetIds)
        {
            if (!known.Contains(id))
            {
                throw new ConfigurationException(
                    "UNKNOWN_TARGET",
                    $"unknown target ID \"{id}\"; the config declares {string.Join(", ", names.Select(name => $"\"{name}\""))}{Suggestions.DidYouMean(id, names)}"
                );
            }
        }

        var selected = new HashSet<string>(targetIds, StringComparer.Ordinal);
        return [.. targets.Where(target => selected.Contains(target.Name))];
    }

    /// <summary>What an attempt of a pair at <paramref name="attemptIndex"/> captures: one keep decision for the trace and the video alike (upstream's <c>pairRecordings</c>).</summary>
    public static AttemptRecordings PairRecordings(TestTargetPair pair, int attemptIndex) =>
        new(
            RecordingModes.AttemptKeep(
                RecordingModes.PairRecording(pair.Options.Trace, pair.Target.Trace).Mode,
                attemptIndex
            ),
            RecordingModes.AttemptVideo(
                RecordingModes.PairRecording(pair.Options.Video, pair.Target.Video),
                attemptIndex
            )
        );

    /// <summary>
    /// Expands the collection into test-target pairs and applies focus, tag, platform, capability, session, and serial-closure rules
    /// (upstream's <c>select</c>). <paramref name="noTestsHint"/> replaces the advice a <c>NO_TESTS</c> message ends with. Differences:
    /// the glob and positional diagnostics of <c>NO_TESTS</c> have no port (the collection holds no globs or positionals), and the
    /// message for a collection with no test says so in one clause.
    /// </summary>
    public static Selection Select(
        Collection collection,
        ResolvedConfig config,
        SelectionFilters? filters = null,
        bool passWithNoTests = false,
        string? noTestsHint = null
    )
    {
        filters ??= new SelectionFilters();
        var tagMode = filters.TagMode ?? TagMode.Any;
        var targets = SelectTargets(config.Targets, filters.TargetIds);

        // Focus is decided among the tests positionals selected: a `.only` left in a file the run did not name neither runs nor silences the named files.
        var focused = collection.Tests.Where(test => test.Focused && test.Selected).ToList();
        if (focused.Count > 0 && config.Ci)
        {
            throw new ConfigurationException(
                "ONLY_IN_CI",
                $".only is rejected in CI: {string.Join(", ", focused.Select(test => test.Id))}"
            );
        }

        var optionsByTest = collection.Tests.ToDictionary(
            test => test.Id,
            test => test.Options,
            StringComparer.Ordinal
        );
        var selectedFiles = new HashSet<string>(
            collection.Files.Where(file => file.Selected).Select(file => file.File),
            StringComparer.Ordinal
        );

        AssertSerialAgentsAgree(collection.Tests, optionsByTest);
        var sessionProducers = CollectSessionProducers(collection.Tests);
        var pairFilters = filters.LastFailed is null
            ? filters
            : filters with
            {
                LastFailed = WithSetupConsumers(
                    filters.LastFailed,
                    collection.Tests,
                    targets,
                    optionsByTest,
                    sessionProducers
                ),
            };

        // One pair per target, test, and agent the test runs as, in that order, so a persona sweep reports its variants side by side.
        var pairs = new List<TestTargetPair>();
        foreach (var target in targets)
        {
            foreach (var test in collection.Tests)
            {
                // Upstream's `membership`: a test is outside a target that does not take it. Here the test's fixtures name the ones it runs on.
                if (test.FixtureTargets is { } own && !own.Contains(target.Name))
                {
                    continue;
                }

                var options = optionsByTest[test.Id];
                foreach (var agent in options.Agents)
                {
                    pairs.Add(ClassifyPair(test, target, agent, options, focused, selectedFiles, pairFilters, tagMode));
                }
            }
        }

        var withClosure = ApplySerialClosure(pairs);

        var withExclusions = filters.Excluded is null
            ? withClosure
            : ApplySerialClosure(ApplyExclusions(withClosure, filters.Excluded));
        var withSessions = ApplySessionSelection(withExclusions, sessionProducers, collection.Uncollected);

        if (
            !passWithNoTests
            && !withSessions.Any(pair => pair.Disposition == Disposition.Run && pair.Test.Kind == TestKind.Test)
        )
        {
            throw new ConfigurationException(
                "NO_TESTS",
                $"{DescribeNoTests(collection, config, filters, withSessions)}; {noTestsHint ?? "pass --pass-with-no-tests to allow this"}"
            );
        }

        return new Selection(
            withSessions,
            [
                .. targets.Select(target => new TargetSelection(
                    target,
                    [.. withSessions.Where(pair => pair.Target.Name == target.Name)]
                )),
            ]
        );
    }

    /// <summary>
    /// A serial group runs as one unit per agent, so every member must run as the same agents; a member pinned elsewhere would leave its
    /// variant of the flow with a hole (upstream's <c>assertSerialAgentsAgree</c>).
    /// </summary>
    private static void AssertSerialAgentsAgree(
        IReadOnlyList<CollectedTest> tests,
        IReadOnlyDictionary<string, ResolvedTestOptions> optionsByTest
    )
    {
        var agentsByGroup = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var test in tests)
        {
            if (test.SerialId is null)
            {
                continue;
            }

            var agents = optionsByTest[test.Id].Agents;
            if (!agentsByGroup.TryGetValue(test.SerialId, out var groupAgents))
            {
                agentsByGroup[test.SerialId] = agents;
                continue;
            }

            if (groupAgents.SequenceEqual(agents))
            {
                continue;
            }

            throw new ConfigurationException(
                "COLLECTION_ERROR",
                $"serial group \"{test.SerialRoot?.Title ?? test.SerialId}\" in {test.File} runs as agents [{string.Join(", ", groupAgents)}] but its member \"{test.Title}\" pins [{string.Join(", ", agents)}]; pin the agent on the serial describe and name another per call with {{ agent }}"
            );
        }
    }

    /// <summary>Whether a test's declared tags satisfy the filter: any of the filter's tags, or every one under <c>All</c>.</summary>
    private static bool MatchesTags(Func<string, bool> has, IReadOnlyList<string>? tags, TagMode tagMode)
    {
        if (tags is null || tags.Count == 0)
        {
            return true;
        }

        return tagMode == TagMode.All ? tags.All(has) : tags.Any(has);
    }

    /// <summary>The text <c>--grep</c> and <c>--grep-invert</c> match: the describe titles and the test title joined by one space. The file is not part of it, nor are tags.</summary>
    private static string GrepText(CollectedTest test) => string.Join(' ', test.TitlePath);

    /// <summary>Whether any of the patterns matches the text; none given matches nothing, so callers guard for the filter being absent.</summary>
    private static bool MatchesAny(IReadOnlyList<Regex> patterns, string text) =>
        patterns.Any(pattern => pattern.IsMatch(text));

    /// <summary>The pattern-shaped filters, present only when they hold at least one pattern.</summary>
    private static (IReadOnlyList<Regex>? Grep, IReadOnlyList<Regex>? GrepInvert) PatternFilters(
        SelectionFilters filters
    )
    {
        static IReadOnlyList<Regex>? Present(IReadOnlyList<Regex>? patterns) =>
            patterns is { Count: > 0 } ? patterns : null;
        return (Present(filters.Grep), Present(filters.GrepInvert));
    }

    private static string NameFiles(IReadOnlyList<string> files)
    {
        var shown = string.Join(", ", files.Take(MaxNamedFiles));
        var rest = files.Count - MaxNamedFiles;
        return rest > 0 ? $"{shown} and {rest} more" : shown;
    }

    /// <summary>
    /// Why nothing is runnable: the collection has no test, or every collected test was filtered or skipped (upstream's
    /// <c>describeNoTests</c>, whose glob and positional branches have no port).
    /// </summary>
    private static string DescribeNoTests(
        Collection collection,
        ResolvedConfig config,
        SelectionFilters filters,
        IReadOnlyList<TestTargetPair> pairs
    )
    {
        if (collection.Tests.Count == 0)
        {
            return "no tests were collected";
        }

        var reasons = new List<(string Reason, HashSet<string> Ids)>();
        void Count(string reason, CollectedTest test)
        {
            var entry = reasons.Find(item => item.Reason == reason);
            if (entry.Ids is null)
            {
                entry = (reason, new HashSet<string>(StringComparer.Ordinal));
                reasons.Add(entry);
            }

            entry.Ids.Add(test.Id);
        }

        // Told once for the run, against every tag the suite declares, and applied only to the pairs the tag filter itself left out:
        // a test a positional or a `.only` excluded is not a tag mismatch.
        var redactor = Redactor.For(config.AllSecrets);
        var declaredTags = pairs
            .SelectMany(pair => pair.Test.Tags.Where(tag => pair.Test.MatchesOriginalTag?.Invoke(tag) ?? true))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        string NameTag(string tag)
        {
            var label = Registry.RedactTag(tag, redactor);
            if (declaredTags.Contains(tag) || pairs.Any(pair => pair.Test.MatchesOriginalTag?.Invoke(tag) == true))
            {
                return label;
            }

            // A masked filter gets no suggestion: the nearest declared tag would hint at the value.
            var suggestion = label == tag ? Suggestions.SuggestionNote(tag, declaredTags) : "";
            return label + (suggestion.Length == 0 ? " (no test declares it)" : suggestion);
        }

        string NameTags(IReadOnlyList<string> tags) => string.Join(", ", tags.Select(NameTag));
        var tagFilter = filters.Tags is not { Count: > 0 }
            ? null
            : DescribeTagFilter(NameTags(filters.Tags), filters.TagMode ?? TagMode.Any);
        var (grep, grepInvert) = PatternFilters(filters);
        var filterNames = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [FilteredReason.Line] = DescribeLines(collection),
            [FilteredReason.Tags] = tagFilter,
            [FilteredReason.ExcludedTag] = filters.ExcludeTags is null
                ? null
                : $"carry one of the excluded tags {NameTags(filters.ExcludeTags)}",
            [FilteredReason.Grep] = grep is null ? null : $"have titles matching none of {string.Join(", ", grep)}",
            [FilteredReason.GrepInvert] = grepInvert is null
                ? null
                : $"have titles matching {string.Join(", ", grepInvert)}",
            [FilteredReason.LastFailed] = filters.LastFailed is null
                ? null
                : FilteredReason.LastFailed + (filters.LastFailed.Count == 0 ? ", which had no failures" : ""),
        };
        foreach (var pair in pairs)
        {
            if (pair.Disposition == Disposition.Run && pair.Test.Kind == TestKind.Test)
            {
                continue;
            }

            if (pair.Test.Kind == TestKind.Setup)
            {
                Count("setup tests, which run only for the sessions selected tests need", pair.Test);
                continue;
            }

            switch (pair.Skip?.Cause)
            {
                case "explicit":
                    Count("skipped explicitly", pair.Test);
                    break;
                case "fixme":
                    Count("marked fixme", pair.Test);
                    break;
                case "platform-unavailable":
                    Count($"declare platforms other than {pair.Target.Platform}", pair.Test);
                    break;
                case "target-unavailable":
                    Count($"declare targets other than {pair.Target.Name}", pair.Test);
                    break;
                case "capability-unavailable":
                    Count("require capabilities the engine lacks", pair.Test);
                    break;
                case "filtered":
                    Count(filterNames.GetValueOrDefault(pair.Skip.Reason) ?? pair.Skip.Reason, pair.Test);
                    break;
                default:
                    Count("unselected", pair.Test);
                    break;
            }
        }

        var summary = string.Join(", ", reasons.Select(item => $"{item.Ids.Count} {item.Reason}"));
        return $"{collection.Tests.Count} tests were collected but none is runnable: {summary}";
    }

    /// <summary>The <c>file:line</c> positionals that named no test, each with the lines its file declares tests at; null when every named line found its test.</summary>
    private static string? DescribeLines(Collection collection)
    {
        var missed = new List<string>();
        foreach (var file in collection.Files)
        {
            if (file.Lines is null)
            {
                continue;
            }

            var declared = file.DeclaredLines ?? [];
            var misses = file.Lines.Where(line => !declared.Contains(line)).ToList();
            if (misses.Count == 0)
            {
                continue;
            }

            var where =
                declared.Count == 0
                    ? "the file declares no test itself"
                    : $"declared at {(declared.Count == 1 ? "line" : "lines")} {string.Join(", ", declared)}";
            missed.Add(
                $"{string.Join(", ", misses.Select(line => $"{file.File}:{line}"))} {(misses.Count == 1 ? "names" : "name")} no test ({where})"
            );
        }

        return missed.Count == 0 ? null : $"{FilteredReason.Line}: {string.Join("; ", missed)}";
    }

    /// <summary>The tag filter that left nothing runnable, its tags already named against the tags the suite declares.</summary>
    private static string DescribeTagFilter(string named, TagMode tagMode) =>
        tagMode == TagMode.All ? $"do not carry all of the tags {named}" : $"carry none of the tags {named}";

    /// <summary>Maps each session name to its unique producer setup test (upstream's <c>collectSessionProducers</c>).</summary>
    private static Dictionary<string, CollectedTest> CollectSessionProducers(IReadOnlyList<CollectedTest> tests)
    {
        var producers = new Dictionary<string, CollectedTest>(StringComparer.Ordinal);
        foreach (var test in tests.Where(test => test.Kind == TestKind.Setup))
        {
            foreach (var session in test.Sessions)
            {
                if (producers.TryGetValue(session, out var existing))
                {
                    throw new ConfigurationException(
                        "COLLECTION_ERROR",
                        $"session \"{session}\" has duplicate producers: {existing.Id} and {test.Id}"
                    );
                }

                producers[session] = test;
            }
        }

        return producers;
    }

    /// <summary>
    /// <c>--last-failed</c> widened to the consumers of every setup it names. A setup runs only for a selected test that needs its session,
    /// so a setup whose <c>afterAll</c> failed while its consumers passed comes back through them (upstream's <c>withSetupConsumers</c>).
    /// </summary>
    private static HashSet<string> WithSetupConsumers(
        IReadOnlySet<string> lastFailed,
        IReadOnlyList<CollectedTest> tests,
        IReadOnlyList<ResolvedTarget> targets,
        IReadOnlyDictionary<string, ResolvedTestOptions> optionsByTest,
        IReadOnlyDictionary<string, CollectedTest> sessionProducers
    )
    {
        var widened = new HashSet<string>(lastFailed, StringComparer.Ordinal);
        foreach (var target in targets)
        {
            foreach (var test in tests)
            {
                var options = optionsByTest[test.Id];
                var rerun = options
                    .ConsumedSessions()
                    .Any(session =>
                        sessionProducers.TryGetValue(session, out var producer)
                        && optionsByTest[producer.Id]
                            .Agents.Any(agent => lastFailed.Contains(Ids.ResultId(producer.Id, target.Name, agent)))
                    );
                if (rerun)
                {
                    foreach (var agent in options.Agents)
                    {
                        widened.Add(Ids.ResultId(test.Id, target.Name, agent));
                    }
                }
            }
        }

        return widened;
    }

    /// <summary>The skip of a test its <c>platforms</c> or <c>targets</c> keep off a target (the first two rules of upstream's <c>standing</c>); null when it runs there.</summary>
    internal static SkipInfo? OffTarget(
        IReadOnlyList<string>? platforms,
        IReadOnlyList<string>? targets,
        string platform,
        string targetName
    ) =>
        platforms is not null && !platforms.Contains(platform)
            ? new SkipInfo("platform-unavailable", OffTargetReason("platforms", platforms))
        : targets is not null && !targets.Contains(targetName)
            ? new SkipInfo("target-unavailable", OffTargetReason("targets", targets))
        : null;

    /// <summary>Why a <c>platforms</c> or <c>targets</c> list keeps a test off a target, inside the report's limit on a skip reason (upstream's <c>offTargetReason</c>).</summary>
    internal static string OffTargetReason(string option, IReadOnlyList<string> names) =>
        TextRules.TruncateUtf8($"test declares {option} [{string.Join(", ", names)}]", TextRules.MaxSkipReasonBytes);

    private static TestTargetPair ClassifyPair(
        CollectedTest test,
        ResolvedTarget target,
        string agent,
        ResolvedTestOptions options,
        IReadOnlyList<CollectedTest> focused,
        IReadOnlySet<string> selectedFiles,
        SelectionFilters filters,
        TagMode tagMode
    )
    {
        var pair = new TestTargetPair
        {
            Test = test,
            Target = target,
            Agent = agent,
            Options = options,
            Disposition = Disposition.Run,
        };
        TestTargetPair Filtered(string reason) =>
            pair with
            {
                Disposition = Disposition.Filtered,
                Skip = new SkipInfo("filtered", reason),
            };

        if (test.Kind == TestKind.Test)
        {
            // A file no positional named is collected for its setup tests only; its ordinary tests are unselected, exactly as a tag filter
            // leaves them. In a file named as `file:line`, so are the tests at other lines.
            if (!test.Selected)
            {
                return Filtered(selectedFiles.Contains(test.File) ? FilteredReason.Line : FilteredReason.File);
            }

            if (focused.Count > 0 && !test.Focused)
            {
                return Filtered(FilteredReason.Focus);
            }

            var has = test.MatchesOriginalTag ?? (tag => test.Tags.Contains(tag, StringComparer.Ordinal));
            if (!MatchesTags(has, filters.Tags, tagMode))
            {
                return Filtered(FilteredReason.Tags);
            }

            if (filters.ExcludeTags?.Any(has) == true)
            {
                return Filtered(FilteredReason.ExcludedTag);
            }

            var (grep, grepInvert) = PatternFilters(filters);
            if (grep is not null && !MatchesAny(grep, GrepText(test)))
            {
                return Filtered(FilteredReason.Grep);
            }

            if (grepInvert is not null && MatchesAny(grepInvert, GrepText(test)))
            {
                return Filtered(FilteredReason.GrepInvert);
            }

            if (
                filters.LastFailed is not null
                && !filters.LastFailed.Contains(Ids.ResultId(test.Id, target.Name, agent))
            )
            {
                return Filtered(FilteredReason.LastFailed);
            }
        }

        if (OffTarget(options.Platforms, options.Targets, target.Platform, target.Name) is { } offTarget)
        {
            return pair with { Disposition = Disposition.Filtered, Skip = offTarget };
        }

        // Targets are graded from the engine's declared capability set and the kind of app the target declares.
        var capabilities = target.Engine?.Capabilities;
        var kinds = AppKinds(target);
        var missing = options
            .Requires.Where(capability => capabilities?.Contains(capability) != true && !kinds.Contains(capability))
            .ToList();
        if (missing.Count > 0)
        {
            return pair with
            {
                Disposition = Disposition.Skip,
                Skip = new SkipInfo(
                    "capability-unavailable",
                    $"engine lacks required capabilities: {string.Join(", ", missing)}"
                ),
            };
        }

        if (options.SkipReason is not null)
        {
            return pair with
            {
                Disposition = Disposition.Skip,
                Skip = new SkipInfo(test.Mode == TestMode.Fixme ? "fixme" : "explicit", options.SkipReason),
            };
        }

        return test.Kind == TestKind.Setup ? Filtered("setup test not required by selection") : pair;
    }

    /// <summary>
    /// Every pair the selection would run of a test the <paramref name="excluded"/> filters left out, reported as left out by the filter
    /// that named it. Skipped and filtered pairs keep their own reason: a filter only takes away what runs (upstream's <c>applyExclusions</c>).
    /// </summary>
    private static List<TestTargetPair> ApplyExclusions(
        IReadOnlyList<TestTargetPair> pairs,
        IReadOnlyDictionary<string, TestExclusion> excluded
    ) =>
        [
            .. pairs.Select(pair =>
            {
                if (
                    pair.Disposition != Disposition.Run
                    || pair.Test.Kind != TestKind.Test
                    || !excluded.TryGetValue(pair.Test.Id, out var left)
                )
                {
                    return pair;
                }

                return pair with
                {
                    Disposition = Disposition.Filtered,
                    Skip = new SkipInfo("filtered", left.Reason, Filter: left.Filter),
                };
            }),
        ];

    private static List<TestTargetPair> ApplySerialClosure(IReadOnlyList<TestTargetPair> pairs)
    {
        // A serial group is one unit per target and agent; members of one variant are selected together and never pull another variant in.
        static string UnitOf(TestTargetPair pair) => $"{pair.Target.Name}::{pair.Agent}::{pair.Test.SerialId}";
        var selectedSerialUnits = new HashSet<string>(
            pairs.Where(pair => pair.Disposition == Disposition.Run && pair.Test.SerialId is not null).Select(UnitOf),
            StringComparer.Ordinal
        );
        return
        [
            .. pairs.Select(pair =>
            {
                if (pair.Test.SerialId is null || !selectedSerialUnits.Contains(UnitOf(pair)))
                {
                    return pair;
                }

                return pair.Disposition == Disposition.Filtered && pair.Skip?.Cause == "filtered"
                    ? pair with
                    {
                        Disposition = Disposition.Run,
                        Skip = null,
                    }
                    : pair;
            }),
        ];
    }

    private static List<TestTargetPair> ApplySessionSelection(
        IReadOnlyList<TestTargetPair> pairs,
        IReadOnlyDictionary<string, CollectedTest> sessionProducers,
        IReadOnlyList<UncollectedFile> uncollected
    )
    {
        var setupPairs = pairs
            .Where(pair => pair.Test.Kind == TestKind.Setup)
            .Select(pair => $"{pair.Target.Name}::{pair.Test.Id}")
            .ToHashSet(StringComparer.Ordinal);
        var runnableSetups = pairs
            .Where(pair =>
                pair.Test.Kind == TestKind.Setup
                && pair.Disposition != Disposition.Skip
                && !Records.IsOffTarget(pair.Skip?.Cause)
            )
            .Select(pair => $"{pair.Target.Name}::{pair.Test.Id}")
            .ToHashSet(StringComparer.Ordinal);
        // Each needed setup, by target and producer, with the sessions a selected test consumes from it.
        var neededSetups = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var pair in pairs)
        {
            if (pair.Disposition != Disposition.Run)
            {
                continue;
            }

            foreach (var session in pair.Options.ConsumedSessions())
            {
                Needs(pair, session);
            }
        }

        void Needs(TestTargetPair pair, string session)
        {
            if (!sessionProducers.TryGetValue(session, out var producer))
            {
                // The setup may be in a file a narrowed run could not collect; its error is then the cause.
                var cause =
                    uncollected.Count == 0
                        ? ""
                        : $"; it may be declared in a file that failed to collect: {NameFiles([.. uncollected.Select(entry => $"{entry.File} ({entry.Reason})")])}";
                var declared = sessionProducers.Keys.ToList();
                var known =
                    declared.Count == 0
                        ? "; no collected setup test declares a session"
                        : $"; setup tests declare {string.Join(", ", declared.Select(name => $"\"{name}\""))}{Suggestions.DidYouMean(session, declared)}";
                throw new ConfigurationException(
                    "COLLECTION_ERROR",
                    $"test \"{string.Join(" > ", pair.Test.TitlePath)}\" in {pair.Test.File} consumes session \"{session}\" but no setup test produces it{known}{cause}"
                );
            }

            var key = $"{pair.Target.Name}::{producer.Id}";
            // A consumer that may run on another target asks nothing of this one that this one cannot give.
            if (pair.Test.TargetUnknown && !runnableSetups.Contains(key))
            {
                return;
            }

            if (!setupPairs.Contains(key))
            {
                // Upstream says which `tests` glob to add; here the setup test's fixture names another target.
                throw new ConfigurationException(
                    "COLLECTION_ERROR",
                    $"test \"{string.Join(" > ", pair.Test.TitlePath)}\" in {pair.Test.File} consumes session \"{session}\" on target \"{pair.Target.Name}\", but its setup test \"{string.Join(" > ", producer.TitlePath)}\" is in {producer.File}, whose fixture runs on target \"{string.Join("\", \"", producer.FixtureTargets ?? [])}\"; run that setup test on target \"{pair.Target.Name}\""
                );
            }

            if (!neededSetups.TryGetValue(key, out var consumed))
            {
                neededSetups[key] = consumed = new HashSet<string>(StringComparer.Ordinal);
            }

            consumed.Add(session);
        }

        var result = new List<TestTargetPair>(pairs.Count);
        foreach (var pair in pairs)
        {
            if (
                pair.Test.Kind != TestKind.Setup
                || !neededSetups.TryGetValue($"{pair.Target.Name}::{pair.Test.Id}", out var sessions)
            )
            {
                result.Add(pair);
                continue;
            }

            // A producer the target cannot run - skipped for a missing capability or filtered out by its own platform or target list - cannot be
            // promoted; a consumer that needs it is a configuration error, not a silent run elsewhere.
            if (pair.Disposition == Disposition.Skip || Records.IsOffTarget(pair.Skip?.Cause))
            {
                throw new ConfigurationException(
                    "COLLECTION_ERROR",
                    $"setup test {pair.Test.Id} is required by a session consumer but cannot run on target \"{pair.Target.Name}\": {pair.Skip?.Reason ?? ""}"
                );
            }

            result.Add(pair with { Disposition = Disposition.Run, Skip = null });
        }

        return result;
    }

    /// <summary>
    /// Runs every runnable ordinary pair <paramref name="times"/> times, adjacent and numbered from 0; a setup or a pair that does not run is
    /// left once (upstream's <c>repeatEach</c>, <c>collect/select.ts</c>).
    /// </summary>
    public static Selection RepeatEach(Selection selection, int times)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (times <= 1)
        {
            return selection;
        }

        List<TestTargetPair> Expand(IReadOnlyList<TestTargetPair> pairs) =>
            [
                .. pairs.SelectMany(pair =>
                    pair.Disposition != Disposition.Run || pair.Test.Kind != TestKind.Test
                        ? [pair]
                        : Enumerable.Range(0, times).Select(repeat => pair with { Repeat = repeat })
                ),
            ];

        return new Selection(
            Expand(selection.Pairs),
            [.. selection.PerTarget.Select(entry => new TargetSelection(entry.Target, Expand(entry.Pairs)))]
        );
    }

    /// <summary>The kinds of app a target declares, which <c>requires</c> filters on beside the engine's capabilities: <c>browser</c> for an app at a URL, <c>native-app</c> for an installed app or a build a device launches (upstream's <c>appKinds</c>).</summary>
    private static List<string> AppKinds(ResolvedTarget target)
    {
        var (url, bundleId, appPath) = (target.App.Url ?? target.App.Service, target.App.BundleId, target.App.AppPath);
        return
        [
            .. (url is null ? [] : new[] { "browser" }),
            .. (bundleId is null && appPath is null ? [] : new[] { "native-app" }),
        ];
    }
}
