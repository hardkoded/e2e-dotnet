// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.CiInfo;

/// <summary>Upstream's <c>describe('redactCi')</c> (<c>tests/unit/ci-info.test.ts</c>).</summary>
public sealed class RedactCiTests
{
    [Fact]
    public void Redacts_the_job_name_and_URL_and_leaves_the_ids()
    {
        static string Redact(string text) => text.Replace("k3y", "[redacted]", StringComparison.Ordinal);
        Assert.Equal(
            new Reports.CiInfo
            {
                Provider = "gitlab",
                RunId = "9",
                Job = "e2e [redacted]",
                Url = "https://ci/9?t=[redacted]",
                PullRequest = 4,
            },
            CiDetection.Redact(
                new Reports.CiInfo
                {
                    Provider = "gitlab",
                    RunId = "9",
                    Job = "e2e k3y",
                    Url = "https://ci/9?t=k3y",
                    PullRequest = 4,
                },
                Redact
            )
        );
        Assert.Equal(new Reports.CiInfo(), CiDetection.Redact(new Reports.CiInfo(), Redact));
        Assert.Null(CiDetection.Redact(null, Redact));
    }
}
