// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using GitInfo = E2E.Reports.GitInfo;

namespace E2E.Tests.GitInfo;

/// <summary>Upstream's <c>describe('detectVcs')</c> (<c>tests/unit/git.test.ts</c>).</summary>
public sealed class DetectGitTests : IDisposable
{
    private static readonly string Sha = new('a', 40);

    private readonly string _outside = Directory.CreateTempSubdirectory("e2e-git-").FullName;

    public void Dispose() => Directory.Delete(_outside, recursive: true);

    private static Dictionary<string, string?> Env(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(pair => pair.Key, pair => (string?)pair.Value);

    [Fact]
    public async Task Reads_the_commit_and_branch_of_a_git_checkout_over_CI_says_whether_it_is_dirty_and_names_no_branch_on_a_detached_HEAD()
    {
        var repo = Directory.CreateTempSubdirectory("e2e-git-repo-").FullName;
        try
        {
            var commit = GitRepo.InitRepo(repo);
            GitRepo.RunGit(repo, "switch", "--quiet", "-c", "feature");
            Assert.Equal(
                new global::E2E.Reports.GitInfo(commit, "feature", false),
                await Internal.GitInfoDetection.DetectAsync(repo, Env(("GITHUB_SHA", Sha), ("GITHUB_REF_NAME", "main")))
            );
            File.WriteAllText(Path.Combine(repo, "file.txt"), "two\n");
            Assert.Equal(
                new global::E2E.Reports.GitInfo(commit, "feature", true),
                await Internal.GitInfoDetection.DetectAsync(repo, Env())
            );
            GitRepo.RunGit(repo, "switch", "--quiet", "--detach");
            Assert.Equal(
                new global::E2E.Reports.GitInfo(commit, null, true),
                await Internal.GitInfoDetection.DetectAsync(repo, Env())
            );
        }
        finally
        {
            GitRepo.RemoveRepo(repo);
        }
    }

    [Fact]
    public async Task Falls_back_to_the_CI_variables_outside_git()
    {
        Assert.Equal(
            new global::E2E.Reports.GitInfo(Sha, "main"),
            await Internal.GitInfoDetection.DetectAsync(_outside, Env(("GITHUB_SHA", Sha), ("GITHUB_REF_NAME", "main")))
        );

        // A pull request run names the head branch, not the merge ref.
        Assert.Equal(
            new global::E2E.Reports.GitInfo(Sha, "feature"),
            await Internal.GitInfoDetection.DetectAsync(
                _outside,
                Env(("GITHUB_SHA", Sha), ("GITHUB_HEAD_REF", "feature"), ("GITHUB_REF_NAME", "12/merge"))
            )
        );
    }

    [Fact]
    public async Task Accepts_only_complete_SHA1_or_SHA256_IDs_in_CI_provenance()
    {
        foreach (var length in new[] { 40, 64 })
        {
            var commit = new string('a', length);
            Assert.Equal(
                commit,
                (await Internal.GitInfoDetection.DetectAsync(_outside, Env(("GITHUB_SHA", commit))))?.Commit
            );
        }

        foreach (var length in new[] { 39, 41, 60, 63, 65 })
        {
            Assert.Null(
                await Internal.GitInfoDetection.DetectAsync(_outside, Env(("GITHUB_SHA", new string('a', length))))
            );
        }
    }

    [Fact]
    public async Task Records_nothing_when_neither_git_nor_CI_knows_the_commit()
    {
        Assert.Null(await Internal.GitInfoDetection.DetectAsync(_outside, Env()));
        Assert.Null(await Internal.GitInfoDetection.DetectAsync(_outside, Env(("GITHUB_SHA", "not-a-sha"))));
    }
}
