// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.SinceLastRun.SinceLastRunKit;

namespace E2E.Tests.SinceLastRun;

/// <summary>Builders for the records and pairs of <c>tests/unit/since-last-run.test.ts</c> (upstream's <c>idOf</c>, <c>settledOf</c>, <c>candidate</c>, and <c>pair</c>).</summary>
internal static class PairKit
{
    public static string IdOf(string testId, string target = "web") =>
        E2E.Internal.Ids.ResultId(testId, target, "default");

    /// <summary>A record settling each <c>[testId, tree]</c>, or <c>[testId, tree, target]</c>, as agent <c>default</c>, on <c>web</c> unless given.</summary>
    public static Dictionary<string, SettledTest> SettledOf(
        params (string TestId, string Tree, string? Target)[] entries
    ) =>
        entries.ToDictionary(
            entry => IdOf(entry.TestId, entry.Target ?? "web"),
            entry => new SettledTest(entry.TestId, entry.Tree),
            StringComparer.Ordinal
        );

    public static TestFilterCandidate Candidate(string id) => new(id, "tests/a.e2e.ts", [id], []);

    /// <summary>One test, or a setup that saves <paramref name="sessions"/>, on <paramref name="target"/>, as agent <c>default</c>.</summary>
    public static TestTargetPair Pair(
        string id,
        string target = "web",
        Disposition disposition = Disposition.Run,
        TestKind kind = TestKind.Test,
        string[]? sessions = null,
        string? session = null,
        string[]? contextSessions = null
    ) =>
        new()
        {
            Test = new CollectedTest
            {
                Kind = kind,
                Title = id,
                TitlePath = [id],
                ScreenshotTitleShared = false,
                DeclarationIndex = 0,
                Sessions = sessions ?? [],
                File = "tests/a.e2e.ts",
                Id = id,
                Options = Options(session, contextSessions),
            },
            Target = new ResolvedTarget(target, "web", new AppConfig()),
            Agent = "default",
            Options = Options(session, contextSessions),
            Disposition = disposition,
        };

    private static ResolvedTestOptions Options(string? session, string[]? contextSessions) =>
        new(null, null, [], session, ["default"], null, false) { Sessions = contextSessions ?? [] };
}

/// <summary>Upstream's <c>describe('unchangedSinceLastRun')</c> (<c>tests/unit/since-last-run.test.ts</c>).</summary>
public sealed class UnchangedSinceLastRunTests
{
    private static readonly string Now = new('c', 40);
    private static readonly string Old = new('a', 40);

    private static string[] Unchanged(string[] ids, TestTargetPair[] pairs, Dictionary<string, SettledTest> settled) =>
        [
            .. SinceLastRunRecord
                .UnchangedSinceLastRun(
                    [.. ids.Select(PairKit.Candidate)],
                    pairs,
                    new E2E.SinceLastRun
                    {
                        Tree = Now,
                        ConfigDigest = Digest,
                        ConfigFile = "e2e.config.ts",
                        SettledTests = settled,
                    }
                )
                .Select(test => test.Id),
        ];

    [Fact]
    public void Leaves_out_only_what_passed_against_the_working_tree_as_it_is_not_a_test_on_another_tree_and_not_one_the_record_does_not_hold()
    {
        string[] ids = ["same", "old", "new"];
        TestTargetPair[] pairs = [.. ids.Select(id => PairKit.Pair(id))];
        Assert.Equal(["same"], Unchanged(ids, pairs, PairKit.SettledOf(("same", Now, null), ("old", Old, null))));
        Assert.Empty(Unchanged(ids, pairs, []));
    }

    [Fact]
    public void Counts_a_test_only_when_every_target_it_runs_on_settled_it_against_the_working_tree()
    {
        TestTargetPair[] pairs =
        [
            PairKit.Pair("both"),
            PairKit.Pair("both", "mobile"),
            PairKit.Pair("one"),
            PairKit.Pair("one", "mobile"),
            PairKit.Pair("split"),
            PairKit.Pair("split", "mobile"),
            PairKit.Pair("skipped"),
            PairKit.Pair("skipped", "mobile", Disposition.Skip),
        ];
        var settled = PairKit.SettledOf(
            ("both", Now, null),
            ("both", Now, "mobile"),
            ("one", Now, null),
            ("split", Now, null),
            ("split", Old, "mobile"),
            ("skipped", Now, null)
        );
        // A target the selection does not run the test on has no say.
        Assert.Equal(["both", "skipped"], Unchanged(["both", "one", "split", "skipped"], pairs, settled));
    }
}
