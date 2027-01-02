// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using static E2E.Tests.SinceLastRun.SinceLastRunKit;

namespace E2E.Tests.SinceLastRun;

/// <summary>
/// Upstream's <c>describe('measureSinceLastRun')</c> (<c>tests/unit/since-last-run.test.ts</c>): what <c>--since-last-run</c> records and
/// measures, in real throwaway git repositories.
/// </summary>
// One test sets GIT_DIR, which every git call of the process reads.
[Collection(Changes.ProcessPathCollection.Name)]
public sealed class MeasureSinceLastRunTests : TempDirTests
{
    [Fact]
    public async Task Records_tracked_staged_and_untracked_files_never_an_ignored_one_or_the_output_and_leaves_the_index_as_it_was()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        GitRepo.CommitFiles(
            dir,
            new Dictionary<string, string>
            {
                ["src/app.ts"] = "one\n",
                [".gitignore"] = "build/\n",
                [".e2e/cache/committed.json"] = "{}\n",
            }
        );
        File.WriteAllText(Path.Combine(dir, "staged.ts"), "new\n");
        GitRepo.RunGit(dir, "add", "staged.ts");
        File.WriteAllText(Path.Combine(dir, "src", "app.ts"), "two\n");
        File.WriteAllText(Path.Combine(dir, "untracked.ts"), "new\n");
        File.Delete(Path.Combine(dir, "file.txt"));
        Directory.CreateDirectory(Path.Combine(dir, "build"));
        File.WriteAllText(Path.Combine(dir, "build", "out.js"), "ignored\n");
        File.WriteAllText(Path.Combine(dir, ".e2e", "report.json"), "{}\n");
        // Staged content that is neither HEAD's nor the file's, which a plain `git rm --cached` refuses.
        File.WriteAllText(Path.Combine(dir, ".e2e", "cache", "committed.json"), "{\"staged\":true}\n");
        GitRepo.RunGit(dir, "add", ".e2e/cache/committed.json");
        File.WriteAllText(Path.Combine(dir, ".e2e", "cache", "committed.json"), "{\"edited\":true}\n");
        var status = GitRepo.RunGit(dir, "status", "--porcelain");

        var measured = await MeasureAsync(dir);

        Assert.Equal(Digest, measured.ConfigDigest);
        Assert.Equal("e2e.config.ts", measured.ConfigFile);
        Assert.Empty(measured.SettledTests);
        Assert.Equal("no run has recorded the working tree yet", measured.Missing);
        // Nothing under the output, not even what a commit holds there.
        Assert.Equal([".gitignore", "src/app.ts", "staged.ts", "untracked.ts"], FilesIn(dir, measured.Tree));
        Assert.Equal("two", GitRepo.RunGit(dir, "show", $"{measured.Tree}:src/app.ts"));
        Assert.Equal(status, GitRepo.RunGit(dir, "status", "--porcelain"));
    }

    [Fact]
    public async Task Partial_Runs_every_test_again_once_failOnAppError_turns_on_for_its_target_though_a_run_with_it_off_passed_them()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        static ResolvedTarget Target(string name, bool failOnAppError) =>
            new(name, "web", new AppConfig()) { FailOnAppError = failOnAppError };
        async Task<string> DigestFor(params ResolvedTarget[] targets) =>
            (
                await SinceLastRunRecord.MeasureSinceLastRunAsync(
                    ConfigOf(dir, targets: targets),
                    CancellationToken.None
                )
            ).ConfigDigest;

        var baseline = await DigestFor(Target("fake", false));
        Assert.Equal(baseline, await DigestFor(Target("fake", false)));
        var strict = await DigestFor(Target("fake", true));
        Assert.NotEqual(baseline, strict);
        Assert.Equal(strict, await DigestFor(Target("fake", true)));
        // A config that turns it on for the same target computes to the same digest as the target's own.
        var twoTargets = await DigestFor(Target("plain", false), Target("strict", true));
        Assert.NotEqual(baseline, twoTargets);
        Assert.NotEqual(strict, twoTargets);
    }

    [Fact]
    public async Task Records_the_whole_repository_from_a_git_hook_of_a_linked_worktree_where_git_sets_GIT_DIR_alone()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        GitRepo.CommitFiles(
            dir,
            new Dictionary<string, string> { ["apps/web/page.ts"] = "page\n", ["shared.ts"] = "shared\n" }
        );
        var worktree = Path.Combine(TempDir(), "linked");
        GitRepo.RunGit(dir, "worktree", "add", "--quiet", "-b", "linked", worktree);
        var gitDir = GitRepo.RunGit(worktree, "rev-parse", "--absolute-git-dir");
        var before = Environment.GetEnvironmentVariable("GIT_DIR");
        Environment.SetEnvironmentVariable("GIT_DIR", gitDir);
        try
        {
            var project = Path.Combine(worktree, "apps", "web");
            var first = await MeasureAsync(project);
            Assert.Equal(["apps/web/page.ts", "file.txt", "shared.ts"], FilesIn(dir, first.Tree));

            File.WriteAllText(Path.Combine(worktree, "shared.ts"), "edited\n");
            Assert.NotEqual(first.Tree, (await MeasureAsync(project)).Tree);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_DIR", before);
        }
    }

    [Fact]
    public async Task Records_an_edit_of_the_same_size_made_in_the_second_the_index_was_written()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        var file = Path.Combine(dir, "src", "app.ts");
        long Second() => new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeSeconds();
        // Until the file is staged and edited within one second: only then are its size and time what the index holds. One git call a try, so a loaded machine still fits a try in a second.
        GitRepo.CommitFiles(dir, new Dictionary<string, string> { ["src/app.ts"] = "export const version = 0;\n" });
        var sameSecond = false;
        for (var version = 1; version < 100 && !sameSecond; version += 2)
        {
            File.WriteAllText(file, $"export const version = {version % 9};\n");
            GitRepo.RunGit(dir, "add", "src/app.ts");
            var committed = Second();
            File.WriteAllText(file, $"export const version = {(version + 1) % 9};\n");
            sameSecond = Second() == committed;
        }

        Assert.True(sameSecond);
        await Task.Delay(1100);
        var measured = await MeasureAsync(dir);
        Assert.Equal(File.ReadAllText(file).Trim(), GitRepo.RunGit(dir, "show", $"{measured.Tree}:src/app.ts"));
    }

    [Fact]
    public async Task Records_the_whole_repository_from_a_project_in_a_subdirectory_its_output_left_out_and_a_repository_with_no_commit()
    {
        var dir = TempDir();
        GitRepo.RunGit(dir, "init", "--quiet");
        var project = Path.Combine(dir, "apps", "web");
        Directory.CreateDirectory(Path.Combine(project, ".e2e", "cache"));
        File.WriteAllText(Path.Combine(project, "page.ts"), "page\n");
        File.WriteAllText(Path.Combine(project, ".e2e", "report.json"), "{}\n");
        File.WriteAllText(Path.Combine(project, ".e2e", "cache", "entry.json"), "{}\n");
        File.WriteAllText(Path.Combine(dir, "shared.ts"), "shared\n");
        var first = await MeasureAsync(project);
        Assert.Equal(["apps/web/page.ts", "shared.ts"], FilesIn(dir, first.Tree));

        File.WriteAllText(Path.Combine(dir, "shared.ts"), "edited\n");
        Assert.NotEqual(first.Tree, (await MeasureAsync(project)).Tree);
    }

    [Fact]
    public async Task Records_a_sparse_checkout_a_file_outside_its_cone_included()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        GitRepo.CommitFiles(
            dir,
            new Dictionary<string, string> { ["apps/web/page.ts"] = "page\n", ["apps/api/server.ts"] = "server\n" }
        );
        GitRepo.RunGit(dir, "sparse-checkout", "set", "--cone", "apps/web");
        Directory.CreateDirectory(Path.Combine(dir, "apps", "api"));
        File.WriteAllText(Path.Combine(dir, "apps", "api", "notes.txt"), "outside the cone\n");
        var measured = await MeasureAsync(dir);
        Assert.Equal(
            ["apps/api/notes.txt", "apps/api/server.ts", "apps/web/page.ts", "file.txt"],
            FilesIn(dir, measured.Tree)
        );
    }

    [Fact]
    public async Task Reads_the_record_a_run_wrote_and_has_none_when_the_file_is_missing_or_is_not_one()
    {
        var dir = TempDir();
        GitRepo.InitRepo(dir);
        var tree = (await MeasureAsync(dir)).Tree;
        JsonObject Entry(string testId = "test", string? treeId = null) =>
            new() { ["testId"] = testId, ["tree"] = treeId ?? tree };
        JsonObject Record() =>
            new()
            {
                ["schemaVersion"] = "since-last-run-1",
                ["configDigest"] = Digest,
                ["configFile"] = "e2e.config.ts",
                ["settled"] = new JsonObject { ["result"] = Entry() },
            };
        WriteRecord(dir, Json(Record()));
        var read = await MeasureAsync(dir);
        Assert.Equal(new SettledTest("test", tree), Assert.Single(read.SettledTests).Value);
        Assert.Equal("result", Assert.Single(read.SettledTests).Key);
        Assert.Null(read.Missing);

        // A pass under another config that shares the output says nothing of this one.
        // The digest leaves out what two config files may differ by, so the file counts too, and so does having none.
        var others = new (string Key, JsonNode? Value)[]
        {
            ("configDigest", new string('e', 64)),
            ("configFile", "e2e.narrow.config.ts"),
            ("configFile", null),
        };
        foreach (var (key, value) in others)
        {
            var other = Record();
            if (value is null)
            {
                other.Remove(key);
            }
            else
            {
                other[key] = value;
            }

            WriteRecord(dir, Json(other));
            var mismatched = await MeasureAsync(dir);
            Assert.Empty(mismatched.SettledTests);
            Assert.Equal("the last run's record is of another config", mismatched.Missing);
        }

        var notOne = new List<string> { "not json" };
        void Variant(Action<JsonObject> change)
        {
            var record = Record();
            change(record);
            notOne.Add(Json(record));
        }

        Variant(record => record["schemaVersion"] = "since-last-run-2");
        Variant(record => record.Remove("configDigest"));
        Variant(record => record["settled"] = new JsonArray("result"));
        Variant(record => record["settled"] = new JsonObject { ["result"] = Entry(treeId: "--help") });
        Variant(record => record["settled"] = new JsonObject { ["result"] = new JsonObject { ["testId"] = "test" } });
        Variant(record => record["settled"] = new JsonObject { ["result"] = "test" });
        // As strict as the schema: a digest that is not one, an empty test id, a key the schema does not name.
        Variant(record => record["configDigest"] = "main");
        Variant(record => record["configFile"] = "");
        Variant(record => record["settled"] = new JsonObject { ["result"] = Entry(testId: "") });
        Variant(record =>
        {
            var entry = Entry();
            entry["extra"] = 1;
            record["settled"] = new JsonObject { ["result"] = entry };
        });
        Variant(record => record["extra"] = 1);
        // A duplicate key: .NET refuses to read it, where JSON.parse keeps the last value.
        notOne.Add(Json(Record())[..^1] + ",\"configDigest\":\"" + new string('f', 64) + "\"}");
        foreach (var content in notOne)
        {
            WriteRecord(dir, content);
            var missing = await MeasureAsync(dir);
            Assert.Empty(missing.SettledTests);
            Assert.Equal("the last run's record is not a since-last-run-1 document", missing.Missing);
        }
    }
}
