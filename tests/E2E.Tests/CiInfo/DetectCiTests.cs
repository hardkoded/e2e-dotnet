// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.CiInfo;

/// <summary>Upstream's <c>describe('detectCi')</c> (<c>tests/unit/ci-info.test.ts</c>).</summary>
public sealed class DetectCiTests : IDisposable
{
    private static readonly (string Key, string Value)[] Github =
    [
        ("GITHUB_ACTIONS", "true"),
        ("GITHUB_RUN_ID", "12345678901"),
        ("GITHUB_RUN_ATTEMPT", "2"),
        ("GITHUB_JOB", "e2e"),
        ("GITHUB_REPOSITORY", "acme/shop"),
    ];

    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static Func<string, string?> Env(params (string Key, string Value)[] pairs)
    {
        var map = pairs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        return name => map.GetValueOrDefault(name);
    }

    private static (string Key, string Value)[] With(params (string Key, string Value)[] extra) =>
        [.. Github.Where(pair => extra.All(other => other.Key != pair.Key)), .. extra];

    private string EventFile(object payload)
    {
        var dir = Directory.CreateTempSubdirectory("e2e-ci-").FullName;
        _dirs.Add(dir);
        var file = Path.Combine(dir, "event.json");
        File.WriteAllText(file, payload as string ?? JsonSerializer.Serialize(payload));
        return file;
    }

    [Fact]
    public async Task Reads_a_GitHub_Actions_job_its_pull_request_from_the_event_payload()
    {
        var job = await CiDetection.DetectAsync(
            Env(
                With(
                    ("GITHUB_EVENT_NAME", "pull_request"),
                    ("GITHUB_EVENT_PATH", EventFile(new { pull_request = new { number = 42 } })),
                    ("GITHUB_REF", "refs/pull/7/merge")
                )
            )
        );
        Assert.Equal(
            new Reports.CiInfo
            {
                Provider = "github-actions",
                RunId = "12345678901",
                Attempt = 2,
                Job = "e2e",
                Url = "https://github.com/acme/shop/actions/runs/12345678901",
                PullRequest = 42,
            },
            job
        );
    }

    [Fact]
    public async Task Names_no_pull_request_for_an_issue_comment_which_runs_on_the_default_branch()
    {
        var comment = EventFile(
            new
            {
                issue = new
                {
                    number = 9,
                    pull_request = new { url = "https://api.github.com/repos/acme/shop/pulls/9" },
                },
            }
        );
        var job = await CiDetection.DetectAsync(
            Env(
                With(
                    ("GITHUB_EVENT_NAME", "issue_comment"),
                    ("GITHUB_EVENT_PATH", comment),
                    ("GITHUB_REF", "refs/heads/main")
                )
            )
        );
        Assert.NotNull(job);
        Assert.Null(job.PullRequest);
    }

    [Fact]
    public async Task Falls_back_to_the_pull_request_ref_when_the_payload_cannot_be_read()
    {
        var unreadable = EventFile("{not json");
        var job = await CiDetection.DetectAsync(
            Env(
                With(
                    ("GITHUB_EVENT_NAME", "pull_request"),
                    ("GITHUB_EVENT_PATH", unreadable),
                    ("GITHUB_REF", "refs/pull/7/merge")
                )
            )
        );
        Assert.Equal(7, job?.PullRequest);
    }

    [Fact]
    public async Task Builds_the_run_page_on_a_GitHub_Enterprise_Server_host()
    {
        var job = await CiDetection.DetectAsync(Env(With(("GITHUB_SERVER_URL", "https://git.acme.test/"))));
        Assert.Equal("https://git.acme.test/acme/shop/actions/runs/12345678901", job?.Url);
    }

    [Fact]
    public async Task Reads_GitLab_CI_CircleCI_and_Buildkite_jobs()
    {
        Assert.Equal(
            new Reports.CiInfo
            {
                Provider = "gitlab",
                RunId = "991",
                Job = "e2e 2/3",
                Url = "https://gitlab.com/acme/shop/-/pipelines/991",
                PullRequest = 15,
            },
            await CiDetection.DetectAsync(
                Env(
                    ("GITLAB_CI", "true"),
                    ("CI_PIPELINE_ID", "991"),
                    ("CI_JOB_NAME", "e2e 2/3"),
                    ("CI_PIPELINE_URL", "https://gitlab.com/acme/shop/-/pipelines/991"),
                    ("CI_MERGE_REQUEST_IID", "15")
                )
            )
        );
        Assert.Equal(
            new Reports.CiInfo
            {
                Provider = "circleci",
                RunId = "wf-1",
                Job = "e2e",
                Url = "https://app.circleci.com/pipelines/workflows/wf-1",
                PullRequest = 31,
            },
            await CiDetection.DetectAsync(
                Env(
                    ("CIRCLECI", "true"),
                    ("CIRCLE_WORKFLOW_ID", "wf-1"),
                    ("CIRCLE_JOB", "e2e"),
                    ("CIRCLE_PULL_REQUEST", "https://github.com/acme/shop/pull/31")
                )
            )
        );
        Assert.Equal(
            32,
            (
                await CiDetection.DetectAsync(
                    Env(
                        ("CIRCLECI", "true"),
                        ("CIRCLE_WORKFLOW_ID", "wf-2"),
                        ("CIRCLE_PULL_REQUEST", "https://bitbucket.org/acme/shop/pull-requests/32")
                    )
                )
            )?.PullRequest
        );
        Assert.Equal(
            new Reports.CiInfo
            {
                Provider = "buildkite",
                RunId = "b-1",
                Job = ":playwright: e2e",
                Url = "https://buildkite.com/acme/shop/builds/12",
            },
            await CiDetection.DetectAsync(
                Env(
                    ("BUILDKITE", "true"),
                    ("BUILDKITE_BUILD_ID", "b-1"),
                    ("BUILDKITE_LABEL", ":playwright: e2e"),
                    ("BUILDKITE_BUILD_URL", "https://buildkite.com/acme/shop/builds/12"),
                    ("BUILDKITE_PULL_REQUEST", "false")
                )
            )
        );
    }

    [Fact]
    public async Task Is_an_empty_CI_run_on_a_CI_it_does_not_know_or_when_the_provider_set_no_run_id()
    {
        Assert.Equal(new Reports.CiInfo(), await CiDetection.DetectAsync(Env(("CI", "true"))));
        Assert.Equal(new Reports.CiInfo(), await CiDetection.DetectAsync(Env(("CI", "true"), ("GITLAB_CI", "true"))));
        Assert.Equal(
            new Reports.CiInfo(),
            await CiDetection.DetectAsync(Env(With(("CI", "true"), ("GITHUB_RUN_ID", " "))))
        );
    }

    [Fact]
    public async Task Is_no_CI_run_outside_CI()
    {
        Assert.Null(await CiDetection.DetectAsync(Env()));
        Assert.Null(await CiDetection.DetectAsync(Env(("CI", "false"), ("GITLAB_CI", "true"))));
    }

    [Fact]
    public async Task Leaves_out_an_attempt_or_pull_request_that_is_not_a_positive_number()
    {
        var job = await CiDetection.DetectAsync(
            Env(With(("GITHUB_RUN_ATTEMPT", "0"), ("GITHUB_REF", "refs/pull/0/merge")))
        );
        Assert.NotNull(job);
        Assert.Null(job.Attempt);
        Assert.Null(job.PullRequest);
    }
}
