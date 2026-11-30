// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests;

namespace E2E.Cli.Tests.TelemetryProject;

/// <summary><c>describe('anonymousProjectId')</c> of upstream <c>tests/unit/telemetry-project.test.ts</c>: a hashed root commit in a full clone, nothing everywhere else.</summary>
public sealed class AnonymousProjectIdTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-telemetry-project-").FullName;

    private readonly string _repo;

    private readonly string _root;

    public AnonymousProjectIdTests()
    {
        _repo = Path.Combine(_dir, "repo");
        Directory.CreateDirectory(_repo);
        _root = GitRepo.InitRepo(_repo);
        File.WriteAllText(Path.Combine(_repo, "file.txt"), "two\n");
        GitRepo.RunGit(_repo, "commit", "--quiet", "-am", "two");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task Hashes_the_root_commit_which_every_clone_shares_and_never_sends_the_commit_itself()
    {
        var id = await global::E2E.Cli.Project.AnonymousProjectIdAsync(_repo);
        Assert.Equal(Ids.Sha256Hex("git\n" + _root), id);
        Assert.DoesNotContain(_root, id, StringComparison.Ordinal);
        var nested = Path.Combine(_repo, "packages", "app");
        Directory.CreateDirectory(nested);
        Assert.Equal(id, await global::E2E.Cli.Project.AnonymousProjectIdAsync(nested));
    }

    [Fact]
    public async Task Has_no_id_outside_git_or_in_a_shallow_clone_whose_roots_move_with_every_fetch()
    {
        var shallow = Path.Combine(_dir, "shallow");
        GitRepo.RunGit(_dir, "clone", "--quiet", "--depth", "1", new Uri(_repo).AbsoluteUri, shallow);
        Assert.Null(await global::E2E.Cli.Project.AnonymousProjectIdAsync(shallow));
        var plain = Path.Combine(_dir, "plain");
        Directory.CreateDirectory(plain);
        Assert.Null(await global::E2E.Cli.Project.AnonymousProjectIdAsync(plain));
    }
}
