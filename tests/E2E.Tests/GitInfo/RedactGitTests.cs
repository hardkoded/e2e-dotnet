// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.GitInfo;

/// <summary>Upstream's <c>describe('redactGit')</c> (<c>tests/unit/git-info.test.ts</c>).</summary>
public sealed class RedactGitTests
{
    private static readonly string Sha = new('a', 40);

    [Fact]
    public void Redacts_the_branch_name_and_leaves_the_commit()
    {
        static string Redact(string text) => text.Replace("k3y", "[redacted]", StringComparison.Ordinal);
        Assert.Equal(
            new Reports.GitInfo(Sha, "fix/[redacted]", false),
            GitInfoDetection.Redact(new Reports.GitInfo(Sha, "fix/k3y", false), Redact)
        );
        Assert.Equal(new Reports.GitInfo(Sha), GitInfoDetection.Redact(new Reports.GitInfo(Sha), Redact));
        Assert.Null(GitInfoDetection.Redact(null, Redact));
    }
}
