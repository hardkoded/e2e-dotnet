// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Cli;

/// <summary>
/// The anonymous project id (upstream's <c>telemetry/project.ts</c>). Feature counts need to tell "one project run many times" from "many
/// projects", and a per-machine id cannot. Inside a git repository the id is the SHA-256 of the repository's root commit, which every clone
/// shares and no one can produce without the repository itself; a commit hash carries no name, path, or remote. A shallow clone has no root
/// to offer: its boundary commits pose as roots and move with every fetch, so it has no id, like a directory outside git.
/// </summary>
internal static class Project
{
    /// <summary>The lexically first root commit reachable from HEAD; null outside git and in a shallow clone (upstream's <c>rootCommit</c>).</summary>
    private static async Task<string?> RootCommitAsync(string cwd, CancellationToken cancellationToken)
    {
        var shallowTask = Git.RunAsync(cwd, ["rev-parse", "--is-shallow-repository"], cancellationToken);
        var rootsTask = Git.RunAsync(cwd, ["rev-list", "--max-parents=0", "HEAD"], cancellationToken);
        var shallow = await shallowTask.ConfigureAwait(false);
        var roots = await rootsTask.ConfigureAwait(false);

        // Only an explicit `false` counts: a git too old for the flag echoes it back instead.
        if (shallow != "false" || roots is null)
        {
            return null;
        }

        return roots
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => Git.CommitHash.IsMatch(line))
            .Order(StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>The hashed root commit of the repository at <paramref name="projectRoot"/>; null outside git and in a shallow clone (upstream's <c>anonymousProjectId</c>).</summary>
    public static async Task<string?> AnonymousProjectIdAsync(
        string projectRoot,
        CancellationToken cancellationToken = default
    )
    {
        var commit = await RootCommitAsync(projectRoot, cancellationToken).ConfigureAwait(false);
        return commit is null ? null : Ids.Sha256Hex("git\n" + commit);
    }
}
